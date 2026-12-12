namespace FAControl.Services.Asistente;

/// <summary>
/// El "guión" del asistente: todo el contenido que el bot sabe responder.
/// Se carga desde un JSON embebido (<c>guion.es-do.json</c>) para poder
/// editar textos y pasos sin recompilar. Es contenido, no lógica: la lógica
/// de búsqueda vive en <see cref="CoincididorTemas"/> y <see cref="AsistenteService"/>.
/// </summary>
public sealed record GuionAsistente
{
    public IReadOnlyList<TemaAsistente> Temas { get; init; } = [];
}

/// <summary>
/// Un tema que el asistente conoce: una pregunta frecuente con su respuesta y,
/// opcionalmente, una guía de pasos y una acción sugerida (fase 4).
/// </summary>
public sealed record TemaAsistente
{
    /// <summary>Identificador estable (kebab-case). Lo usa la navegación interna del chat.</summary>
    public string Id { get; init; } = "";

    /// <summary>Título corto que se muestra como botón/sugerencia.</summary>
    public string Titulo { get; init; } = "";

    /// <summary>Agrupador opcional ("Préstamos", "Cobros", "Respaldo"...).</summary>
    public string? Categoria { get; init; }

    /// <summary>
    /// Modos de la suite donde aplica, por nombre de <c>ModoApp</c>
    /// (PrestControl, DealerControl, AutoControl, Pos500). Vacío = todos.
    /// Se guardan como texto para que el guión (JSON) no dependa del enum.
    /// </summary>
    public IReadOnlyList<string> Modos { get; init; } = [];

    /// <summary>Palabras clave y sinónimos con los que la clienta podría preguntar.</summary>
    public IReadOnlyList<string> Claves { get; init; } = [];

    /// <summary>Respuesta en una o dos frases, en español dominicano claro.</summary>
    public string Respuesta { get; init; } = "";

    /// <summary>Pasos guiados "muéstrame cómo" (opcional).</summary>
    public IReadOnlyList<PasoGuia> Pasos { get; init; } = [];

    /// <summary>
    /// Acción "a un click" sugerida (opcional). En la fase 1 solo se declara;
    /// la ejecución (navegar + pre-llenar) llega en la fase 4. El bot NUNCA
    /// hace la operación destructiva: lleva a la persona al flujo seguro.
    /// </summary>
    public AccionAsistente? Accion { get; init; }

    /// <summary>¿Este tema aparece entre las sugerencias iniciales del panel?</summary>
    public bool Destacado { get; init; }
}

/// <summary>Un paso de una guía, numerado, con una pista opcional.</summary>
public sealed record PasoGuia(int Numero, string Texto, string? Pista = null);

/// <summary>
/// Una acción sugerida por el asistente. <paramref name="Destino"/> es el
/// nombre de una página del shell (<c>Pagina</c>) a la que llevar a la persona.
/// </summary>
public sealed record AccionAsistente(string Etiqueta, string Destino, string? Parametro = null);
