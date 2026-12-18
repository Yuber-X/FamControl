using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using FAControl.Common;

namespace FAControl.Services;

/// <summary>
/// Arma los metadatos del software para adjuntarlos al reporte al técnico:
/// versión, sistema, equipo, estado de la inteligencia y el mapa de pantallas.
/// Nada sensible (ni claves ni datos de clientes).
/// </summary>
public class MetadatosSoftwareService
{
    private readonly AjustesLocales _ajustes;

    public MetadatosSoftwareService(AjustesLocales ajustes) => _ajustes = ajustes;

    /// <summary>Un bloque Markdown con los metadatos, para incrustar en el .md del historial.</summary>
    public string ConstruirMarkdown()
    {
        var sb = new StringBuilder();
        sb.AppendLine("## Metadatos del software");
        sb.AppendLine();
        sb.AppendLine($"- **Producto:** FAControl");
        sb.AppendLine($"- **Versión:** {IncidenteService.VersionApp()}");
        sb.AppendLine($"- **Negocio:** {_ajustes.NombreNegocio}");
        sb.AppendLine($"- **Sistema operativo:** {RuntimeInformation.OSDescription}");
        sb.AppendLine($"- **Arquitectura:** {RuntimeInformation.OSArchitecture}");
        sb.AppendLine($"- **Equipo:** {Environment.MachineName}");
        sb.AppendLine($"- **Cultura:** {CultureInfo.CurrentCulture.Name}");
        sb.AppendLine($"- **Fecha/hora local:** {FechaNegocio.AhoraLocal():yyyy-MM-dd HH:mm}");
        sb.AppendLine($"- **Inteligencia (Chispa):** {(_ajustes.InteligenciaDisponible ? "activa" : "no activa")}" +
                      $"{(_ajustes.HayApiKey ? " (hay API key)" : " (sin API key)")}");
        sb.AppendLine($"- **Modelo:** {(string.IsNullOrWhiteSpace(_ajustes.ModeloClaudeId) ? "por defecto" : _ajustes.ModeloClaudeId)}");
        sb.AppendLine($"- **Tope de tokens/día:** {_ajustes.TopeTokensDia}");
        sb.AppendLine();
        sb.AppendLine("### Mapa de pantallas y secciones");
        foreach (var p in CatalogoPantallas.Pantallas)
            sb.AppendLine($"- **{p.Nombre}:** {string.Join(", ", p.Secciones)}");
        return sb.ToString();
    }
}
