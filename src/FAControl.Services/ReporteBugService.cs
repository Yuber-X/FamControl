using System.Text;
using FAControl.Common;
using FAControl.Data;
using FAControl.Models;
using Serilog;

namespace FAControl.Services;

/// <summary>Resultado de un reporte: si se envió por correo o quedó para WhatsApp.</summary>
public sealed record ResultadoReporte(
    bool Enviado, string MensajeUsuario, string CarpetaArchivos, string? UrlWhatsApp);

/// <summary>
/// Motor del "Reportar al Técnico" (y del "Enviar Historial de Bugs" del
/// apartado del programador). Guarda el reporte en el historial, genera dos .md
/// (el reporte del cliente resaltado + el historial completo con metadatos) y
/// los envía por correo al técnico. Si no hay correo configurado, deja los .md
/// guardados y devuelve la URL de WhatsApp para enviárselos a mano.
/// </summary>
public class ReporteBugService
{
    private readonly ReporteBugRepository _repo;
    private readonly EmailService _email;
    private readonly MetadatosSoftwareService _metadatos;
    private readonly AjustesLocales _ajustes;

    public ReporteBugService(ReporteBugRepository repo, EmailService email,
        MetadatosSoftwareService metadatos, AjustesLocales ajustes)
    {
        _repo = repo;
        _email = email;
        _metadatos = metadatos;
        _ajustes = ajustes;
    }

    /// <summary>Carpeta donde se acumulan los .md generados.</summary>
    public static string CarpetaReportes =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "FAControl", "reportes");

    private string CorreoDestino =>
        string.IsNullOrWhiteSpace(_ajustes.CorreoDesarrollador)
            ? AjustesLocales.CorreoTecnicoPorDefecto
            : _ajustes.CorreoDesarrollador;

    public async Task<ResultadoReporte> ReportarAsync(OrigenReporte origen, string? pantalla,
        string? seccion, string descripcion, CancellationToken ct = default)
    {
        var reporte = new ReporteBug
        {
            FechaUtc = DateTime.UtcNow,
            UsuarioId = SesionActual.HaySesionActiva ? SesionActual.Id : null,
            UsuarioNombre = SesionActual.HaySesionActiva
                ? (string.IsNullOrWhiteSpace(SesionActual.Nombre) ? SesionActual.Username : SesionActual.Nombre)
                : null,
            Rol = SesionActual.HaySesionActiva ? SesionActual.Rol : null,
            Origen = origen,
            Pantalla = pantalla,
            Seccion = seccion,
            Descripcion = descripcion.Trim(),
            AppVersion = IncidenteService.VersionApp(),
            Metadatos = _metadatos.ConstruirMarkdown(),
            Enviado = false
        };

        reporte.Id = await _repo.InsertarAsync(reporte, ct);

        Directory.CreateDirectory(CarpetaReportes);
        var sello = FechaNegocio.AhoraLocal().ToString("yyyyMMdd-HHmmss");
        var rutaActual = Path.Combine(CarpetaReportes, $"reporte-actual_{sello}.md");
        var rutaHistorial = Path.Combine(CarpetaReportes, $"historial-completo_{sello}.md");

        await File.WriteAllTextAsync(rutaActual, ConstruirMdReporteActual(reporte), ct);
        await File.WriteAllTextAsync(rutaHistorial, await ConstruirMdHistorialAsync(reporte, ct), ct);

        var adjuntos = new[] { rutaActual, rutaHistorial };
        var asunto = $"[FAControl] Reporte {(origen == OrigenReporte.Programador ? "del programador" : "del cliente")} — {_ajustes.NombreNegocio}";

        if (_email.EstaConfigurado)
        {
            try
            {
                await _email.EnviarAsync(CorreoDestino, asunto, ConstruirCuerpoCorreo(reporte), adjuntos, ct);
                await _repo.MarcarEnviadoAsync(reporte.Id, ct);
                return new ResultadoReporte(true,
                    $"¡Listo! Tu reporte se envió al técnico ({CorreoDestino}). Gracias por avisar.",
                    CarpetaReportes, null);
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "No se pudo enviar el reporte por correo; se deja para WhatsApp");
            }
        }

        var url = $"{Soporte.UrlWhatsApp}?text={Uri.EscapeDataString(ResumenWhatsApp(reporte))}";
        return new ResultadoReporte(false,
            "Guardé tu reporte. El correo no está configurado, así que te abro WhatsApp " +
            "para enviárselo al técnico. Los archivos quedaron guardados en tu equipo.",
            CarpetaReportes, url);
    }

    private static string ConstruirMdReporteActual(ReporteBug r)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# 🔴 REPORTE DEL CLIENTE — LO PRINCIPAL PARA LEER");
        sb.AppendLine();
        sb.AppendLine($"> **Pantalla:** {r.Pantalla ?? "—"}  ");
        sb.AppendLine($"> **Sección:** {r.Seccion ?? "—"}  ");
        sb.AppendLine($"> **Reportado por:** {r.UsuarioNombre ?? "—"} ({r.Rol ?? "—"})  ");
        sb.AppendLine($"> **Fecha:** {FechaNegocio.AUtcLocal(r.FechaUtc):yyyy-MM-dd HH:mm}  ");
        sb.AppendLine($"> **Versión:** {r.AppVersion}  ");
        sb.AppendLine($"> **Origen:** {(r.Origen == OrigenReporte.Programador ? "programador" : "cliente")}");
        sb.AppendLine();
        sb.AppendLine("## Lo que escribió");
        sb.AppendLine();
        sb.AppendLine(r.Descripcion);
        return sb.ToString();
    }

    private async Task<string> ConstruirMdHistorialAsync(ReporteBug actual, CancellationToken ct)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# Historial completo de reportes — FAControl");
        sb.AppendLine();
        sb.AppendLine($"_Generado: {FechaNegocio.AhoraLocal():yyyy-MM-dd HH:mm} · Negocio: {_ajustes.NombreNegocio}_");
        sb.AppendLine();
        sb.AppendLine(actual.Metadatos ?? "");
        sb.AppendLine();
        sb.AppendLine("---");
        sb.AppendLine();
        sb.AppendLine("## Historial de reportes (lo más reciente primero)");
        sb.AppendLine();

        var todos = await _repo.ObtenerTodosAsync(500, ct);
        foreach (var r in todos)
        {
            sb.AppendLine($"### #{r.Id} · {FechaNegocio.AUtcLocal(r.FechaUtc):yyyy-MM-dd HH:mm} · {(r.Origen == OrigenReporte.Programador ? "programador" : "cliente")}");
            sb.AppendLine($"- Pantalla: {r.Pantalla ?? "—"} / {r.Seccion ?? "—"}");
            sb.AppendLine($"- Usuario: {r.UsuarioNombre ?? "—"} ({r.Rol ?? "—"}) · Versión: {r.AppVersion ?? "—"} · Enviado: {(r.Enviado ? "sí" : "no")}");
            sb.AppendLine();
            sb.AppendLine(r.Descripcion);
            sb.AppendLine();
        }
        return sb.ToString();
    }

    private string ConstruirCuerpoCorreo(ReporteBug r) =>
        $"""
        Reporte {(r.Origen == OrigenReporte.Programador ? "del programador" : "del cliente")} desde FAControl.

        Negocio: {_ajustes.NombreNegocio}
        Pantalla: {r.Pantalla ?? "—"} / {r.Seccion ?? "—"}
        Reportado por: {r.UsuarioNombre ?? "—"} ({r.Rol ?? "—"})
        Versión: {r.AppVersion}

        LO PRINCIPAL (lo que escribió el cliente) está en el adjunto
        'reporte-actual_*.md'. El historial completo con los metadatos del
        software está en 'historial-completo_*.md'.

        --- Descripción ---
        {r.Descripcion}
        """;

    private string ResumenWhatsApp(ReporteBug r) =>
        $"*Reporte FAControl* ({_ajustes.NombreNegocio})\n" +
        $"Pantalla: {r.Pantalla ?? "—"} / {r.Seccion ?? "—"}\n" +
        $"Versión: {r.AppVersion}\n\n{r.Descripcion}";
}
