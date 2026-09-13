using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace FAControl.Printing;

/// <summary>Una firma: el nombre bajo la raya y, debajo, en qué calidad firma.</summary>
public sealed record Firmante(string Nombre, string? Rol = null);

/// <summary>
/// Firmas que NO se parten entre dos hojas (corregido el 2026-09-13).
///
/// Hasta hoy las firmas eran una tabla de FlowDocument. Una fila de tabla se
/// puede partir en el salto de página, y en el pagaré notarial se partió: la
/// raya quedó abajo de la primera hoja, el rol arriba de la segunda y el
/// nombre del deudor y el del representante no salieron en ninguna. Es el
/// reclamo de Jean Carlo del 2026-09-11.
///
/// Un <see cref="BlockUIContainer"/> es indivisible para el paginador: si no
/// entra entero, baja entero a la hoja siguiente. Por eso todo lo de acá se
/// arma como elementos visuales y se entrega dentro de uno solo.
/// </summary>
public static class BloqueFirmas
{
    private static readonly FontFamily Fuente = new("Segoe UI");
    private static readonly Brush Tinta = Congelar(Color.FromRgb(0x1A, 0x1A, 0x1A));
    private static readonly Brush TintaSuave = Congelar(Color.FromRgb(0x55, 0x55, 0x53));

    // Los mismos tamaños que tenían las firmas en tabla, para que el papel no
    // cambie de aspecto con la corrección.
    private const double TamanoNombre = 10.5;
    private const double TamanoRol = 9.5;

    private static Brush Congelar(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    /// <summary>Todo el contenido en un bloque que el paginador no puede cortar.</summary>
    public static BlockUIContainer Indivisible(UIElement contenido, double espacioAntes = 0,
        double espacioDespues = 0) =>
        new(contenido) { Margin = new Thickness(0, espacioAntes, 0, espacioDespues) };

    /// <summary>Dos firmas lado a lado. Una de las dos puede faltar.</summary>
    public static UIElement Par(Firmante? izquierda, Firmante? derecha, double separacion = 72,
        double espacioDespues = 34)
    {
        var grid = new Grid { Margin = new Thickness(0, 0, 0, espacioDespues) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(separacion) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        if (izquierda is not null)
            grid.Children.Add(Firma(izquierda, 0));
        if (derecha is not null)
            grid.Children.Add(Firma(derecha, 2));
        return grid;
    }

    /// <summary>Una firma sola, centrada (el notario).</summary>
    public static UIElement Centrada(Firmante firmante, double espacioDespues = 0)
    {
        var grid = new Grid { Margin = new Thickness(0, 0, 0, espacioDespues) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.25, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(Firma(firmante, 1));
        return grid;
    }

    private static StackPanel Firma(Firmante firmante, int columna)
    {
        var panel = new StackPanel();
        Grid.SetColumn(panel, columna);

        // La raya es un borde y no una fila de guiones bajos: los guiones
        // miden distinto en cada fuente y en una impresora sin Segoe UI la
        // raya se salía de la columna.
        panel.Children.Add(new Border
        {
            Height = 1,
            Background = TintaSuave,
            Margin = new Thickness(8, 0, 8, 4)
        });

        // Un nombre vacío deja la línea en blanco para llenar a mano, pero
        // ocupa su alto: si no, las dos firmas de la fila quedarían desparejas.
        panel.Children.Add(new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(firmante.Nombre) ? " " : firmante.Nombre,
            FontFamily = Fuente,
            FontSize = TamanoNombre,
            FontWeight = FontWeights.SemiBold,
            Foreground = Tinta,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap
        });

        if (!string.IsNullOrWhiteSpace(firmante.Rol))
            panel.Children.Add(new TextBlock
            {
                Text = firmante.Rol,
                FontFamily = Fuente,
                FontSize = TamanoRol,
                Foreground = TintaSuave,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 1, 0, 0)
            });

        return panel;
    }
}
