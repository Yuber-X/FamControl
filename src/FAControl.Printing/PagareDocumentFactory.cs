using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;
using FAControl.Models;

namespace FAControl.Printing;

/// <summary>
/// Construye el pagaré como FlowDocument.
///
/// FlowDocument y NO un Visual fijo a propósito: PAGINA SOLO. El pagaré real
/// del cliente tiene 48 cuotas y no cabe en una hoja; con PrintVisual se
/// recortaba (era el BLOCKER anotado el 2026-07-17). El DocumentPaginator del
/// FlowDocument reparte la tabla en las páginas que hagan falta.
/// </summary>
public static class PagareDocumentFactory
{
    private static readonly CultureInfo CulturaRd = CultureInfo.GetCultureInfo("es-DO");
    private static readonly FontFamily Fuente = new("Segoe UI");
    private static readonly Brush Tinta = new SolidColorBrush(Color.FromRgb(0x1A, 0x1A, 0x1A));
    private static readonly Brush TintaSuave = new SolidColorBrush(Color.FromRgb(0x55, 0x55, 0x53));
    private static readonly Brush Linea = new SolidColorBrush(Color.FromRgb(0xCC, 0xCC, 0xCC));
    // Marca Familia Almonte (navy + dorado) para el encabezado del pagaré
    private static readonly Color Navy = Color.FromRgb(0x1B, 0x26, 0x3B);
    private static readonly Color Oro = Color.FromRgb(0xC9, 0xA1, 0x5A);
    private static readonly Brush BrushNavy = Congelar(new SolidColorBrush(Navy));
    private static readonly Brush BrushOro = Congelar(new SolidColorBrush(Oro));

    private static Brush Congelar(SolidColorBrush b) { b.Freeze(); return b; }

    /// <summary>
    /// Lo que va en lugar del cuadro de cuotas en un préstamo ABIERTO (pedido de
    /// Verónica, 2026-09-17): el total a pagar y la fecha en que se entregó el
    /// dinero, y en dos renglones cómo funciona el préstamo.
    ///
    /// El total es el del plazo cargado en el sistema y baja si el cliente abona
    /// antes; eso se dice en el papel para no prometer un número que el propio
    /// préstamo desmiente cuando el cliente abona.
    /// </summary>
    private static Block ResumenAbierto(PagareImpreso p)
    {
        var caja = new Table { CellSpacing = 0, Margin = new Thickness(0, 4, 0, 16) };
        caja.Columns.Add(new TableColumn { Width = new GridLength(1, GridUnitType.Star) });
        var grupo = new TableRowGroup();
        caja.RowGroups.Add(grupo);

        void Fila(string etiqueta, string valor)
        {
            var parrafo = new Paragraph { Margin = new Thickness(0), LineHeight = 22 };
            parrafo.Inlines.Add(new Run(etiqueta) { Foreground = TintaSuave, FontSize = 11 });
            parrafo.Inlines.Add(new Run("   "));
            parrafo.Inlines.Add(new Bold(new Run(valor) { FontSize = 14 }));
            var celda = new TableCell(parrafo)
            {
                Padding = new Thickness(14, 10, 14, 10),
                BorderBrush = Linea,
                BorderThickness = new Thickness(1, 1, 1, grupo.Rows.Count == 0 ? 0 : 1)
            };
            var fila = new TableRow();
            fila.Cells.Add(celda);
            grupo.Rows.Add(fila);
        }

        Fila("TOTAL A PAGAR", $"$R.D {p.TotalAPagar.ToString("N2", CulturaRd)}");
        Fila("FECHA DEL PRÉSTAMO", p.FechaPrestamoTexto);
        // Solo si se pactó una (050): un préstamo abierto normalmente no la tiene
        if (p.FechaLimite is not null)
            Fila("FECHA LÍMITE", p.FechaLimiteTexto);

        var bloque = new Section();
        bloque.Blocks.Add(caja);
        bloque.Blocks.Add(Parrafo(
            "Este préstamo es ABIERTO: no tiene cuadro de cuotas fijas. Pago el interés de cada " +
            "mes y puedo abonar a capital cuando quiera y cuanto quiera; cada abono se hace " +
            "constar en un recibo, reduce el capital pendiente y, con él, el interés de los " +
            "períodos siguientes. Si abono antes, el total indicado arriba disminuye." +
            (p.FechaLimite is null
                ? " No se pactó fecha límite: el capital se salda cuando el deudor lo abone."
                : " En la fecha límite indicada debe quedar saldado el capital pendiente."),
            11, FontWeights.Normal, espacioDespues: 16));
        return bloque;
    }

    /// <summary>Documento carta listo para imprimir o previsualizar.</summary>
    public static FlowDocument Crear(PagareImpreso p)
    {
        var doc = new FlowDocument
        {
            FontFamily = Fuente,
            Foreground = Tinta,
            PagePadding = new Thickness(64),   // margen de hoja
            ColumnWidth = double.PositiveInfinity,  // una sola columna
            FontSize = 12,
            Background = Brushes.White
        };
        // Tamaño carta (8.5 x 11 pulgadas a 96 DPI)
        doc.PageWidth = 816;
        doc.PageHeight = 1056;
        DocumentoImprimible.SetPie(doc, new PieDePagina(p.NombreNegocio, $"Pagaré  ·  Préstamo {p.CodigoPrestamo}"));

        // --- Encabezado de marca: logo FA vectorial + negocio + regla dorada ---
        var contacto = new[] { p.Prestamista, p.Ciudad, p.Telefono, p.Email }
            .Where(s => !string.IsNullOrWhiteSpace(s));
        var subtitulo = string.Join("  ·  ", contacto);
        if (!string.IsNullOrWhiteSpace(p.Rnc))
            subtitulo = string.IsNullOrEmpty(subtitulo) ? $"RNC {p.Rnc}" : $"{subtitulo}  ·  RNC {p.Rnc}";
        doc.Blocks.Add(EncabezadoMarca(p.NombreNegocio, subtitulo));
        doc.Blocks.Add(ReglaDorada());

        // --- Título ---
        var titulo = Parrafo("Pagaré", 20, FontWeights.Bold, espacioDespues: 16);
        titulo.TextAlignment = TextAlignment.Center;
        doc.Blocks.Add(titulo);

        // --- Declaración de deuda ---
        var acreedor = string.IsNullOrWhiteSpace(p.Prestamista) ? p.NombreNegocio : p.Prestamista;
        var declaracion = new Paragraph { Margin = new Thickness(0, 0, 0, 16), LineHeight = 20 };
        declaracion.Inlines.Add(new Run("Yo, "));
        declaracion.Inlines.Add(new Bold(new Run(p.DeudorNombre)));
        declaracion.Inlines.Add(new Run($", cédula #{p.DeudorCedula} debo pagar a "));
        declaracion.Inlines.Add(new Bold(new Run(acreedor)));
        declaracion.Inlines.Add(new Run(" la suma de "));
        declaracion.Inlines.Add(new Bold(new Run($"$R.D {p.MontoPrestado.ToString("N2", CulturaRd)}")));
        if (!string.IsNullOrWhiteSpace(p.TasaTexto))
        {
            declaracion.Inlines.Add(new Run(" con una tasa de interés del "));
            declaracion.Inlines.Add(new Bold(new Run(p.TasaTexto)));
        }
        // SIN CUADRO DE CUOTAS (pedido de Verónica, 2026-09-17): en el préstamo
        // abierto el cliente abona cuando quiere, así que la frase no puede
        // remitir a una tabla que no se imprime.
        declaracion.Inlines.Add(new Run(p.SinPlanDeCuotas
            ? "."
            : " como se detalla a continuación:"));
        doc.Blocks.Add(declaracion);

        if (p.SinPlanDeCuotas)
        {
            doc.Blocks.Add(ResumenAbierto(p));
        }
        else
        {
            // --- Tabla de cuotas (se pagina sola) ---
            doc.Blocks.Add(TablaCuotas(p));

            // --- Total ---
            var total = Parrafo($"Total a pagar: $R.D {p.TotalAPagar.ToString("N2", CulturaRd)}",
                12, FontWeights.Bold, espacioAntes: 12, espacioDespues: 20);
            total.TextAlignment = TextAlignment.Right;
            doc.Blocks.Add(total);
        }

        // --- Cláusula legal (textual, del PDF del cliente) ---
        doc.Blocks.Add(Parrafo(
            "En caso de incumplimiento con el presente préstamo quedan afectados todos mis " +
            "bienes habidos y por haber para el pago inmediato de esta deuda sin ninguna " +
            "formalidad judicial.", 11, FontWeights.Normal, espacioDespues: 4));
        doc.Blocks.Add(Parrafo(
            $"Al firmar acepto compartir esta información crediticia con {p.NombreNegocio}.",
            11, FontWeights.Normal, espacioDespues: 40));

        // --- Firmas y fecha ---
        // Un solo bloque indivisible (2026-09-13): antes eran una tabla y el
        // salto de página podía partir la fila, dejando la raya en una hoja y
        // el nombre en la otra, o en ninguna.
        var firmas = new StackPanel();
        firmas.Children.Add(BloqueFirmas.Par(
            new Firmante(p.DeudorNombre), new Firmante(acreedor),
            separacion: 88, espacioDespues: 30));
        firmas.Children.Add(new TextBlock
        {
            Text = DateTime.Now.ToString(@"dd'.'MM'.'yyyy hh':'mm tt", CulturaRd),
            FontFamily = Fuente,
            FontSize = 10,
            Foreground = TintaSuave,
            TextAlignment = TextAlignment.Center
        });
        doc.Blocks.Add(BloqueFirmas.Indivisible(firmas));

        return doc;
    }

    /// <summary>
    /// Encabezado de marca: badge navy con el monograma FA vectorial (la misma
    /// geometría del LogoFA de la app) + nombre y contacto del negocio. Se dibuja
    /// con shapes WPF, no es una imagen pegada: nítido a cualquier zoom/impresión.
    /// </summary>
    private static BlockUIContainer EncabezadoMarca(string nombreNegocio, string subtitulo)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var badge = LogoFa.Badge(60);
        Grid.SetColumn(badge, 0);
        grid.Children.Add(badge);

        var textos = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) };
        textos.Children.Add(new TextBlock
        {
            Text = nombreNegocio,
            FontFamily = Fuente,
            FontSize = 18,
            FontWeight = FontWeights.Bold,
            Foreground = BrushNavy
        });
        if (!string.IsNullOrWhiteSpace(subtitulo))
            textos.Children.Add(new TextBlock
            {
                Text = subtitulo,
                FontFamily = Fuente,
                FontSize = 10.5,
                Foreground = TintaSuave,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2, 0, 0)
            });
        Grid.SetColumn(textos, 1);
        grid.Children.Add(textos);

        return new BlockUIContainer(grid) { Margin = new Thickness(0, 0, 0, 8) };
    }

    /// <summary>Regla dorada fina bajo el encabezado (acento de marca moderno).</summary>
    private static BlockUIContainer ReglaDorada() =>
        new(new Border { Height = 2.5, Background = BrushOro, Margin = new Thickness(0, 0, 0, 18) })
        {
            Margin = new Thickness(0)
        };

    private static Table TablaCuotas(PagareImpreso p)
    {
        // Anchos FIJOS que suman menos que el ancho útil de la hoja (688px con
        // márgenes de 64): con columna estrella la tabla se estiraba y la última
        // columna se salía de la página.
        var tabla = new Table { CellSpacing = 0, Margin = new Thickness(0) };
        tabla.Columns.Add(new TableColumn { Width = new GridLength(50) });
        tabla.Columns.Add(new TableColumn { Width = new GridLength(150) });
        tabla.Columns.Add(new TableColumn { Width = new GridLength(150) });

        var grupo = new TableRowGroup();

        // Encabezado — se repite en cada página gracias a KeepWithNext del flujo
        var cab = new TableRow { Background = new SolidColorBrush(Color.FromRgb(0xF2, 0xF2, 0xF2)) };
        cab.Cells.Add(Celda("#", FontWeights.SemiBold));
        cab.Cells.Add(Celda("Fecha", FontWeights.SemiBold));
        cab.Cells.Add(Celda("Cuota", FontWeights.SemiBold, TextAlignment.Right));
        grupo.Rows.Add(cab);

        foreach (var c in p.Cuotas)
        {
            var fila = new TableRow();
            fila.Cells.Add(Celda(c.Numero.ToString(CulturaRd), FontWeights.Normal));
            fila.Cells.Add(Celda(c.FechaTexto, FontWeights.Normal));
            fila.Cells.Add(Celda(c.Cuota.ToString("N2", CulturaRd), FontWeights.Normal, TextAlignment.Right));
            grupo.Rows.Add(fila);
        }

        tabla.RowGroups.Add(grupo);
        return tabla;
    }

    private static TableCell Celda(string texto, FontWeight peso,
        TextAlignment alineacion = TextAlignment.Left)
    {
        var parrafo = new Paragraph(new Run(texto))
        {
            FontWeight = peso,
            FontSize = 11,
            Margin = new Thickness(0),
            TextAlignment = alineacion
        };
        return new TableCell(parrafo)
        {
            Padding = new Thickness(6, 4, 6, 4),
            BorderBrush = Linea,
            BorderThickness = new Thickness(0, 0, 0, 0.5)
        };
    }

    private static Paragraph Parrafo(string texto, double tamano, FontWeight peso,
        Brush? color = null, double espacioAntes = 0, double espacioDespues = 0) =>
        new(new Run(texto))
        {
            FontSize = tamano,
            FontWeight = peso,
            Foreground = color ?? Tinta,
            Margin = new Thickness(0, espacioAntes, 0, espacioDespues)
        };
}
