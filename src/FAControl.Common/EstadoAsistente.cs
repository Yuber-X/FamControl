namespace FAControl.Common;

/// <summary>
/// El ánimo/pose del personaje del asistente. Gobierna su animación en
/// <c>PersonajeControl</c>. El pixel-art final (fase 2) reemplaza los visuales
/// sin tocar estos estados ni quién los dispara.
/// </summary>
public enum EstadoAsistente
{
    /// <summary>En reposo: cara NEUTRA (😐), respira/flota suave invitando al toque.</summary>
    Quieto,
    /// <summary>Está respondiendo: asiente levemente.</summary>
    Hablando,
    /// <summary>Muestra un paso o lleva a una pantalla: se inclina señalando.</summary>
    Senalando,
    /// <summary>Algo salió mal o no entendió: se sacude un poco.</summary>
    Error,
    /// <summary>La acción salió bien: da un saltito (cara feliz).</summary>
    Celebrando,
    /// <summary>Pensando una respuesta de Claude.</summary>
    Pensando,
    /// <summary>Contento con la inteligencia activa.</summary>
    Feliz,
    /// <summary>Se asombra por algo.</summary>
    Asombrado,
    /// <summary>Se ríe de algo simple.</summary>
    Riendo,
    /// <summary>Triste: SOLO cuando se agotan los tokens. Se mantiene así hasta reponerlos.</summary>
    Triste
}
