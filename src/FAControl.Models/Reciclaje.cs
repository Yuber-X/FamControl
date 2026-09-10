namespace FAControl.Models;

/// <summary>Las tres gavetas de la papelera (046).</summary>
public enum TipoReciclaje
{
    Prestamo,
    Cliente,
    Contrato
}

/// <summary>
/// Una fila de la papelera. Los tres tipos comparten forma a propósito: la
/// pantalla muestra una sola rejilla y cambia la fuente, en vez de tener tres
/// rejillas distintas que se comportan distinto.
///
/// <see cref="Monto"/> va aparte del texto porque la columna de dinero se
/// alinea a la derecha mientras el resto va centrado (pedido del cliente:
/// "los títulos centrados excepto los que tienen dígitos").
/// </summary>
public record ItemReciclaje(
    TipoReciclaje Tipo,
    long Id,
    string Codigo,
    string Descripcion,
    decimal? Monto,
    string? Motivo,
    string? EliminadoPor,
    DateTime EliminadoAtUtc)
{
    /// <summary>
    /// Días que le quedan antes del borrado permanente. Se calcula con la
    /// fecha, no se guarda: un contador guardado se desactualiza en cuanto la
    /// aplicación pasa un día cerrada.
    /// </summary>
    public int DiasRestantes(int diasEnPapelera, DateTime ahoraUtc)
    {
        var vencimiento = EliminadoAtUtc.AddDays(diasEnPapelera);
        var restantes = (int)Math.Ceiling((vencimiento - ahoraUtc).TotalDays);
        return restantes < 0 ? 0 : restantes;
    }
}
