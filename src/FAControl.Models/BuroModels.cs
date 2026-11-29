namespace FAControl.Models;

// =============================================================
// Reporte al buró de crédito (Equifax) — pedido del 2026-10-23
//
// La financiera está obligada a reportar su cartera al buró. Equifax le dio
// dos documentos: la plantilla Excel de 50 columnas y un instructivo de 12
// páginas con los códigos exactos. Los tipos de acá son ESE instructivo
// puesto en C#: cada enum existe porque el buró acepta esas letras y no otras.
//
// Regla general: FAControl no inventa datos. Lo que no está cargado sale
// vacío y el generador lo informa ANTES de exportar, para que una persona lo
// complete. Un reporte al buró con datos adivinados le arruina el historial
// crediticio a alguien.
// =============================================================

/// <summary>
/// Columna TIPO DE ENTIDAD. Quién es el titular del crédito: una persona
/// física (se reporta con cédula) o una empresa (se reporta con RNC).
/// </summary>
public enum TipoEntidadBuro
{
    /// <summary>P — persona física.</summary>
    Persona,
    /// <summary>E — empresa / persona jurídica.</summary>
    Empresa
}

/// <summary>
/// Columna ESTADO CIVIL. El instructivo solo admite estas cuatro iniciales;
/// "viudo" no está contemplado y queda sin reportar.
/// </summary>
public enum EstadoCivilBuro
{
    /// <summary>S</summary>
    Soltero,
    /// <summary>C</summary>
    Casado,
    /// <summary>U — unión libre.</summary>
    UnionLibre,
    /// <summary>D</summary>
    Divorciado
}

/// <summary>
/// Columna TIPO DE PRESTAMO: la finalidad del crédito, según el instructivo.
/// </summary>
public enum TipoPrestamoBuro
{
    /// <summary>CON</summary>
    Consumo,
    /// <summary>VIV — hipotecario.</summary>
    Vivienda,
    /// <summary>COM</summary>
    Comercial,
    /// <summary>MIC — microcrédito (PYME).</summary>
    Microcredito,
    /// <summary>FIV — financiamiento de vehículos.</summary>
    FinanciamientoVehiculo
}

/// <summary>
/// Columna ESTATUS: la condición de la cuenta hoy. Los cortes en días los
/// fija el instructivo (págs. 5 y 6) y no son negociables: el buró clasifica
/// el riesgo con ellos.
/// </summary>
public enum EstatusCuentaBuro
{
    /// <summary>N — al día. No puede llevar monto en TOTAL DE ATRASO.</summary>
    Normal,
    /// <summary>S — saldado. Se vacían MONTO ADEUDADO y los atrasos.</summary>
    Saldado,
    /// <summary>A — atraso de 1 a 90 días.</summary>
    Atraso,
    /// <summary>L — legal, atraso de 91 a 120 días.</summary>
    Legal,
    /// <summary>C — castigado, atraso de 121 días en adelante.</summary>
    Castigado
}

/// <summary>
/// Los campos que el buró pide del cliente y que FAControl no guardaba antes
/// de la migración 051. Todos opcionales (decisión Yuber 2026-11-29): la
/// cartera ya existe y exigirlos trabaría el alta de préstamos.
/// </summary>
public record DatosBuroCliente(
    TipoEntidadBuro TipoEntidad = TipoEntidadBuro.Persona,
    SexoPersona Sexo = SexoPersona.NoIndicado,
    EstadoCivilBuro? EstadoCivil = null,
    string? Ocupacion = null,
    DateOnly? FechaNacimiento = null,
    string? Nacionalidad = null,
    string? Sector = null,
    string? CalleNumero = null,
    string? Municipio = null,
    string? Ciudad = null,
    string? Provincia = null,
    string? Pais = null,
    string? Telefono2 = null,
    string? EmpresaTrabajo = null,
    /// <summary>ISO 4217 (DOP/USD). Se traduce a "RD$"/"US$" al exportar.</summary>
    string? MonedaSalario = null,
    decimal? SalarioMensual = null);

/// <summary>
/// Una fila del archivo de Equifax: un préstamo con los datos de su cliente.
/// Un cliente con tres préstamos ocupa tres filas.
///
/// Los montos van en <c>decimal</c> y las fechas como <see cref="DateOnly"/>:
/// el formato YYYYMMDD que pide el buró se aplica recién al escribir el Excel,
/// no acá. Así la lógica se puede probar sin mirar celdas.
/// </summary>
public record FilaReporteBuro
{
    /// <summary>
    /// Id interno del préstamo. NO va al archivo: existe para que la pantalla
    /// pueda volver del renglón al préstamo y clasificarlo.
    /// </summary>
    public long PrestamoId { get; init; }

    /// <summary>Id interno del cliente, por el mismo motivo.</summary>
    public long IdCliente { get; init; }

    // ---- Datos personales ----
    public required TipoEntidadBuro TipoEntidad { get; init; }
    public required string Nombres { get; init; }
    /// <summary>Vacío cuando el titular es una empresa (lo pide el instructivo).</summary>
    public required string Apellidos { get; init; }
    public required string CedulaORnc { get; init; }
    public SexoPersona Sexo { get; init; } = SexoPersona.NoIndicado;
    public EstadoCivilBuro? EstadoCivil { get; init; }
    public string? Ocupacion { get; init; }
    /// <summary>Identificador interno del cliente. El instructivo prohíbe usar acá el número de préstamo.</summary>
    public required string CodigoCliente { get; init; }
    public DateOnly? FechaNacimiento { get; init; }
    public string? Nacionalidad { get; init; }

    // ---- Información demográfica ----
    public string? Direccion { get; init; }
    public string? Sector { get; init; }
    public string? CalleNumero { get; init; }
    public string? Municipio { get; init; }
    public string? Ciudad { get; init; }
    public string? Provincia { get; init; }
    public string? Pais { get; init; }
    public string? Telefono1 { get; init; }
    public string? Telefono2 { get; init; }

    // ---- Datos laborales ----
    public string? EmpresaTrabajo { get; init; }
    /// <summary>ISO 4217; se traduce a "RD$"/"US$" al escribir el Excel.</summary>
    public string? MonedaSalario { get; init; }
    public decimal? SalarioMensual { get; init; }

    // ---- Datos de la cuenta ----
    /// <summary>1 = deudor, 2 = codeudor. FAControl no modela codeudores todavía: siempre 1.</summary>
    public int RelacionTipo { get; init; } = 1;
    public DateOnly? FechaApertura { get; init; }
    public DateOnly? FechaVencimiento { get; init; }
    public DateOnly? FechaUltimoPago { get; init; }
    /// <summary>Código visible del préstamo (P-0001). Único y nunca reutilizado.</summary>
    public required string NumeroCuenta { get; init; }
    public required EstatusCuentaBuro Estatus { get; init; }
    public TipoPrestamoBuro? TipoPrestamo { get; init; }
    /// <summary>Se reporta como "REESTRUCTURADO &lt;TIPO&gt;" (instructivo pág. 7).</summary>
    public bool Reestructurado { get; init; }
    /// <summary>ISO 4217 del crédito.</summary>
    public required string Moneda { get; init; }
    public decimal CreditoAprobado { get; init; }
    /// <summary>Lo que falta para saldar. Va en 0 cuando el estatus es Saldado.</summary>
    public decimal MontoAdeudado { get; init; }
    public decimal PagoMandatorio { get; init; }
    public decimal MontoUltimoPago { get; init; }
    /// <summary>Solo con estatus A, L o C. En 0 con N o S, como exige el instructivo.</summary>
    public decimal TotalAtraso { get; init; }
    /// <summary>Tasa MENSUAL en porcentaje, como la maneja FAControl.</summary>
    public decimal TasaInteres { get; init; }
    public required string FormaPago { get; init; }
    public int CantidadCuotas { get; init; }

    // ---- Períodos de vencimiento ----
    /// <summary>
    /// Cuál de las diez columnas PERIODO DE ATRASO lleva monto (1..10), o null
    /// si la cuenta no está en atraso. El instructivo es tajante: solo UNA
    /// puede venir llena por registro, y su monto es el de TOTAL DE ATRASO.
    /// </summary>
    public int? PeriodoAtraso { get; init; }
    /// <summary>Vacío: se usa para enlazar un reestructurado con su crédito original.</summary>
    public string? CuentaReferencia { get; init; }
    public int DiasEnAtraso { get; init; }
}

/// <summary>
/// Lo mínimo de una cuota que necesita el cálculo del atraso. Es un recorte
/// de <see cref="Cuota"/> a propósito: así el calculador se prueba armando
/// cuotas a mano, sin base de datos de por medio.
/// </summary>
public record CuotaParaBuro(
    DateOnly FechaVencimiento,
    decimal MontoTotal,
    decimal MontoPagado,
    decimal Capital,
    decimal CapitalPagado,
    EstadoCuota Estado)
{
    /// <summary>Una cuota cancelada o pagada no debe nada, aunque se haya cobrado menos que su total.</summary>
    public bool SigueViva => Estado is EstadoCuota.Pendiente or EstadoCuota.Vencida or EstadoCuota.EnMora;

    public decimal SaldoPorCobrar => SigueViva ? Math.Max(0m, MontoTotal - MontoPagado) : 0m;

    /// <summary>Capital que todavía no entró. Es lo que el buró llama MONTO ADEUDADO.</summary>
    public decimal CapitalPendiente => SigueViva ? Math.Max(0m, Capital - CapitalPagado) : 0m;
}

/// <summary>
/// Un préstamo con su cliente y sus cuotas, tal como sale de la base, antes
/// de traducirse a las 50 columnas del buró.
/// </summary>
public record PrestamoParaBuro(
    /// <summary>Id interno. No se reporta: sirve para poder clasificar el préstamo desde la pantalla.</summary>
    long PrestamoId,
    // ---- Cliente ----
    long ClienteId,
    string Cedula,
    string Nombre,
    string Apellido,
    string? Telefono,
    string? Direccion,
    DatosBuroCliente Buro,
    // ---- Préstamo ----
    string Codigo,
    decimal MontoCapital,
    string Moneda,
    decimal TasaInteres,
    int PlazoCuotas,
    Modalidad Modalidad,
    DateOnly FechaInicio,
    DateOnly? FechaPrestamo,
    EstadoPrestamo Estado,
    TipoPrestamoBuro? TipoBuro,
    bool Reestructurado,
    // ---- Último pago recibido ----
    DateOnly? FechaUltimoPago,
    decimal MontoUltimoPago,
    IReadOnlyList<CuotaParaBuro> Cuotas);

/// <summary>
/// Un dato que al buró le falta para una fila. Se junta y se muestra ANTES de
/// exportar: es preferible que una persona complete diez fichas a mandarle al
/// buró un archivo con huecos.
/// </summary>
public record FaltanteBuro(
    long ClienteId,
    string NombreCliente,
    string? CodigoPrestamo,
    string Campo,
    /// <summary>
    /// true cuando el buró rechaza el archivo sin ese dato; false cuando solo
    /// lo deja incompleto.
    /// </summary>
    bool Bloqueante);

/// <summary>Resultado de armar el reporte, antes de escribirlo a disco.</summary>
public record ReporteBuro(
    IReadOnlyList<FilaReporteBuro> Filas,
    IReadOnlyList<FaltanteBuro> Faltantes,
    DateOnly FechaCorte)
{
    public int TotalFilas => Filas.Count;
    public bool HayBloqueantes => Faltantes.Any(f => f.Bloqueante);
    public int ClientesConFaltantes => Faltantes.Select(f => f.ClienteId).Distinct().Count();
}
