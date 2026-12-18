namespace FAControl.Models;

/// <summary>
/// Un cobro (052): agrupa los <see cref="Pago"/> de una misma operación y guarda
/// un SNAPSHOT del estado previo de las cuotas y del préstamo. Al anular, ese
/// snapshot se restaura tal cual — por eso un cobro se puede deshacer de forma
/// exacta aunque haya reprogramado cuotas o recalculado interés.
/// </summary>
public class Cobro
{
    public long Id { get; set; }
    public long PrestamoId { get; set; }
    public DateTime FechaPagoUtc { get; set; }
    public MetodoPago MetodoPago { get; set; } = MetodoPago.Efectivo;
    public decimal MontoTotal { get; set; }
    /// <summary>Comprobante fiscal del cobro, si lo llevó. Se conserva como constancia aunque se anule.</summary>
    public string? Ncf { get; set; }
    public EstadoCobro Estado { get; set; } = EstadoCobro.Activo;
    /// <summary>Estado previo serializado (JSON) de cuotas + préstamo. Lo escribe/lee PagoService.</summary>
    public string SnapshotJson { get; set; } = string.Empty;
    public string? Notas { get; set; }
    public long? CreatedBy { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? AnuladoAtUtc { get; set; }
    public long? AnuladoPor { get; set; }
    public string? AnuladoMotivo { get; set; }
}

/// <summary>
/// Foto del estado previo a aplicar el cobro. Al anular, se restaura íntegra.
/// </summary>
public record CobroSnapshot(
    EstadoPrestamo PrestamoEstado,
    IReadOnlyList<CuotaSnapshot> Cuotas);

/// <summary>Resultado de anular un cobro (052): para el mensaje de confirmación.</summary>
public record ResultadoAnulacion(
    long PrestamoId,
    string PrestamoCodigo,
    decimal MontoAnulado,
    IReadOnlyList<string> NcfLiberados);

/// <summary>Estado completo de una cuota antes del cobro (para restaurarla al anular).</summary>
public record CuotaSnapshot(
    long Id,
    decimal Capital,
    decimal Interes,
    decimal MontoTotal,
    decimal SaldoDespues,
    decimal MontoPagado,
    decimal CapitalPagado,
    EstadoCuota Estado,
    DateOnly FechaVencimiento);
