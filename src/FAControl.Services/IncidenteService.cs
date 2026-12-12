using System.Reflection;
using System.Text;
using System.Text.Json;
using FAControl.Common;
using Serilog;

namespace FAControl.Services;

/// <summary>
/// Un problema registrado por el asistente: qué pasó, en qué pantalla y, si lo
/// hubo, el detalle técnico del error. Es lo que la clienta "le cuenta al bot"
/// o lo que la red de seguridad atrapa sola.
/// </summary>
public sealed record Incidente(
    DateTime CuandoUtc,
    string Version,
    string Modo,
    string Pantalla,
    string Usuario,
    string Nota,
    string? DetalleTecnico);

/// <summary>
/// Guarda los problemas que reporta el asistente (o que atrapa la red de
/// seguridad) en un archivo local, para que el cliente pueda enviárselos al
/// desarrollador. 100% local, sin internet: un JSONL junto a los logs.
///
/// Expone métodos ESTÁTICOS además de los de instancia porque la red de
/// seguridad global (App.xaml.cs) corre antes de que exista el contenedor DI.
/// </summary>
public sealed class IncidenteService
{
    private static readonly JsonSerializerOptions OpcionesJson = new()
    {
        WriteIndented = false
    };

    /// <summary>Carpeta y archivo donde se acumulan los incidentes (junto a los logs).</summary>
    public static string RutaArchivo() =>
        Path.Combine(AppContext.BaseDirectory, "logs", "incidentes.jsonl");

    /// <summary>Versión de la aplicación, para saber con qué build pasó.</summary>
    public static string VersionApp() =>
        Assembly.GetEntryAssembly()?.GetName().Version?.ToString() ?? "desconocida";

    /// <summary>Registra un incidente (lo llama el bot con lo que contó la persona).</summary>
    public void Registrar(Incidente incidente) => Capturar(incidente);

    /// <summary>Versión estática: agrega una línea al archivo. Nunca lanza.</summary>
    public static void Capturar(Incidente incidente)
    {
        try
        {
            var ruta = RutaArchivo();
            Directory.CreateDirectory(Path.GetDirectoryName(ruta)!);
            var linea = JsonSerializer.Serialize(incidente, OpcionesJson);
            File.AppendAllText(ruta, linea + Environment.NewLine, Encoding.UTF8);
            Log.Information("Incidente registrado: {Pantalla} — {Nota}", incidente.Pantalla, incidente.Nota);
        }
        catch (Exception ex)
        {
            // Registrar un problema no puede, a su vez, tumbar la app.
            Log.Error(ex, "No se pudo guardar el incidente en {Ruta}", RutaArchivo());
        }
    }

    /// <summary>Atrapa una excepción no controlada como incidente (red de seguridad).</summary>
    public static void CapturarExcepcion(string pantalla, string nota, Exception ex)
    {
        Capturar(new Incidente(
            DateTime.UtcNow, VersionApp(), SesionActual.Modo.ToString(),
            pantalla, SesionActual.Username ?? "—", nota,
            $"{ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}"));
    }

    /// <summary>Un resumen corto y legible del incidente, listo para WhatsApp.</summary>
    public static string ResumenParaEnvio(Incidente i)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"*Reporte de FAControl* (v{i.Version})");
        sb.AppendLine($"Pantalla: {i.Pantalla}");
        sb.AppendLine($"Usuario: {i.Usuario}");
        sb.AppendLine($"Qué pasó: {i.Nota}");
        if (!string.IsNullOrWhiteSpace(i.DetalleTecnico))
        {
            // Solo la primera línea del detalle: el stack completo queda en el archivo.
            var primera = i.DetalleTecnico.Split('\n')[0].Trim();
            sb.AppendLine($"Detalle: {primera}");
        }
        return sb.ToString().TrimEnd();
    }
}
