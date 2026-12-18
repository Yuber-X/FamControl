using System.Windows;
using System.Windows.Controls;
using FAControl.Common;

namespace FAControl.Views;

/// <summary>
/// El personaje del asistente. Muestra una pose/animación según <see cref="Estado"/>.
/// Hoy es un placeholder (emoji); el pixel-art final reemplaza el contenido de
/// «Figura» en el XAML sin tocar esta lógica ni los estados.
/// </summary>
public partial class PersonajeControl : UserControl
{
    public PersonajeControl()
    {
        InitializeComponent();
        Loaded += (_, _) => IrAlEstado(false);
    }

    /// <summary>Pose/ánimo actual del personaje.</summary>
    public EstadoAsistente Estado
    {
        get => (EstadoAsistente)GetValue(EstadoProperty);
        set => SetValue(EstadoProperty, value);
    }

    public static readonly DependencyProperty EstadoProperty = DependencyProperty.Register(
        nameof(Estado), typeof(EstadoAsistente), typeof(PersonajeControl),
        new PropertyMetadata(EstadoAsistente.Quieto, AlCambiarEstado));

    /// <summary>Tamaño del personaje (ancho = alto), en píxeles.</summary>
    public double Tamano
    {
        get => (double)GetValue(TamanoProperty);
        set => SetValue(TamanoProperty, value);
    }

    public static readonly DependencyProperty TamanoProperty = DependencyProperty.Register(
        nameof(Tamano), typeof(double), typeof(PersonajeControl),
        new PropertyMetadata(48.0, AlCambiarTamano));

    /// <summary>Tamaño de fuente del emoji placeholder (derivado de <see cref="Tamano"/>).</summary>
    public double EmojiTamano
    {
        get => (double)GetValue(EmojiTamanoProperty);
        set => SetValue(EmojiTamanoProperty, value);
    }

    public static readonly DependencyProperty EmojiTamanoProperty = DependencyProperty.Register(
        nameof(EmojiTamano), typeof(double), typeof(PersonajeControl), new PropertyMetadata(25.0));

    /// <summary>Emoji placeholder. Lo reemplaza el pixel-art en la versión final.</summary>
    public string Emoji
    {
        get => (string)GetValue(EmojiProperty);
        set => SetValue(EmojiProperty, value);
    }

    public static readonly DependencyProperty EmojiProperty = DependencyProperty.Register(
        nameof(Emoji), typeof(string), typeof(PersonajeControl), new PropertyMetadata("\U0001F610")); // 😐 neutro

    private static void AlCambiarEstado(DependencyObject d, DependencyPropertyChangedEventArgs e)
        => ((PersonajeControl)d).IrAlEstado(true);

    private static void AlCambiarTamano(DependencyObject d, DependencyPropertyChangedEventArgs e)
        => ((PersonajeControl)d).EmojiTamano = (double)e.NewValue * 0.52;

    private void IrAlEstado(bool conTransicion)
    {
        // El emoji expresa el ánimo mientras el pixel-art definitivo (fase 2) no
        // esté; los estados sin VisualState propio solo cambian la carita (GoToState
        // devuelve false sin lanzar).
        Emoji = EmojiDeEstado(Estado);
        VisualStateManager.GoToState(this, Estado.ToString(), conTransicion);
    }

    private static string EmojiDeEstado(EstadoAsistente estado) => estado switch
    {
        EstadoAsistente.Quieto     => "\U0001F610", // 😐 neutra
        EstadoAsistente.Hablando   => "\U0001F642", // 🙂
        EstadoAsistente.Senalando  => "\U0001F642", // 🙂
        EstadoAsistente.Error      => "\U0001F615", // 😕
        EstadoAsistente.Celebrando => "\U0001F604", // 😄
        EstadoAsistente.Pensando   => "\U0001F914", // 🤔
        EstadoAsistente.Feliz      => "\U0001F60A", // 😊
        EstadoAsistente.Asombrado  => "\U0001F62E", // 😮
        EstadoAsistente.Riendo     => "\U0001F606", // 😆
        EstadoAsistente.Triste     => "\U0001F622", // 😢
        _                          => "\U0001F610"
    };
}
