namespace FAControl.Models;

/// <summary>Una fila de la tabla de cuotas del pagaré.</summary>
public record PagareCuota(int Numero, string FechaTexto, decimal Cuota);

/// <summary>
/// Pagaré / contrato a firmar (cliente 2026-07-17: "imprimir un contrato a
/// firmar para el cliente"). Estructura tomada del PDF real del cliente:
/// encabezado del negocio, deuda, tabla de cuotas, cláusula de incumplimiento,
/// consentimiento a Púrpura Datos y dos firmas.
///
/// Es un DTO plano: la capa Printing no conoce ViewModels ni entidades de BD.
/// </summary>
public record PagareImpreso(
    // Encabezado del negocio (acreedor)
    string NombreNegocio,
    string Prestamista,
    string Ciudad,
    string Telefono,
    string Email,
    string Rnc,
    // Deudor
    string DeudorNombre,
    string DeudorCedula,
    // Deuda
    string CodigoPrestamo,
    decimal MontoPrestado,
    /// <summary>Tasa ya formateada para el texto, ej. "10% mensual" (pedido 2026-07-25).</summary>
    string TasaTexto,
    decimal TotalAPagar,
    IReadOnlyList<PagareCuota> Cuotas,
    /// <summary>
    /// Cuándo se entregó el dinero (049). NULL = no se cargó; el pagaré cae a
    /// la fecha del primer pago.
    /// </summary>
    DateOnly? FechaPrestamo = null,
    /// <summary>
    /// El préstamo NO tiene cuadro de cuotas (pedido de Verónica, 2026-09-17):
    /// el método abierto deja que el cliente abone cuando quiera, así que el
    /// pagaré muestra el total a pagar y la fecha del préstamo, sin la tabla.
    /// </summary>
    bool SinPlanDeCuotas = false,
    /// <summary>
    /// Fecha en que vence el préstamo abierto, si se pactó una (050). NULL = no
    /// hay fecha límite: el papel no la menciona.
    /// </summary>
    DateOnly? FechaLimite = null)
{
    /// <summary>
    /// La tasa guardada es mensual para todas las modalidades, EXCEPTO pago
    /// único donde se aplica una sola vez (no por período).
    /// </summary>
    /// <summary>
    /// La fecha del préstamo para el papel. Si no se cargó (préstamos viejos,
    /// 049) cae a la del primer pago, que es lo más cercano que hay.
    /// </summary>
    public string FechaPrestamoTexto =>
        (FechaPrestamo ?? PrimerVencimiento)?.ToString("dd/MM/yyyy",
            System.Globalization.CultureInfo.GetCultureInfo("es-DO")) ?? "—";

    /// <summary>La fecha límite para el papel, o vacío si no se pactó ninguna.</summary>
    public string FechaLimiteTexto =>
        FechaLimite?.ToString("dd/MM/yyyy",
            System.Globalization.CultureInfo.GetCultureInfo("es-DO")) ?? string.Empty;

    /// <summary>La fecha de la primera cuota, si el préstamo tiene cuadro.</summary>
    private DateOnly? PrimerVencimiento =>
        Cuotas.Count > 0 && DateOnly.TryParseExact(Cuotas[0].FechaTexto, "dd/MM/yyyy",
            System.Globalization.CultureInfo.GetCultureInfo("es-DO"),
            System.Globalization.DateTimeStyles.None, out var f)
            ? f
            : null;

    public static string FormatearTasa(decimal tasaMensual, Modalidad modalidad) =>
        modalidad == Modalidad.PagoUnico
            ? $"{tasaMensual:0.##}% (pago único)"
            : $"{tasaMensual:0.##}% mensual";
}
