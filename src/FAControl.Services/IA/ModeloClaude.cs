namespace FAControl.Services.IA;

/// <summary>
/// Un modelo de Claude ofrecido en el selector de "Aumentar inteligencia".
/// </summary>
/// <param name="Id">Identificador de la API (el que viaja en la petición).</param>
/// <param name="Nombre">Nombre visible para el usuario.</param>
/// <param name="Descripcion">Mini-nota (letra pequeña pero legible) de para qué sirve.</param>
public record ModeloClaude(string Id, string Nombre, string Descripcion);

/// <summary>
/// Catálogo de modelos disponibles para el asistente. El selector solo se
/// habilita cuando hay una API key colocada y activada (lo coloca Yuber por
/// AnyDesk/AnyDesk; ver docs/ASISTENTE-IA.md).
///
/// Los Id son los de la familia Claude 5; si la API pidiera un id con fecha,
/// se ajusta aquí en un solo lugar sin tocar el resto del código.
/// </summary>
public static class CatalogoModelos
{
    /// <summary>Id del modelo por defecto (decisión de Yuber 2026-12-15): Sonnet 5.5.</summary>
    public const string IdPorDefecto = "claude-sonnet-5-5";

    public static readonly IReadOnlyList<ModeloClaude> Todos =
    [
        new("claude-sonnet-5-5", "Sonnet 5.5", "Equilibrado — recomendado para el día a día"),
        new("claude-opus-5-5",   "Opus 5.5",   "Para trabajos pesados (más capaz, más caro)"),
        new("claude-haiku-5-5",  "Haiku 5.5",  "Rápido y económico (consultas simples)")
    ];

    /// <summary>Devuelve el modelo por id, o el de por defecto si no se reconoce.</summary>
    public static ModeloClaude Resolver(string? id)
    {
        foreach (var m in Todos)
            if (m.Id == id) return m;
        foreach (var m in Todos)
            if (m.Id == IdPorDefecto) return m;
        return Todos[0];
    }
}
