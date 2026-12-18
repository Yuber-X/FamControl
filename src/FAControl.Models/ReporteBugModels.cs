namespace FAControl.Models;

/// <summary>Quién originó el reporte: el cliente (desde Configuración) o el
/// programador (desde el apartado oculto).</summary>
public enum OrigenReporte
{
    Cliente,
    Programador
}

/// <summary>
/// Una fila del historial de reportes al técnico (tabla reporte_bug, 053).
/// Inmutable: una vez guardado, no se edita ni se borra.
/// </summary>
public sealed class ReporteBug
{
    public long Id { get; set; }
    public DateTime FechaUtc { get; set; }
    public long? UsuarioId { get; set; }
    public string? UsuarioNombre { get; set; }
    public string? Rol { get; set; }
    public OrigenReporte Origen { get; set; }
    public string? Pantalla { get; set; }
    public string? Seccion { get; set; }
    public string Descripcion { get; set; } = "";
    public string? AppVersion { get; set; }
    public string? Metadatos { get; set; }
    public bool Enviado { get; set; }
}
