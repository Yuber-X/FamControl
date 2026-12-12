using System.Reflection;
using System.Text.Json;
using FAControl.Common;
using Serilog;

namespace FAControl.Services.Asistente;

/// <summary>
/// El cerebro del asistente del cliente: carga el guión embebido y responde
/// consultas (preguntas frecuentes + guías de pasos). Sin IA, sin internet —
/// solo coincidencia por palabras clave sobre contenido pre-escrito.
///
/// El guión se carga una sola vez (perezoso) y se cachea: es contenido de
/// solo lectura, igual para toda la sesión.
/// </summary>
public sealed class AsistenteService
{
    // El JSON va embebido en el ensamblado (ver .csproj). Este es su nombre
    // lógico; si se renombra el archivo o la carpeta, actualizar aquí.
    private const string RecursoGuion = "FAControl.Services.Asistente.guion-es-do.json";

    private static readonly JsonSerializerOptions OpcionesJson = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private readonly Lazy<GuionAsistente> _guion;

    public AsistenteService()
    {
        _guion = new Lazy<GuionAsistente>(CargarGuion);
    }

    /// <summary>Permite inyectar un guión en pruebas, sin tocar el recurso embebido.</summary>
    public AsistenteService(GuionAsistente guion)
    {
        _guion = new Lazy<GuionAsistente>(() => guion);
    }

    /// <summary>Todos los temas del guión (para pruebas y para Historial/soporte).</summary>
    public IReadOnlyList<TemaAsistente> Temas => _guion.Value.Temas;

    /// <summary>
    /// Busca los temas que mejor responden a lo que escribió la persona,
    /// filtrados por el modo activo. Vacío = no se encontró nada.
    /// </summary>
    public IReadOnlyList<TemaAsistente> Buscar(string? consulta, ModoApp modo, int max = 5) =>
        CoincididorTemas.Buscar(_guion.Value.Temas, consulta, modo.ToString(), max);

    /// <summary>
    /// Temas sugeridos al abrir el panel: los marcados como destacados que
    /// aplican al modo actual. Si no hay destacados, los primeros aplicables.
    /// </summary>
    public IReadOnlyList<TemaAsistente> Sugerencias(ModoApp modo, int max = 6)
    {
        var aplicables = _guion.Value.Temas
            .Where(t => CoincididorTemas.AplicaAlModo(t, modo.ToString()))
            .ToList();

        var destacados = aplicables.Where(t => t.Destacado).Take(max).ToList();
        return destacados.Count > 0 ? destacados : aplicables.Take(max).ToList();
    }

    /// <summary>Un tema por su id (para la navegación interna del chat). Null si no existe.</summary>
    public TemaAsistente? ObtenerTema(string id) =>
        _guion.Value.Temas.FirstOrDefault(t => string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase));

    // ------------------------------------------------------------------

    private static GuionAsistente CargarGuion()
    {
        try
        {
            using var flujo = Assembly.GetExecutingAssembly().GetManifestResourceStream(RecursoGuion);
            if (flujo is null)
            {
                Log.Error("Asistente: no se encontró el recurso embebido {Recurso}. " +
                          "El panel abrirá vacío.", RecursoGuion);
                return new GuionAsistente();
            }

            var guion = JsonSerializer.Deserialize<GuionAsistente>(flujo, OpcionesJson);
            if (guion is null || guion.Temas.Count == 0)
            {
                Log.Warning("Asistente: el guión se cargó pero no trae temas.");
                return guion ?? new GuionAsistente();
            }

            Log.Information("Asistente: guión cargado con {Cantidad} temas.", guion.Temas.Count);
            return guion;
        }
        catch (Exception ex)
        {
            // Nunca tumbar la app por el bot: si el guión está roto, el panel
            // queda vacío y todo lo demás sigue funcionando.
            Log.Error(ex, "Asistente: falló la carga del guión. El panel abrirá vacío.");
            return new GuionAsistente();
        }
    }
}
