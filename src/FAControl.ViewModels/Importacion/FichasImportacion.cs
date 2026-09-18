using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using FAControl.Common;
using FAControl.Models;
using FAControl.Services;
using FAControl.Services.Importacion;

namespace FAControl.ViewModels.Importacion;

/// <summary>
/// Lo que la pantalla muestra junto a un campo: ⚠ amarillo, ⓘ gris, o nada.
/// </summary>
public sealed record EstadoCampo(bool Advertencia, bool Falta, string Mensaje)
{
    public static readonly EstadoCampo Limpio = new(false, false, string.Empty);

    /// <summary>Solo se confirma un ⚠: un campo vacío no se confirma, se llena.</summary>
    public bool PuedeConfirmar => Advertencia;

    public static EstadoCampo De(IEnumerable<Hallazgo> hallazgos, string campo)
    {
        var delCampo = hallazgos.Where(h => h.Campo == campo).ToList();
        if (delCampo.Count == 0)
            return Limpio;
        // Si hay los dos, primero lo que falta y después la pista de por qué
        var mensaje = string.Join(Environment.NewLine + Environment.NewLine,
            delCampo.OrderBy(h => h.Nivel == NivelHallazgo.Falta ? 0 : 1).Select(h => h.Mensaje).Distinct());
        return new EstadoCampo(
            delCampo.Any(h => h.Nivel == NivelHallazgo.Advertencia),
            delCampo.Any(h => h.Nivel == NivelHallazgo.Falta),
            mensaje);
    }
}

/// <summary>
/// Un préstamo importado, editable. Los números se editan como texto (igual
/// que en Nuevo Préstamo) y se vuelven a validar a cada cambio.
///
/// EDITAR ES CONFIRMAR. Si el usuario cambia un valor, ya lo miró: sus ⚠ se
/// apagan. Si lo deja igual, tiene que confirmarlo con el botón del aviso.
///
/// CADA CAMPO SABE DE DÓNDE VINO (2026-09-14). Un préstamo se puede completar
/// con un segundo archivo: lo que llega de ese archivo trae SUS avisos, y si es
/// una foto, sus números se confirman aunque el primer archivo fuera un PDF.
/// Por eso lo de "salió de una foto" se guarda por campo y no por préstamo.
/// </summary>
public sealed partial class PrestamoImportacionVm : ObservableObject
{
    private static readonly CultureInfo CulturaRd = Textos.CulturaRd;

    private static readonly string[] Campos =
    [
        CamposImportacion.Capital, CamposImportacion.Tasa, CamposImportacion.Cuotas, CamposImportacion.Metodo,
        CamposImportacion.Modalidad, CamposImportacion.FechaPrestamo, CamposImportacion.PrimerPago,
        CamposImportacion.CuotaInicioCapital, CamposImportacion.Garantia
    ];

    private PrestamoLeido _leido;
    private readonly Action _alCambiar;
    private readonly Dictionary<string, object?> _originales = [];
    private bool _cargando;

    public HashSet<string> Confirmados { get; } = [];

    /// <summary>Campos cuyo valor actual salió de una foto (y no se editó desde entonces).</summary>
    public HashSet<string> CamposDesdeOcr { get; } = [];

    public IReadOnlyList<Opcion<MetodoAmortizacion>> Metodos { get; }
    public IReadOnlyList<Opcion<Modalidad>> Modalidades { get; }

    public PrestamoImportacionVm(PrestamoLeido leido, bool desdeOcr, Action alCambiar,
        IReadOnlyList<Opcion<MetodoAmortizacion>> metodos, IReadOnlyList<Opcion<Modalidad>> modalidades)
    {
        _leido = leido;
        _alCambiar = alCambiar;
        Metodos = metodos;
        Modalidades = modalidades;
        if (desdeOcr)
            foreach (var campo in CamposImportacion.Numericos.Where(Campos.Contains))
                CamposDesdeOcr.Add(campo);
        Cargar(leido);
    }

    [ObservableProperty] private string _capitalTexto = string.Empty;
    [ObservableProperty] private string _tasaTexto = string.Empty;
    [ObservableProperty] private string _cuotasTexto = string.Empty;
    [ObservableProperty] private string _inicioCapitalTexto = string.Empty;
    [ObservableProperty] private Opcion<MetodoAmortizacion>? _metodo;
    [ObservableProperty] private Opcion<Modalidad>? _modalidad;
    [ObservableProperty] private DateTime? _fechaPrestamo;
    [ObservableProperty] private DateTime? _primerPago;
    [ObservableProperty] private string _garantia = string.Empty;
    [ObservableProperty] private string _notas = string.Empty;

    /// <summary>Ya se registró: se muestra con su código y no se edita más.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Editable), nameof(MostrarAvisoSinDatos))]
    private string? _codigoRegistrado;
    public long? PrestamoIdRegistrado { get; set; }
    public bool Editable => CodigoRegistrado is null;

    /// <summary>
    /// Ningún dato del préstamo vino en el documento (traía solo el cliente, o
    /// es un préstamo agregado a mano): la pantalla lo dice arriba.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MostrarAvisoSinDatos))]
    private bool _sinDatosEnElDocumento;

    public bool MostrarAvisoSinDatos => SinDatosEnElDocumento && Editable;

    [ObservableProperty] private IReadOnlyList<Hallazgo> _hallazgos = [];
    [ObservableProperty] private string _resumenTexto = string.Empty;

    public EstadoCampo EstadoCapital => EstadoCampo.De(Hallazgos, CamposImportacion.Capital);
    public EstadoCampo EstadoTasa => EstadoCampo.De(Hallazgos, CamposImportacion.Tasa);
    public EstadoCampo EstadoCuotas => EstadoCampo.De(Hallazgos, CamposImportacion.Cuotas);
    public EstadoCampo EstadoMetodo => EstadoCampo.De(Hallazgos, CamposImportacion.Metodo);
    public EstadoCampo EstadoModalidad => EstadoCampo.De(Hallazgos, CamposImportacion.Modalidad);
    public EstadoCampo EstadoFechaPrestamo => EstadoCampo.De(Hallazgos, CamposImportacion.FechaPrestamo);
    public EstadoCampo EstadoPrimerPago => EstadoCampo.De(Hallazgos, CamposImportacion.PrimerPago);
    public EstadoCampo EstadoInicioCapital => EstadoCampo.De(Hallazgos, CamposImportacion.CuotaInicioCapital);

    public bool UsaInicioCapital => Metodo?.Valor.UsaCuotaInicioCapital() == true;
    public bool Listo => ValidadorImportacion.SePuedeRegistrar(Hallazgos);
    public int Pendientes => Hallazgos.Count(h => h.Bloquea);

    partial void OnCapitalTextoChanged(string value) => Cambio(CamposImportacion.Capital);
    partial void OnTasaTextoChanged(string value) => Cambio(CamposImportacion.Tasa);
    partial void OnCuotasTextoChanged(string value) => Cambio(CamposImportacion.Cuotas);
    partial void OnInicioCapitalTextoChanged(string value) => Cambio(CamposImportacion.CuotaInicioCapital);
    partial void OnMetodoChanged(Opcion<MetodoAmortizacion>? value)
    {
        OnPropertyChanged(nameof(UsaInicioCapital));
        Cambio(CamposImportacion.Metodo);
    }
    partial void OnModalidadChanged(Opcion<Modalidad>? value) => Cambio(CamposImportacion.Modalidad);
    partial void OnFechaPrestamoChanged(DateTime? value) => Cambio(CamposImportacion.FechaPrestamo);
    partial void OnPrimerPagoChanged(DateTime? value) => Cambio(CamposImportacion.PrimerPago);
    partial void OnGarantiaChanged(string value) => Cambio(CamposImportacion.Garantia);

    /// <summary>Pone en pantalla los valores de <paramref name="leido"/> sin tomarlos como editados.</summary>
    private void Cargar(PrestamoLeido leido)
    {
        _cargando = true;
        _leido = leido;
        CapitalTexto = leido.Capital?.ToString("#,##0.00", CulturaRd) ?? string.Empty;
        TasaTexto = leido.TasaMensual?.ToString("0.####", CulturaRd) ?? string.Empty;
        CuotasTexto = leido.Cuotas?.ToString(CulturaRd) ?? string.Empty;
        InicioCapitalTexto = leido.CuotaInicioCapital?.ToString(CulturaRd) ?? string.Empty;
        Metodo = Metodos.FirstOrDefault(m => m.Valor == leido.Metodo);
        Modalidad = Modalidades.FirstOrDefault(m => m.Valor == leido.Modalidad);
        FechaPrestamo = leido.FechaPrestamo?.ToDateTime(TimeOnly.MinValue);
        PrimerPago = leido.PrimerPago?.ToDateTime(TimeOnly.MinValue);
        Garantia = leido.Garantia ?? string.Empty;
        Notas = leido.Notas ?? string.Empty;
        SinDatosEnElDocumento = leido.EstaVacio;

        foreach (var (campo, valor) in Valores())
            _originales[campo] = valor;
        _cargando = false;
        OnPropertyChanged(nameof(UsaInicioCapital));
        Revalidar();
    }

    private void Cambio(string campo)
    {
        if (_cargando)
            return;
        var actual = Valores().First(v => v.Campo == campo).Valor;
        if (!Equals(actual, _originales.GetValueOrDefault(campo)))
        {
            Confirmados.Add(campo);
            CamposDesdeOcr.Remove(campo);   // lo escribió una persona: ya no es de la foto
        }
        Revalidar();
        _alCambiar();
    }

    public void Confirmar(string campo)
    {
        Confirmados.Add(campo);
        Revalidar();
        _alCambiar();
    }

    /// <summary>
    /// Completa este préstamo con lo que trajo OTRO archivo (pedido 2026-09-14).
    ///
    /// Solo toma del archivo nuevo los campos que tienen valor en él, y los pisa
    /// únicamente si están vacíos acá o si el usuario pidió reemplazar. Lo que se
    /// toma llega CON sus avisos de lectura y, si viene de una foto, con su aviso
    /// de foto: nada entra confirmado por el solo hecho de llegar.
    /// </summary>
    public void Completar(PrestamoLeido nuevo, bool desdeOcr, bool reemplazar)
    {
        var actual = Actual(out _);
        // Un préstamo que no vino en ningún documento tiene la frecuencia
        // mensual propuesta: no cuenta como "ya llenada" para no bloquear el completado.
        var actualVacio = actual.EstaVacio;

        bool Toma<T>(T? deNuevo, T? deActual, string campo) where T : struct =>
            deNuevo is not null && (deActual is null || reemplazar || (actualVacio && campo == CamposImportacion.Modalidad));
        bool TomaTexto(string? deNuevo, string? deActual) =>
            !string.IsNullOrWhiteSpace(deNuevo) && (string.IsNullOrWhiteSpace(deActual) || reemplazar);

        var tomados = new HashSet<string>();
        T? Elegir<T>(T? deNuevo, T? deActual, string campo) where T : struct
        {
            if (!Toma(deNuevo, deActual, campo))
                return deActual;
            tomados.Add(campo);
            return deNuevo;
        }

        var garantia = actual.Garantia;
        if (TomaTexto(nuevo.Garantia, actual.Garantia))
        {
            garantia = nuevo.Garantia;
            tomados.Add(CamposImportacion.Garantia);
        }

        var combinado = actual with
        {
            Capital = Elegir(nuevo.Capital, actual.Capital, CamposImportacion.Capital),
            TasaMensual = Elegir(nuevo.TasaMensual, actual.TasaMensual, CamposImportacion.Tasa),
            Cuotas = Elegir(nuevo.Cuotas, actual.Cuotas, CamposImportacion.Cuotas),
            Metodo = Elegir(nuevo.Metodo, actual.Metodo, CamposImportacion.Metodo),
            Modalidad = Elegir(nuevo.Modalidad, actual.Modalidad, CamposImportacion.Modalidad),
            FechaPrestamo = Elegir(nuevo.FechaPrestamo, actual.FechaPrestamo, CamposImportacion.FechaPrestamo),
            PrimerPago = Elegir(nuevo.PrimerPago, actual.PrimerPago, CamposImportacion.PrimerPago),
            CuotaInicioCapital = Elegir(nuevo.CuotaInicioCapital, actual.CuotaInicioCapital, CamposImportacion.CuotaInicioCapital),
            Garantia = garantia,
            InteresAnotado = nuevo.InteresAnotado ?? actual.InteresAnotado,
            AbonoCapitalAnotado = nuevo.AbonoCapitalAnotado ?? actual.AbonoCapitalAnotado,
            CuotaAnotada = nuevo.CuotaAnotada ?? actual.CuotaAnotada,
            Notas = string.Join(Environment.NewLine, new[] { Notas, nuevo.Notas }.Where(n => !string.IsNullOrWhiteSpace(n))),
            // Los avisos de cada campo, del archivo del que salió su valor
            AvisosDeLectura = [.. actual.AvisosDeLectura.Where(a => !tomados.Contains(a.Campo)),
                               .. nuevo.AvisosDeLectura.Where(a => tomados.Contains(a.Campo))]
        };

        foreach (var campo in tomados)
        {
            Confirmados.Remove(campo);
            CamposDesdeOcr.Remove(campo);
            if (desdeOcr && CamposImportacion.Numericos.Contains(campo))
                CamposDesdeOcr.Add(campo);
        }

        Cargar(combinado);
        _alCambiar();
    }

    private IEnumerable<(string Campo, object? Valor)> Valores() =>
    [
        (CamposImportacion.Capital, CapitalTexto), (CamposImportacion.Tasa, TasaTexto),
        (CamposImportacion.Cuotas, CuotasTexto), (CamposImportacion.CuotaInicioCapital, InicioCapitalTexto),
        (CamposImportacion.Metodo, Metodo?.Valor), (CamposImportacion.Modalidad, Modalidad?.Valor),
        (CamposImportacion.FechaPrestamo, FechaPrestamo), (CamposImportacion.PrimerPago, PrimerPago),
        (CamposImportacion.Garantia, Garantia)
    ];

    /// <summary>Lo que hay en pantalla, como lo entiende el validador.</summary>
    public PrestamoLeido Actual(out List<Hallazgo> errores)
    {
        var encontrados = new List<Hallazgo>();
        errores = encontrados;

        decimal? Numero(string texto, string campo, bool porcentaje = false)
        {
            if (string.IsNullOrWhiteSpace(texto))
                return null;
            if (decimal.TryParse(texto.Replace("RD$", string.Empty).Replace("%", string.Empty).Trim(),
                    NumberStyles.Number, CulturaRd, out var n))
                return n;
            encontrados.Add(new Hallazgo(campo, NivelHallazgo.Advertencia,
                porcentaje ? $"\"{texto}\" no es un porcentaje. Escribe solo el número (ej. 3)."
                           : $"\"{texto}\" no es un número. Escribe solo el número (ej. 150,000).", true));
            return null;
        }
        int? Entero(string texto, string campo)
        {
            if (string.IsNullOrWhiteSpace(texto))
                return null;
            if (int.TryParse(texto.Trim(), NumberStyles.Integer, CulturaRd, out var n))
                return n;
            encontrados.Add(new Hallazgo(campo, NivelHallazgo.Advertencia, $"\"{texto}\" no es un número entero.", true));
            return null;
        }

        return _leido with
        {
            Capital = Numero(CapitalTexto, CamposImportacion.Capital),
            TasaMensual = Numero(TasaTexto, CamposImportacion.Tasa, porcentaje: true),
            Cuotas = Entero(CuotasTexto, CamposImportacion.Cuotas),
            CuotaInicioCapital = UsaInicioCapital ? Entero(InicioCapitalTexto, CamposImportacion.CuotaInicioCapital) : null,
            Metodo = Metodo?.Valor,
            Modalidad = Modalidad?.Valor,
            FechaPrestamo = FechaPrestamo is { } f ? DateOnly.FromDateTime(f) : null,
            PrimerPago = PrimerPago is { } p ? DateOnly.FromDateTime(p) : null,
            Garantia = string.IsNullOrWhiteSpace(Garantia) ? null : Garantia.Trim()
        };
    }

    public void Revalidar()
    {
        var actual = Actual(out var errores);
        var hallazgos = ValidadorImportacion.ValidarPrestamo(actual, false, Confirmados).ToList();
        hallazgos.AddRange(errores);   // un texto que no es número NO se confirma: se corrige

        bool TieneValor(string campo) => campo switch
        {
            CamposImportacion.Capital => actual.Capital is not null,
            CamposImportacion.Tasa => actual.TasaMensual is not null,
            CamposImportacion.Cuotas => actual.Cuotas is not null,
            CamposImportacion.FechaPrestamo => actual.FechaPrestamo is not null,
            CamposImportacion.PrimerPago => actual.PrimerPago is not null,
            CamposImportacion.CuotaInicioCapital => actual.CuotaInicioCapital is not null,
            _ => false
        };
        hallazgos.AddRange(CamposDesdeOcr.Where(c => TieneValor(c) && !Confirmados.Contains(c))
            .Select(ValidadorImportacion.AvisoDeFoto));

        Hallazgos = hallazgos;
        ResumenTexto = Resumir(actual);

        foreach (var nombre in new[] { nameof(EstadoCapital), nameof(EstadoTasa), nameof(EstadoCuotas),
                     nameof(EstadoMetodo), nameof(EstadoModalidad), nameof(EstadoFechaPrestamo),
                     nameof(EstadoPrimerPago), nameof(EstadoInicioCapital), nameof(Listo), nameof(Pendientes) })
            OnPropertyChanged(nombre);
    }

    /// <summary>"Cuota RD$ 12,833.33 · Total RD$ 231,000.00": para ver de un vistazo si tiene sentido.</summary>
    private static string Resumir(PrestamoLeido p)
    {
        if (p.Capital is not { } c || p.TasaMensual is not { } t || p.Cuotas is not { } n ||
            p.Metodo is not { } m || p.Modalidad is not { } mod || c <= 0 || n <= 0)
            return "Completa capital, tasa, cuotas, método y frecuencia para ver la cuota.";
        try
        {
            var servicio = new AmortizacionService();
            var tabla = servicio.Calcular(new ParametrosAmortizacion(c, t, n, mod, m,
                p.PrimerPago ?? FechaNegocio.Hoy, p.CuotaInicioCapital));
            var r = servicio.Resumir(tabla);
            return $"Primera cuota RD$ {r.CuotaFija.ToString("N2", CulturaRd)}  ·  " +
                   $"Interés total RD$ {r.InteresTotal.ToString("N2", CulturaRd)}  ·  " +
                   $"Total a pagar RD$ {r.TotalAPagar.ToString("N2", CulturaRd)}";
        }
        catch (ArgumentException ex)
        {
            return ex.Message;
        }
    }

    /// <summary>Para registrar. Solo se llama con <see cref="Listo"/> en true.</summary>
    public NuevoPrestamo ANuevoPrestamo()
    {
        var p = Actual(out _);
        return new NuevoPrestamo(
            ClienteId: 0,
            MontoCapital: p.Capital!.Value,
            TasaInteresMensual: p.TasaMensual!.Value,
            PlazoCuotas: p.Cuotas!.Value,
            Modalidad: p.Modalidad!.Value,
            Metodo: p.Metodo!.Value,
            FechaPrimerPago: p.PrimerPago!.Value,
            Garantia: p.Garantia,
            Notas: string.IsNullOrWhiteSpace(Notas) ? null : Notas.Trim(),
            CuotaInicioCapital: p.CuotaInicioCapital,
            // 049: el lector ya sacaba "Fecha del préstamo" del documento y se
            // descartaba al registrar. Ahora se guarda.
            FechaPrestamo: p.FechaPrestamo);
    }
}

/// <summary>
/// Un cliente importado con sus préstamos. Si el documento traía solo el
/// préstamo (tabla de amortización, pagaré sin datos), los campos vienen
/// vacíos con su ⓘ y el usuario los llena acá mismo (pedido 2026-09-14).
/// </summary>
public sealed partial class ClienteImportacionVm : ObservableObject
{
    private IReadOnlyList<Hallazgo> _avisosDeLectura;
    private readonly Action _alCambiar;
    private readonly Dictionary<string, string> _originales = [];
    private bool _cargando;

    public HashSet<string> Confirmados { get; } = [];
    public HashSet<string> CamposDesdeOcr { get; } = [];
    public ObservableCollection<PrestamoImportacionVm> Prestamos { get; } = [];

    /// <summary>Lo que el papel decía de la persona sin campo propio ("comerciante").</summary>
    [ObservableProperty] private string? _observaciones;

    /// <summary>El documento no traía ningún dato del cliente.</summary>
    [ObservableProperty] private bool _sinDatosEnElDocumento;

    public ClienteImportacionVm(FichaImportada ficha, bool desdeOcr, Action alCambiar)
    {
        _avisosDeLectura = ficha.AvisosDelCliente;
        _alCambiar = alCambiar;
        if (desdeOcr)
        {
            CamposDesdeOcr.Add(CamposImportacion.Cedula);
            CamposDesdeOcr.Add(CamposImportacion.Telefono);
        }
        Cargar(ficha.Cliente);
    }

    [ObservableProperty] private string _nombre = string.Empty;
    [ObservableProperty] private string _apellido = string.Empty;
    [ObservableProperty] private string _cedula = string.Empty;
    [ObservableProperty] private string _telefono = string.Empty;
    [ObservableProperty] private string _direccion = string.Empty;
    [ObservableProperty] private string _email = string.Empty;

    /// <summary>
    /// Ya existe en FAControl con esa cédula: sus préstamos se le agregan y sus
    /// datos NO se tocan (no se pisa lo que ya estaba cargado).
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EsExistente), nameof(ExistenteTexto), nameof(CamposEditables))]
    private Cliente? _existente;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CamposEditables))]
    private bool _registrado;

    [ObservableProperty] private bool _omitido;
    [ObservableProperty] private IReadOnlyList<Hallazgo> _hallazgos = [];

    public bool EsExistente => Existente is not null;
    public bool CamposEditables => !EsExistente && !Registrado;
    public string ExistenteTexto => Existente is null ? string.Empty
        : $"Este cliente ya existe en FAControl: {Existente.NombreCompleto} ({Existente.Cedula}). " +
          "Los préstamos se le agregan y sus datos no se modifican.";

    public EstadoCampo EstadoNombre => EstadoCampo.De(Hallazgos, CamposImportacion.Nombre);
    public EstadoCampo EstadoApellido => EstadoCampo.De(Hallazgos, CamposImportacion.Apellido);
    public EstadoCampo EstadoCedula => EstadoCampo.De(Hallazgos, CamposImportacion.Cedula);
    public EstadoCampo EstadoTelefono => EstadoCampo.De(Hallazgos, CamposImportacion.Telefono);
    public EstadoCampo EstadoDireccion => EstadoCampo.De(Hallazgos, CamposImportacion.Direccion);
    public EstadoCampo EstadoEmail => EstadoCampo.De(Hallazgos, CamposImportacion.Email);

    /// <summary>Se puede registrar: el cliente y TODOS sus préstamos sin pendientes.</summary>
    public bool Listo => ValidadorImportacion.SePuedeRegistrar(Hallazgos) &&
                         Prestamos.Count > 0 && Prestamos.All(p => p.Listo || !p.Editable);

    public int Pendientes => Hallazgos.Count(h => h.Bloquea) + Prestamos.Where(p => p.Editable).Sum(p => p.Pendientes);

    public string TituloTexto => string.IsNullOrWhiteSpace($"{Nombre}{Apellido}")
        ? "Cliente sin nombre"
        : $"{Nombre} {Apellido}".Trim();

    partial void OnNombreChanged(string value) => Cambio(CamposImportacion.Nombre, value);
    partial void OnApellidoChanged(string value) => Cambio(CamposImportacion.Apellido, value);
    partial void OnCedulaChanged(string value) => Cambio(CamposImportacion.Cedula, value);
    partial void OnTelefonoChanged(string value) => Cambio(CamposImportacion.Telefono, value);
    partial void OnDireccionChanged(string value) => Cambio(CamposImportacion.Direccion, value);
    partial void OnEmailChanged(string value) => Cambio(CamposImportacion.Email, value);
    partial void OnExistenteChanged(Cliente? value) => Revalidar();

    private void Cargar(ClienteLeido c)
    {
        _cargando = true;
        Nombre = c.Nombre ?? string.Empty;
        Apellido = c.Apellido ?? string.Empty;
        Cedula = c.Cedula ?? string.Empty;
        Telefono = c.Telefono ?? string.Empty;
        Direccion = c.Direccion ?? string.Empty;
        Email = c.Email ?? string.Empty;
        Observaciones = c.Observaciones;
        SinDatosEnElDocumento = c.EstaVacio;

        foreach (var (campo, valor) in Valores())
            _originales[campo] = valor;
        _cargando = false;
        Revalidar();
    }

    private IEnumerable<(string Campo, string Valor)> Valores() =>
    [
        (CamposImportacion.Nombre, Nombre), (CamposImportacion.Apellido, Apellido),
        (CamposImportacion.Cedula, Cedula), (CamposImportacion.Telefono, Telefono),
        (CamposImportacion.Direccion, Direccion), (CamposImportacion.Email, Email)
    ];

    private void Cambio(string campo, string valor)
    {
        if (_cargando)
            return;
        if (valor != _originales.GetValueOrDefault(campo))
        {
            Confirmados.Add(campo);
            CamposDesdeOcr.Remove(campo);
        }
        Revalidar();
        _alCambiar();
    }

    public void Confirmar(string campo)
    {
        Confirmados.Add(campo);
        Revalidar();
        _alCambiar();
    }

    /// <summary>
    /// Completa el cliente con lo que trajo OTRO archivo (pedido 2026-09-14),
    /// con la misma regla que el préstamo: solo campos con valor, y solo pisa lo
    /// ya escrito si el usuario lo pidió.
    /// </summary>
    public void Completar(FichaImportada ficha, bool desdeOcr, bool reemplazar)
    {
        var n = ficha.Cliente;
        var tomados = new HashSet<string>();
        string Elegir(string? deNuevo, string actual, string campo)
        {
            if (string.IsNullOrWhiteSpace(deNuevo) || (!string.IsNullOrWhiteSpace(actual) && !reemplazar))
                return actual;
            tomados.Add(campo);
            return deNuevo;
        }

        var combinado = new ClienteLeido
        {
            Nombre = Elegir(n.Nombre, Nombre, CamposImportacion.Nombre),
            Apellido = Elegir(n.Apellido, Apellido, CamposImportacion.Apellido),
            Cedula = Elegir(n.Cedula, Cedula, CamposImportacion.Cedula),
            Telefono = Elegir(n.Telefono, Telefono, CamposImportacion.Telefono),
            Direccion = Elegir(n.Direccion, Direccion, CamposImportacion.Direccion),
            Email = Elegir(n.Email, Email, CamposImportacion.Email),
            Observaciones = string.Join(" · ", new[] { Observaciones, n.Observaciones }.Where(o => !string.IsNullOrWhiteSpace(o)))
        };

        _avisosDeLectura = [.. _avisosDeLectura.Where(a => !tomados.Contains(a.Campo)),
                            .. ficha.AvisosDelCliente.Where(a => tomados.Contains(a.Campo))];
        foreach (var campo in tomados)
        {
            Confirmados.Remove(campo);
            CamposDesdeOcr.Remove(campo);
            if (desdeOcr && CamposImportacion.Numericos.Contains(campo))
                CamposDesdeOcr.Add(campo);
        }

        Cargar(combinado);
        _alCambiar();
    }

    public void Revalidar()
    {
        if (EsExistente)
        {
            // Un cliente que ya existe no se valida: no se va a crear ni a tocar.
            Hallazgos = [];
        }
        else
        {
            var h = ValidadorImportacion.ValidarCliente(new ClienteLeido
            {
                Nombre = Nombre, Apellido = Apellido, Cedula = Cedula, Telefono = Telefono,
                Direccion = Direccion, Email = Email
            }, _avisosDeLectura.Where(a => !Confirmados.Contains(a.Campo)), false, Confirmados).ToList();

            var conValor = new Dictionary<string, bool>
            {
                [CamposImportacion.Cedula] = !string.IsNullOrWhiteSpace(Cedula),
                [CamposImportacion.Telefono] = !string.IsNullOrWhiteSpace(Telefono)
            };
            h.AddRange(CamposDesdeOcr.Where(c => conValor.GetValueOrDefault(c) && !Confirmados.Contains(c))
                .Select(ValidadorImportacion.AvisoDeFoto));
            Hallazgos = h;
        }

        foreach (var nombre in new[] { nameof(EstadoNombre), nameof(EstadoApellido), nameof(EstadoCedula),
                     nameof(EstadoTelefono), nameof(EstadoDireccion), nameof(EstadoEmail),
                     nameof(Listo), nameof(Pendientes), nameof(TituloTexto) })
            OnPropertyChanged(nombre);
    }

    /// <summary>Avisar que un préstamo cambió (Listo y Pendientes dependen de ellos).</summary>
    public void PrestamosCambiaron()
    {
        OnPropertyChanged(nameof(Listo));
        OnPropertyChanged(nameof(Pendientes));
    }

    public ClienteDatos ADatos()
    {
        var telefono = LectorValores.Telefono(Telefono) is { Duda: null } t ? t.Valor : Limpio(Telefono);
        var notas = string.IsNullOrWhiteSpace(Observaciones) ? null : $"Del documento importado: {Observaciones}";
        return new ClienteDatos(Cedula.Trim(), Nombre.Trim(), Apellido.Trim(), telefono,
            Limpio(Direccion), Limpio(Email), notas);
    }

    private static string? Limpio(string texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();
}
