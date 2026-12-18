using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FAControl.Common;

/// <summary>Tamaño de texto de la interfaz (pedido de Yuber 2026-07-10).</summary>
public enum TamanoTexto
{
    Pequeno,
    Mediano,
    Grande
}

/// <summary>
/// Preferencias locales del equipo (NO van a la base de datos: son por PC).
/// Se persisten como JSON junto al ejecutable.
/// </summary>
public class AjustesLocales
{
    public TamanoTexto TamanoTexto { get; set; } = TamanoTexto.Pequeno;

    /// <summary>
    /// Modo noche POR MODO (pedido de Yuber 2026-07-18): cada estancia recuerda
    /// su propio tema. Default: **DealControl arranca oscuro**, el resto claro.
    /// Editable en Configuración. Preferencia POR PC, no del negocio.
    /// La clave es <c>ModoApp.ToString()</c>.
    /// </summary>
    public Dictionary<string, bool> TemaOscuroPorModo { get; set; } = new();

    /// <summary>
    /// Arranque directo (pedido del cliente 2026-07-29): nombre del ModoApp que
    /// la app abre sola al iniciar, sin mostrar el launcher. Vacío = mostrar el
    /// launcher. Se marca en el launcher y se apaga en Configuración → Arranque.
    ///
    /// Solo aplica al ARRANQUE: si el usuario cierra sesión, vuelve a ver el
    /// launcher en esa misma corrida. Si no, quedaría encerrado en un modo sin
    /// forma de cambiar de estancia.
    /// </summary>
    public string ArranqueDirectoModo { get; set; } = string.Empty;

    /// <summary>El modo de arranque directo, o null si está apagado o guardado con basura.</summary>
    public ModoApp? ArranqueDirecto =>
        Enum.TryParse<ModoApp>(ArranqueDirectoModo, out var modo) ? modo : null;

    /// <summary>Fija el arranque directo (null = apagarlo). Llamar a <see cref="Guardar"/> aparte.</summary>
    public void FijarArranqueDirecto(ModoApp? modo) =>
        ArranqueDirectoModo = modo?.ToString() ?? string.Empty;

    /// <summary>Tema del modo: usa el default por modo si el usuario no lo cambió.</summary>
    public bool TemaOscuroDe(ModoApp modo) =>
        TemaOscuroPorModo.TryGetValue(modo.ToString(), out var oscuro)
            ? oscuro
            : modo == ModoApp.DealerControl;   // DealControl arranca en modo noche

    /// <summary>Fija (y recuerda) el tema del modo. Llamar a <see cref="Guardar"/> aparte.</summary>
    public void FijarTemaOscuro(ModoApp modo, bool oscuro) =>
        TemaOscuroPorModo[modo.ToString()] = oscuro;

    // Export automático a Excel (activable en Configuración)
    public bool ExportAutomaticoActivo { get; set; }
    public int ExportAutomaticoCadaDias { get; set; } = 30;
    public string? ExportAutomaticoCarpeta { get; set; }
    public DateTime? UltimaExportacionUtc { get; set; }

    // Respaldo automático de la BD (.sql). Pedido del cliente 2026-07-19:
    // cada N días o meses que el usuario elija. Apuntar la carpeta a la de
    // sincronización de OneDrive/Google Drive sube el respaldo a la nube solo.
    public bool RespaldoAutomaticoActivo { get; set; }
    public int RespaldoAutomaticoCada { get; set; } = 7;
    /// <summary>Unidad del intervalo: "dias" o "meses".</summary>
    public string RespaldoAutomaticoUnidad { get; set; } = "dias";
    public string? RespaldoAutomaticoCarpeta { get; set; }
    public DateTime? UltimoRespaldoUtc { get; set; }

    /// <summary>
    /// Motivo del último respaldo automático que falló, o null si el último salió
    /// bien. Existe desde el 2026-08-06: el respaldo automático corre solo al
    /// arrancar y su error solo iba al log, así que podía estar fallando meses
    /// sin que nadie se enterara. La pantalla de Configuración mostraba la fecha
    /// del último respaldo BUENO, que se lee igual que "todavía no toca".
    /// </summary>
    public string? UltimoRespaldoError { get; set; }
    public DateTime? UltimoRespaldoErrorUtc { get; set; }

    /// <summary>Días equivalentes del intervalo de respaldo (1 mes ≈ 30 días).</summary>
    public int RespaldoIntervaloEnDias =>
        Math.Max(1, RespaldoAutomaticoCada) * (RespaldoAutomaticoUnidad == "meses" ? 30 : 1);

    // Notificador de vencimientos al iniciar (pedido del cliente 2026-07-10)
    public bool AvisoVencidosActivo { get; set; } = true;
    /// <summary>Ids de clientes silenciados con "No volver a preguntar por este cliente".</summary>
    public List<long> AvisoVencidosSilenciados { get; set; } = [];

    // ---------- Datos del negocio (para el pagaré / contrato) ----------
    // Editables en Configuración. Aparecen en el encabezado del pagaré y como
    // el ACREEDOR al que el cliente debe pagar. Defaults: Familia Almonte.
    public string NombreNegocio { get; set; } = "Familia Almonte Auto Import SRL";
    /// <summary>Nombre del prestamista (acreedor que firma el pagaré).</summary>
    public string Prestamista { get; set; } = string.Empty;
    public string CiudadNegocio { get; set; } = string.Empty;
    public string TelefonoNegocio { get; set; } = string.Empty;
    public string EmailNegocio { get; set; } = string.Empty;
    /// <summary>RNC, opcional (comprobante fiscal — ver docs/NCF-DGII.md).</summary>
    public string RncNegocio { get; set; } = string.Empty;
    /// <summary>Plazo (días) que se concede en la intimación de pago antes de la vía legal.</summary>
    public int PlazoIntimacionDias { get; set; } = 15;

    // ---------- Pagaré notarial (plantilla del cliente 2026-08-26) ----------
    // Lo que se repite en TODAS las actas: el asiento social, quién firma por
    // la empresa, el notario y los dos testigos. Va en la configuración y no en
    // cada préstamo porque cambia una vez cada varios años, no por contrato.
    // Si algún día cambia el notario, se edita aquí y las actas nuevas salen con
    // el nuevo; las viejas ya están impresas y firmadas.

    /// <summary>Asiento social de la empresa, como lo escribe el acta.</summary>
    public string DireccionNegocio { get; set; } = string.Empty;

    /// <summary>Ciudad, municipio y provincia donde se instrumentan las actas.</summary>
    public string MunicipioActo { get; set; } = string.Empty;

    // --- El notario ---
    public string NotarioNombre { get; set; } = string.Empty;
    /// <summary>Matrícula del Colegio Dominicano de Notarios.</summary>
    public string NotarioMatricula { get; set; } = string.Empty;
    public string NotarioCedula { get; set; } = string.Empty;
    public string NotarioEstadoCivil { get; set; } = string.Empty;
    /// <summary>Domicilio profesional abierto.</summary>
    public string NotarioDomicilio { get; set; } = string.Empty;
    public string NotarioNacionalidad { get; set; } = "dominicano";

    // --- Quién firma por la acreedora ---
    // El nombre puede salir de Prestamista, pero el acta necesita además
    // nacionalidad, estado civil, ocupación, cédula y domicilio.
    public string RepresentanteNombre { get; set; } = string.Empty;
    public string RepresentanteCedula { get; set; } = string.Empty;
    public string RepresentanteEstadoCivil { get; set; } = string.Empty;
    public string RepresentanteOcupacion { get; set; } = string.Empty;
    public string RepresentanteDomicilio { get; set; } = string.Empty;
    public string RepresentanteNacionalidad { get; set; } = "dominicano";
    /// <summary>0 = no indicado. El acta declina en género todo lo que le sigue.</summary>
    public int RepresentanteSexo { get; set; }

    // --- Los dos testigos ---
    public string Testigo1Nombre { get; set; } = string.Empty;
    public string Testigo1Cedula { get; set; } = string.Empty;
    public string Testigo1EstadoCivil { get; set; } = string.Empty;
    public string Testigo1Ocupacion { get; set; } = string.Empty;
    public string Testigo1Domicilio { get; set; } = string.Empty;
    public int Testigo1Sexo { get; set; }

    public string Testigo2Nombre { get; set; } = string.Empty;
    public string Testigo2Cedula { get; set; } = string.Empty;
    public string Testigo2EstadoCivil { get; set; } = string.Empty;
    public string Testigo2Ocupacion { get; set; } = string.Empty;
    public string Testigo2Domicilio { get; set; } = string.Empty;
    public int Testigo2Sexo { get; set; }

    // --- Condiciones por defecto del acta ---
    // Son las de la plantilla del cliente. Cada préstamo puede pisarlas desde
    // Nuevo Préstamo; lo que se deje vacío ahí cae a estos valores.

    /// <summary>Cuotas en atraso que hacen exigible el total ("de dos (02) cuotas").</summary>
    public int CuotasParaExigibilidad { get; set; } = 2;
    /// <summary>Días de gracia antes de que corra la mora.</summary>
    public int DiasDeGracia { get; set; } = 5;
    /// <summary>Mora en % sobre el monto adeudado.</summary>
    public decimal MoraPorcentaje { get; set; } = 20m;
    /// <summary>Registro de Títulos que se autoriza a ejecutar el traspaso.</summary>
    public string RegistroTitulos { get; set; } = string.Empty;

    /// <summary>
    /// Qué contratos vienen marcados en Nuevo Préstamo (pedido 2026-09-03: los
    /// tildados se imprimen, los destildados no). Nombres de TipoContrato.
    ///
    /// Es preferencia POR PC y no del negocio a propósito: quién imprime qué
    /// depende de la impresora que tenga esa terminal al lado.
    /// </summary>
    public List<string> ContratosAImprimir { get; set; } = ["Pagare"];

    /// <summary>
    /// % de comisión del vendedor sobre el monto vendido (DealControl, 2026-07-25).
    /// Lo define el negocio; 0 = no se calculan comisiones en el reporte.
    /// </summary>
    public decimal PorcentajeComisionVendedor { get; set; }

    /// <summary>
    /// Porcentaje que el negocio RETIENE de lo ya cobrado cuando se cancela una
    /// venta y el cliente devuelve el vehículo (028).
    ///
    /// Lo digita el dueño en cada cancelación; esto es solo el valor que viene
    /// propuesto. El programa no lo calcula por su cuenta a propósito: cuánto se
    /// retiene por depreciación y uso lo fija el contrato de cada dealer, no el
    /// software (decisión de Yuber, 2026-07-31).
    /// </summary>
    public decimal RetencionCancelacionPorcentaje { get; set; } = 20m;

    /// <summary>True si ese porcentaje se propone siempre sin preguntar.</summary>
    public bool RetencionCancelacionFija { get; set; }

    // ---------- Punto de venta (POS-500, integrado 2026-07-30) ----------
    // Preferencias POR PC: la impresora y el aviso al iniciar dependen de la
    // terminal, no del negocio. Lo del negocio (ITBIS, moneda, numeración de
    // facturas) vive en la tabla configuracion_negocio de pos500_db.

    /// <summary>Avisar al entrar al POS sobre productos próximos a caducar.</summary>
    public bool AvisoCaducidadActivo { get; set; } = true;
    /// <summary>Cuántos días antes de la caducidad empieza el aviso.</summary>
    public int AvisoCaducidadDias { get; set; } = 30;
    /// <summary>Avisar al entrar al POS sobre productos con pocas existencias.</summary>
    public bool AvisoStockBajoActivo { get; set; } = true;
    /// <summary>Desde cuántas unidades para abajo se considera stock bajo.</summary>
    public int AvisoStockBajoUmbral { get; set; } = 10;
    /// <summary>Ids de productos silenciados con "no volver a avisarme por este".</summary>
    public List<long> AvisoProductosSilenciados { get; set; } = [];

    /// <summary>Impresora del ticket. Vacío = la predeterminada de Windows.</summary>
    public string? ImpresoraPredeterminada { get; set; }
    public int CopiasTicket { get; set; } = 1;
    /// <summary>
    /// Mostrar la vista previa antes de imprimir el ticket. Apagado por pedido
    /// de Yuber (2026-07-12): con un cliente esperando, el ticket sale directo.
    /// Al REIMPRIMIR desde Comprobantes siempre se muestra, sin importar esto.
    /// </summary>
    public bool MostrarVistaPreviaTicket { get; set; }
    public string? TicketEncabezado { get; set; }
    public string? TicketPie { get; set; } = "Gracias por su compra";

    /// <summary>
    /// Carpeta donde se guardan los archivos del expediente digital (018).
    /// Vacío = junto al ejecutable (&lt;app&gt;\expedientes). Se puede apuntar a
    /// otra unidad si el disco del sistema queda corto.
    /// </summary>
    public string CarpetaExpedientes { get; set; } = string.Empty;

    // ---------- Recordatorios por correo (Gmail) — cliente 2026-07-19 ----------
    public bool RecordatoriosActivos { get; set; }
    /// <summary>Cuenta Gmail que ENVÍA los recordatorios.</summary>
    public string GmailRemitente { get; set; } = string.Empty;
    /// <summary>
    /// Contraseña de APLICACIÓN de Gmail, cifrada con DPAPI (nunca texto plano).
    /// Se lee/escribe con GmailAppPassword; este campo es el blob persistido.
    /// </summary>
    public string GmailAppPasswordCifrada { get; set; } = string.Empty;
    /// <summary>Correo del dueño que recibe el resumen.</summary>
    public string CorreoDueno { get; set; } = string.Empty;
    /// <summary>Avisar cuando la cuota vence dentro de estos días.</summary>
    public int RecordatorioDiasAntes { get; set; } = 3;
    /// <summary>Enviar recordatorios automáticamente al abrir la aplicación.</summary>
    public bool RecordatoriosAutomaticos { get; set; }
    public DateTime? UltimoRecordatorioUtc { get; set; }

    /// <summary>Contraseña de app de Gmail en texto plano (cifra/descifra con DPAPI).</summary>
    [JsonIgnore]
    public string GmailAppPassword
    {
        get => Secreto.Revelar(GmailAppPasswordCifrada);
        set => GmailAppPasswordCifrada = Secreto.Proteger(value);
    }

    // ---------- "Aumentar inteligencia" (asistente con la API de Claude) ----------
    // Capa OPCIONAL y ONLINE. FAControl funciona igual sin esto: el asistente cae
    // al guión offline. La API key la coloca Yuber por AnyDesk (ver
    // docs/ASISTENTE-IA.md). Es por PC.

    /// <summary>
    /// API key de la consola de Anthropic, cifrada con DPAPI (nunca en claro).
    /// Blob persistido en el JSON; se lee/escribe con ApiKeyClaude.
    /// </summary>
    public string ApiKeyClaudeCifrada { get; set; } = string.Empty;

    /// <summary>True cuando la inteligencia quedó activada (hay key y Yuber la encendió).</summary>
    public bool InteligenciaActiva { get; set; }

    /// <summary>Id del modelo elegido en el selector. Vacío = el de por defecto (Sonnet 5.5).</summary>
    public string ModeloClaudeId { get; set; } = string.Empty;

    /// <summary>Tope de tokens por día (red de seguridad de costo). 0 = sin tope.</summary>
    public int TopeTokensDia { get; set; } = 200_000;

    /// <summary>Tokens consumidos en el día de negocio <see cref="FechaTokens"/>.</summary>
    public int TokensUsadosHoy { get; set; }
    public DateOnly? FechaTokens { get; set; }

    /// <summary>
    /// True si ya se avisó a Yuber (correo) de que este cliente quiere activar la
    /// inteligencia. Evita mandar el mismo correo cada vez que pulsan el botón.
    /// </summary>
    public bool SolicitudInteligenciaAvisada { get; set; }

    /// <summary>
    /// Correo del desarrollador (Yuber) para el aviso de "Aumentar inteligencia".
    /// NO se hardcodea en el código: lo coloca Yuber por AnyDesk. Vacío = no se
    /// manda correo (solo se muestra el mensaje de planes).
    /// </summary>
    public string CorreoDesarrollador { get; set; } = string.Empty;

    /// <summary>
    /// Correo del técnico al que van los reportes de bugs si no hay uno
    /// configurado en <see cref="CorreoDesarrollador"/>. Mismo valor que en POS-500.
    /// </summary>
    public const string CorreoTecnicoPorDefecto = "yubersantanalizardo@gmail.com";

    /// <summary>
    /// True una vez que se mostró la animación de "evolución" de Chispa (la 1ª vez
    /// que se abre con la inteligencia activa). Se reinicia al activar/desactivar
    /// la inteligencia para que vuelva a verse tras recolocar la key.
    /// </summary>
    public bool EvolucionInteligenciaMostrada { get; set; }

    /// <summary>API key de Claude en texto plano (cifra/descifra con DPAPI).</summary>
    [JsonIgnore]
    public string ApiKeyClaude
    {
        get => Secreto.Revelar(ApiKeyClaudeCifrada);
        set => ApiKeyClaudeCifrada = Secreto.Proteger(value);
    }

    /// <summary>True si hay una API key colocada (esté o no activada).</summary>
    [JsonIgnore]
    public bool HayApiKey => !string.IsNullOrWhiteSpace(ApiKeyClaudeCifrada);

    /// <summary>True si el asistente de Claude puede operar (key + activado).</summary>
    [JsonIgnore]
    public bool InteligenciaDisponible => InteligenciaActiva && HayApiKey;

    private static readonly string Ruta = Path.Combine(AppContext.BaseDirectory, "ajustes.json");
    private static readonly JsonSerializerOptions Opciones = new() { WriteIndented = true };

    /// <summary>Factor de escala de la UI según el tamaño elegido.</summary>
    public double FactorEscala => TamanoTexto switch
    {
        TamanoTexto.Mediano => 1.12,
        TamanoTexto.Grande => 1.25,
        _ => 1.0
    };

    public static AjustesLocales Cargar()
    {
        try
        {
            if (File.Exists(Ruta))
                return JsonSerializer.Deserialize<AjustesLocales>(File.ReadAllText(Ruta)) ?? new AjustesLocales();
        }
        catch (Exception)
        {
            // Archivo corrupto → se regenera con defaults (no es dato crítico)
        }
        return new AjustesLocales();
    }

    public void Guardar() => File.WriteAllText(Ruta, JsonSerializer.Serialize(this, Opciones));

    /// <summary>
    /// Borra el archivo de ajustes (código 7 — eliminar todo). Los valores en
    /// memoria no se tocan: la app se está por cerrar de todos modos.
    /// </summary>
    public static void Borrar()
    {
        if (File.Exists(Ruta))
            File.Delete(Ruta);
    }
}
