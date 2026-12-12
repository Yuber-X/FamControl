namespace FAControl.Common;

/// <summary>
/// El ánimo/pose del personaje del asistente. Gobierna su animación en
/// <c>PersonajeControl</c>. El pixel-art final (fase 2) reemplaza los visuales
/// sin tocar estos estados ni quién los dispara.
/// </summary>
public enum EstadoAsistente
{
    /// <summary>En reposo: respira/flota suave invitando al toque.</summary>
    Quieto,
    /// <summary>Está respondiendo: asiente levemente.</summary>
    Hablando,
    /// <summary>Muestra un paso o lleva a una pantalla: se inclina señalando.</summary>
    Senalando,
    /// <summary>Algo salió mal o no entendió: se sacude un poco.</summary>
    Error,
    /// <summary>La acción salió bien: da un saltito.</summary>
    Celebrando
}
