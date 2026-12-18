using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FAControl.Common;
using FAControl.Services;
using FAControl.Services.Asistente;
using FAControl.Services.IA;

namespace FAControl.ViewModels;

/// <summary>
/// Un mensaje en el chat del asistente. Puede ser de la persona o del bot.
/// Un mensaje del bot puede, además del texto, traer OPCIONES (temas que se
/// pueden tocar) o un TEMA completo (con su respuesta, pasos y acción).
/// </summary>
public sealed record MensajeAsistente
{
    public bool DeUsuario { get; init; }
    public string Texto { get; init; } = "";
    public IReadOnlyList<TemaAsistente> Opciones { get; init; } = [];
    public TemaAsistente? Tema { get; init; }
    /// <summary>Si trae URL, el mensaje muestra un botón para enviar (ej. WhatsApp).</summary>
    public string? UrlEnvio { get; init; }

    public bool EsDelBot => !DeUsuario;
    public bool TieneOpciones => Opciones.Count > 0;
    public bool TieneTema => Tema is not null;
    public bool TienePasos => Tema is { Pasos.Count: > 0 };
    public bool TieneAccion => Tema?.Accion is not null;
    public bool TieneEnvio => !string.IsNullOrEmpty(UrlEnvio);

    public static MensajeAsistente DeLaPersona(string texto) => new() { DeUsuario = true, Texto = texto };
    public static MensajeAsistente DelBot(string texto) => new() { DeUsuario = false, Texto = texto };
}

/// <summary>
/// El asistente del cliente: un chat desplegable a la derecha del shell, con
/// respuestas pre-hechas y guías de pasos. Sin IA ni internet (FAControl es
/// 100% local): toda la inteligencia es coincidencia por palabras clave sobre
/// el guión (<see cref="AsistenteService"/>).
///
/// Vive como panel global del shell: lo expone <c>MainViewModel.Asistente</c>.
/// </summary>
public partial class AsistenteViewModel : ObservableObject
{
    private readonly AsistenteService _asistente;
    private readonly IncidenteService _incidentes;
    private readonly AsistenteClaudeService _claude;
    private readonly AjustesLocales _ajustes;
    private ModoApp _modo = ModoApp.PrestControl;
    private bool _saludado;

    /// <summary>
    /// Historial del chat para Claude (solo turnos de texto: lo que escribió la
    /// persona y lo que respondió el modelo). Se usa SOLO cuando la inteligencia
    /// está disponible; el guión offline no lo necesita.
    /// </summary>
    private readonly List<MensajeChat> _historialClaude = [];

    public AsistenteViewModel(AsistenteService asistente, IncidenteService incidentes,
        AsistenteClaudeService claude, AjustesLocales ajustes)
    {
        _asistente = asistente;
        _incidentes = incidentes;
        _claude = claude;
        _ajustes = ajustes;
    }

    /// <summary>
    /// True si el asistente está pensando una respuesta de Claude (bloquea el
    /// envío y muestra que está trabajando).
    /// </summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(EnviarCommand))]
    private bool _pensando;

    /// <summary>
    /// Pantalla donde está parada la persona (lo actualiza el shell al navegar).
    /// Se adjunta a los reportes de problemas para no tener que preguntarla.
    /// </summary>
    public string ContextoPantalla { get; set; } = "";

    /// <summary>¿El panel está abierto (expandido)? Cuando es false solo se ve el botón flotante.</summary>
    [ObservableProperty]
    private bool _abierto;

    /// <summary>Lo que la persona está escribiendo.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(EnviarCommand))]
    private string _consulta = "";

    /// <summary>Pose/ánimo del personaje. Lo refleja <c>PersonajeControl</c>.</summary>
    [ObservableProperty]
    private EstadoAsistente _estadoPersonaje = EstadoAsistente.Quieto;

    // ---- Modo guiado "muéstrame cómo" (fase 3) ----
    private TemaAsistente? _temaGuia;
    private int _indicePaso;

    /// <summary>¿Hay una guía paso a paso en curso? (muestra la franja de guía).</summary>
    [ObservableProperty]
    private bool _enGuia;

    /// <summary>El paso que se muestra ahora mismo.</summary>
    [ObservableProperty]
    private PasoGuia? _pasoActual;

    /// <summary>Texto "Paso X de N".</summary>
    [ObservableProperty]
    private string _progresoGuia = "";

    public bool HayPasoAnterior => _indicePaso > 0;
    public bool EsUltimoPaso => _temaGuia is not null && _indicePaso >= _temaGuia.Pasos.Count - 1;

    /// <summary>¿La persona está escribiendo un reporte de problema? (cambia a dónde va el texto).</summary>
    [ObservableProperty]
    private bool _enReporte;

    /// <summary>La conversación visible.</summary>
    public ObservableCollection<MensajeAsistente> Mensajes { get; } = [];

    /// <summary>
    /// La persona pidió una acción "a un click" (ej. "Llévame a Préstamos").
    /// El shell (MainViewModel) la atiende navegando; el bot NUNCA ejecuta la
    /// operación destructiva por su cuenta.
    /// </summary>
    public event Action<AccionAsistente>? AccionSolicitada;

    /// <summary>Pide abrir una URL externa (WhatsApp para enviar un reporte). Lo atiende la vista.</summary>
    public event Action<string>? AbrirUrlSolicitado;

    /// <summary>
    /// Ajusta el asistente al modo activo de la suite (lo llama el shell al
    /// cambiar de estancia). Reinicia la conversación: las sugerencias cambian.
    /// </summary>
    public void SincronizarModo(ModoApp modo)
    {
        _modo = modo;
        _saludado = false;
        AjustarEstadoReposo();
        Mensajes.Clear();
        _historialClaude.Clear();   // el hilo con Claude es por estancia
        if (Abierto) Saludar();
    }

    partial void OnAbiertoChanged(bool value)
    {
        if (!value) { AjustarEstadoReposo(); return; }
        if (!_saludado) Saludar();
        _ = MostrarEvolucionSiCorrespondeAsync();
    }

    [RelayCommand]
    private void Alternar() => Abierto = !Abierto;

    [RelayCommand]
    private void Cerrar()
    {
        Abierto = false;
        AjustarEstadoReposo();
    }

    /// <summary>
    /// Deja al personaje en su pose de reposo: NEUTRA normalmente, o TRISTE si se
    /// agotaron los tokens (se mantiene triste hasta que se repongan).
    /// </summary>
    private void AjustarEstadoReposo()
        => EstadoPersonaje = _claude.TokensAgotados ? EstadoAsistente.Triste : EstadoAsistente.Quieto;

    /// <summary>
    /// Animación de "evolución": la primera vez que se abre Chispa ya con la
    /// inteligencia activa, hace una pequeña secuencia (piensa → se asombra → se
    /// pone feliz) y lo cuenta en el chat. Se muestra una sola vez por activación.
    /// </summary>
    private async Task MostrarEvolucionSiCorrespondeAsync()
    {
        if (!_claude.EstaDisponible || _ajustes.EvolucionInteligenciaMostrada) return;
        _ajustes.EvolucionInteligenciaMostrada = true;
        _ajustes.Guardar();

        EstadoPersonaje = EstadoAsistente.Pensando;
        await Task.Delay(600);
        EstadoPersonaje = EstadoAsistente.Asombrado;
        await Task.Delay(700);
        EstadoPersonaje = EstadoAsistente.Feliz;
        Mensajes.Add(MensajeAsistente.DelBot(
            "¡Evolucioné! 🎉 Ya tengo la inteligencia de Claude activada: ahora entiendo lo " +
            "que me escribes con tus palabras y puedo ayudarte con más detalle. Pregúntame lo que necesites."));
        await Task.Delay(900);
        AjustarEstadoReposo();
    }

    /// <summary>¿El texto es algo ligero (gracias, un chiste simple)? Para que Chispa se ría.</summary>
    private static bool EsAlgoLigero(string texto)
    {
        var t = texto.ToLowerInvariant();
        return t.Contains("jaja") || t.Contains("jeje") || t.Contains("gracias") ||
               t.Contains("😂") || t.Contains("🤣") || t.Contains("chiste") || t.Contains("broma");
    }

    [RelayCommand(CanExecute = nameof(PuedeEnviar))]
    private async Task EnviarAsync()
    {
        var consulta = Consulta.Trim();
        if (consulta.Length == 0) return;

        Mensajes.Add(MensajeAsistente.DeLaPersona(consulta));
        Consulta = "";

        // En modo reporte, lo que escribe la persona es el "qué pasó", no una búsqueda.
        if (EnReporte) { GuardarReporte(consulta); return; }

        // Si la inteligencia está activada, la pregunta libre va a Claude. El guión
        // sigue vivo para las sugerencias, las guías paso a paso y como respaldo si
        // Claude no pudo (sin internet, sin saldo).
        if (_claude.EstaDisponible)
        {
            if (await ResponderConClaudeAsync(consulta)) return;
            // Claude no pudo: caemos al guión offline (abajo).
        }

        ResponderConGuion(consulta);
    }

    /// <summary>
    /// Pregunta a Claude y muestra su respuesta. Devuelve false si no se pudo
    /// (para que la llamadora caiga al guión offline).
    /// </summary>
    private async Task<bool> ResponderConClaudeAsync(string consulta)
    {
        Pensando = true;
        EstadoPersonaje = EstadoAsistente.Pensando;
        try
        {
            _historialClaude.Add(new MensajeChat("user", consulta));
            var respuesta = await _claude.PreguntarAsync(_historialClaude);
            if (!respuesta.Ok)
            {
                // Quitamos el turno que no obtuvo respuesta para no enredar el hilo.
                _historialClaude.RemoveAt(_historialClaude.Count - 1);

                // Si fue por falta de tokens, Chispa se pone TRISTE y lo dice; no
                // caemos al guión offline (el problema no es la pregunta).
                if (_claude.TokensAgotados)
                {
                    EstadoPersonaje = EstadoAsistente.Triste;
                    Mensajes.Add(MensajeAsistente.DelBot(
                        "Se me acabaron los tokens del día. 😢 Me quedo con mi guía básica por " +
                        "ahora; mañana (o cuando el técnico suba el tope) vuelvo a estar al 100%."));
                    return true;
                }
                return false;
            }

            _historialClaude.Add(new MensajeChat("assistant", respuesta.Texto));
            EstadoPersonaje = EsAlgoLigero(consulta) ? EstadoAsistente.Riendo : EstadoAsistente.Hablando;
            Mensajes.Add(MensajeAsistente.DelBot(respuesta.Texto));
            await Task.Delay(700);
            AjustarEstadoReposo();
            return true;
        }
        finally
        {
            Pensando = false;
        }
    }

    /// <summary>Respuesta por el guión offline (coincidencia por palabras clave).</summary>
    private void ResponderConGuion(string consulta)
    {
        var encontrados = _asistente.Buscar(consulta, _modo);
        if (encontrados.Count == 0)
        {
            EstadoPersonaje = EstadoAsistente.Error;
            Mensajes.Add(MensajeAsistente.DelBot(
                "No encontré nada sobre eso. Pruébalo con otras palabras, o toca el " +
                "botón de Ayuda abajo para llamar a tu desarrollador."));
            return;
        }

        if (encontrados.Count == 1)
        {
            ResponderConTema(encontrados[0]);
            return;
        }

        EstadoPersonaje = EstadoAsistente.Hablando;
        Mensajes.Add(new MensajeAsistente
        {
            DeUsuario = false,
            Texto = "Esto encontré. Toca lo que necesitas:",
            Opciones = encontrados
        });
    }

    private bool PuedeEnviar() => !Pensando && !string.IsNullOrWhiteSpace(Consulta);

    [RelayCommand]
    private void MostrarTema(TemaAsistente? tema)
    {
        if (tema is null) return;
        ResponderConTema(tema);
    }

    [RelayCommand]
    private void EjecutarAccion(AccionAsistente? accion)
    {
        if (accion is null) return;
        EstadoPersonaje = EstadoAsistente.Senalando;
        AccionSolicitada?.Invoke(accion);
    }

    /// <summary>Arranca la guía paso a paso de un tema (muestra un paso a la vez).</summary>
    [RelayCommand]
    private void IniciarGuia(TemaAsistente? tema)
    {
        if (tema is null || tema.Pasos.Count == 0) return;
        _temaGuia = tema;
        _indicePaso = 0;
        EnGuia = true;
        EstadoPersonaje = EstadoAsistente.Senalando;
        RefrescarPaso();
    }

    [RelayCommand]
    private void SiguientePaso()
    {
        if (_temaGuia is null) return;
        if (EsUltimoPaso) { TerminarGuia(celebrar: true); return; }
        _indicePaso++;
        RefrescarPaso();
    }

    [RelayCommand]
    private void PasoAnterior()
    {
        if (_temaGuia is null || _indicePaso == 0) return;
        _indicePaso--;
        RefrescarPaso();
    }

    [RelayCommand]
    private void SalirDeGuia() => TerminarGuia(celebrar: false);

    /// <summary>Pone al bot en modo "reportar un problema": lo próximo que se escribe se guarda.</summary>
    [RelayCommand]
    private void ComenzarReporte()
    {
        EnReporte = true;
        EstadoPersonaje = EstadoAsistente.Hablando;
        Mensajes.Add(MensajeAsistente.DelBot(
            "Cuéntame qué pasó: qué estabas haciendo y qué salió mal. Lo guardo y te " +
            "ayudo a enviármelo. (Escríbelo abajo y pulsa Enviar.)"));
    }

    private void GuardarReporte(string nota)
    {
        EnReporte = false;
        var incidente = new Incidente(
            DateTime.UtcNow, IncidenteService.VersionApp(), _modo.ToString(),
            string.IsNullOrWhiteSpace(ContextoPantalla) ? "—" : ContextoPantalla,
            SesionActual.Username ?? "—", nota, DetalleTecnico: null);

        _incidentes.Registrar(incidente);
        EstadoPersonaje = EstadoAsistente.Hablando;

        var url = $"{Soporte.UrlWhatsApp}?text={Uri.EscapeDataString(IncidenteService.ResumenParaEnvio(incidente))}";
        Mensajes.Add(new MensajeAsistente
        {
            DeUsuario = false,
            Texto = "Listo, guardé el reporte. Si quieres, envíamelo ahora por WhatsApp:",
            UrlEnvio = url
        });
    }

    [RelayCommand]
    private void EnviarReporte(string? url)
    {
        if (!string.IsNullOrEmpty(url)) AbrirUrlSolicitado?.Invoke(url);
    }

    private void RefrescarPaso()
    {
        if (_temaGuia is null) return;
        PasoActual = _temaGuia.Pasos[_indicePaso];
        ProgresoGuia = $"Paso {_indicePaso + 1} de {_temaGuia.Pasos.Count}";
        OnPropertyChanged(nameof(HayPasoAnterior));
        OnPropertyChanged(nameof(EsUltimoPaso));
    }

    private void TerminarGuia(bool celebrar)
    {
        EnGuia = false;
        PasoActual = null;
        _temaGuia = null;
        _indicePaso = 0;
        if (celebrar)
        {
            EstadoPersonaje = EstadoAsistente.Celebrando;
            Mensajes.Add(MensajeAsistente.DelBot("¡Listo! Lo hiciste. Si necesitas otra cosa, aquí estoy."));
        }
    }

    private void ResponderConTema(TemaAsistente tema)
    {
        // Si trae pasos o una acción, el personaje "señala"; si es solo texto, "habla".
        EstadoPersonaje = tema.Pasos.Count > 0 || tema.Accion is not null
            ? EstadoAsistente.Senalando
            : EstadoAsistente.Hablando;

        Mensajes.Add(new MensajeAsistente
        {
            DeUsuario = false,
            Texto = tema.Respuesta,
            Tema = tema
        });
    }

    private void Saludar()
    {
        _saludado = true;
        EstadoPersonaje = EstadoAsistente.Hablando;
        Mensajes.Add(MensajeAsistente.DelBot(
            "¡Hola! Soy tu asistente. Escríbeme tu duda con tus palabras, o toca una de estas:"));

        var sugerencias = _asistente.Sugerencias(_modo);
        if (sugerencias.Count > 0)
        {
            Mensajes.Add(new MensajeAsistente
            {
                DeUsuario = false,
                Texto = "",
                Opciones = sugerencias
            });
        }
    }
}
