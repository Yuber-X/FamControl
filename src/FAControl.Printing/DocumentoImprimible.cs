using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace FAControl.Printing;

/// <summary>
/// Lo que va al pie de cada hoja. El número de página lo pone el paginador.
/// </summary>
/// <param name="Izquierda">Normalmente el nombre del negocio.</param>
/// <param name="Centro">Qué documento es: "Pagaré notarial · Préstamo P-000123".</param>
public sealed record PieDePagina(string Izquierda, string Centro);

/// <summary>
/// UNA sola paginación para la pantalla, el PDF y la impresora
/// (corregido el 2026-09-13).
///
/// EL DEFECTO. El pagaré notarial salía bien en la vista previa y cortado en
/// papel: sin el nombre del deudor ni el del representante. Había TRES
/// paginaciones del mismo documento — el visor usaba el margen de la fábrica
/// (72), el PDF lo forzaba a 64 y la impresora refluía el texto al área de la
/// impresora con 48. Con otro margen el corte de página caía en otro lugar, y
/// caía justo dentro de la tabla de firmas: WPF parte una fila de tabla entre
/// dos hojas, así que la raya quedaba en la primera, el rol en la segunda y el
/// nombre se perdía en el medio. Lo que el usuario aprobaba en pantalla no era
/// lo que se imprimía.
///
/// LA REGLA AHORA. El documento se pagina con la geometría que le dio su
/// fábrica (carta, su propio margen) y NADIE la cambia. Si la impresora tiene
/// un área más chica (una hoja A4), la página entera se ACHICA para entrar —
/// nunca se refluye el texto.
///
/// EL PIE. Un FlowDocument no tiene pie de página. Se dibuja aquí, encima de
/// cada hoja ya paginada, y viaja con el documento como propiedad adjunta: la
/// fábrica lo pone y la impresora, el PDF y la vista previa lo encuentran solos.
/// </summary>
public static class DocumentoImprimible
{
    public static readonly DependencyProperty PieProperty = DependencyProperty.RegisterAttached(
        "Pie", typeof(PieDePagina), typeof(DocumentoImprimible), new PropertyMetadata(null));

    public static void SetPie(FlowDocument documento, PieDePagina? pie) =>
        documento.SetValue(PieProperty, pie);

    public static PieDePagina? GetPie(FlowDocument documento) =>
        (PieDePagina?)documento.GetValue(PieProperty);

    /// <summary>Carta a 96 DPI: lo que usan todas las fábricas.</summary>
    public static readonly Size Carta = new(816, 1056);

    /// <summary>
    /// El paginador del documento, con su pie si lo tiene.
    /// </summary>
    /// <param name="areaDestino">
    /// Área imprimible de la impresora. Si es más chica que la hoja, cada página
    /// se achica para entrar. Null = tamaño original (PDF y vista previa).
    /// </param>
    public static DocumentPaginator Paginar(FlowDocument documento, Size? areaDestino = null)
    {
        var tamano = TamanoDe(documento);
        documento.PageWidth = tamano.Width;
        documento.PageHeight = tamano.Height;
        documento.ColumnWidth = double.PositiveInfinity;

        var baseP = ((IDocumentPaginatorSource)documento).DocumentPaginator;
        baseP.PageSize = tamano;
        baseP.ComputePageCount();

        return new PaginadorConPie(baseP, GetPie(documento), documento.PagePadding, areaDestino);
    }

    /// <summary>
    /// Cuántas hojas ocupa el documento tal como está ahora. Lo usa el acta
    /// notarial para decidir si las firmas ya cayeron en la segunda hoja.
    /// </summary>
    public static int ContarPaginas(FlowDocument documento)
    {
        var tamano = TamanoDe(documento);
        documento.PageWidth = tamano.Width;
        documento.PageHeight = tamano.Height;
        documento.ColumnWidth = double.PositiveInfinity;
        var paginador = ((IDocumentPaginatorSource)documento).DocumentPaginator;
        paginador.PageSize = tamano;
        paginador.ComputePageCount();
        return paginador.PageCount;
    }

    /// <summary>
    /// El documento ya paginado, como hojas fijas para un DocumentViewer. Es lo
    /// que permite que la vista previa muestre el pie: el visor de FlowDocument
    /// pagina por su cuenta y no sabe dibujarlo.
    /// </summary>
    public static FixedDocument AVistaPrevia(FlowDocument documento)
    {
        var paginador = Paginar(documento);
        var fijo = new FixedDocument();
        fijo.DocumentPaginator.PageSize = paginador.PageSize;

        for (var i = 0; i < paginador.PageCount; i++)
        {
            var pagina = paginador.GetPage(i);
            var hoja = new FixedPage
            {
                Width = pagina.Size.Width,
                Height = pagina.Size.Height,
                Background = Brushes.White
            };
            hoja.Children.Add(new AnfitrionVisual(pagina.Visual, pagina.Size));

            var contenido = new PageContent();
            ((System.Windows.Markup.IAddChild)contenido).AddChild(hoja);
            fijo.Pages.Add(contenido);
        }
        return fijo;
    }

    private static Size TamanoDe(FlowDocument documento) => new(
        double.IsNaN(documento.PageWidth) ? Carta.Width : documento.PageWidth,
        double.IsNaN(documento.PageHeight) ? Carta.Height : documento.PageHeight);

    /// <summary>
    /// Cuelga un Visual suelto (la hoja paginada) dentro del árbol de
    /// elementos de una FixedPage, que solo acepta UIElement.
    /// </summary>
    private sealed class AnfitrionVisual : FrameworkElement
    {
        private readonly Visual _hijo;
        private readonly Size _tamano;

        public AnfitrionVisual(Visual hijo, Size tamano)
        {
            _hijo = hijo;
            _tamano = tamano;
            AddVisualChild(hijo);
        }

        protected override int VisualChildrenCount => 1;
        protected override Visual GetVisualChild(int index) => _hijo;
        protected override Size MeasureOverride(Size availableSize) => _tamano;
    }

    /// <summary>
    /// Decora el paginador del FlowDocument: dibuja el pie y, si hace falta,
    /// achica la hoja al área de la impresora.
    /// </summary>
    private sealed class PaginadorConPie : DocumentPaginator
    {
        private static readonly FontFamily Fuente = new("Segoe UI");
        private static readonly Typeface Normal = new(Fuente, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        private static readonly Typeface Semi = new(Fuente, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        private static readonly Brush Navy = Congelar(Color.FromRgb(0x1B, 0x26, 0x3B));
        private static readonly Brush Oro = Congelar(Color.FromRgb(0xC9, 0xA1, 0x5A));
        private static readonly Brush Gris = Congelar(Color.FromRgb(0x6B, 0x6B, 0x68));

        private readonly DocumentPaginator _base;
        private readonly PieDePagina? _pie;
        private readonly Thickness _margen;
        private readonly Size? _destino;

        // Una hoja se arma UNA vez. La hoja original se cuelga dentro de un
        // ContainerVisual, y un Visual tiene un solo padre: si la cola de
        // impresión pidiera la misma página dos veces, armarla de nuevo
        // intentaría colgarla en un segundo contenedor y WPF lanzaría
        // "el Visual ya es hijo de otro".
        private readonly Dictionary<int, DocumentPage> _hojas = [];

        public PaginadorConPie(DocumentPaginator basePaginador, PieDePagina? pie,
            Thickness margen, Size? destino)
        {
            _base = basePaginador;
            _pie = pie;
            _margen = margen;
            _destino = destino;
        }

        private static Brush Congelar(Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        public override bool IsPageCountValid => _base.IsPageCountValid;
        public override int PageCount => _base.PageCount;
        public override IDocumentPaginatorSource Source => _base.Source;

        public override Size PageSize
        {
            get => _destino ?? _base.PageSize;
            // La geometría la fija la fábrica. Un visor o una impresora que
            // intente cambiarla volvería a abrir el defecto de las tres
            // paginaciones, así que se ignora a propósito.
            set { }
        }

        public override DocumentPage GetPage(int pageNumber)
        {
            if (_hojas.TryGetValue(pageNumber, out var yaArmada))
                return yaArmada;
            var hojaArmada = Armar(pageNumber);
            _hojas[pageNumber] = hojaArmada;
            return hojaArmada;
        }

        private DocumentPage Armar(int pageNumber)
        {
            var original = _base.GetPage(pageNumber);
            var tamano = original.Size;

            var hoja = new ContainerVisual();
            hoja.Children.Add(original.Visual);
            if (_pie is not null)
                hoja.Children.Add(DibujarPie(pageNumber + 1, _base.PageCount, tamano));

            if (_destino is not { } destino || (destino.Width >= tamano.Width && destino.Height >= tamano.Height))
                return new DocumentPage(hoja, tamano, original.BleedBox, original.ContentBox);

            // Solo se achica, y parejo en los dos ejes: deformar un contrato
            // para llenar la hoja no es aceptable.
            var escala = Math.Min(destino.Width / tamano.Width, destino.Height / tamano.Height);
            var desplazamiento = (destino.Width - tamano.Width * escala) / 2;
            var grupo = new TransformGroup();
            grupo.Children.Add(new ScaleTransform(escala, escala));
            grupo.Children.Add(new TranslateTransform(desplazamiento, 0));
            hoja.Transform = grupo;

            return new DocumentPage(hoja, destino, new Rect(destino), new Rect(destino));
        }

        /// <summary>
        /// Regla dorada fina y tres textos: negocio a la izquierda, documento al
        /// centro y la página a la derecha. Es el mismo lenguaje del
        /// encabezado (navy + oro), en chico.
        /// </summary>
        private Visual DibujarPie(int pagina, int total, Size tamano)
        {
            var visual = new DrawingVisual();
            var izquierda = _margen.Left;
            var derecha = tamano.Width - _margen.Right;
            var ancho = derecha - izquierda;
            // Dentro del margen de abajo, sin pisar el contenido y lejos del
            // borde: muchas impresoras no imprimen el último cuarto de pulgada
            // (24 px), y ahí se perdía el número de página.
            var y = tamano.Height - Math.Max(40, _margen.Bottom * 0.75);

            using var dc = visual.RenderOpen();
            dc.DrawRectangle(Oro, null, new Rect(izquierda, y, ancho, 1.2));

            var textoY = y + 6;
            var pixelsPorDip = 1.0;

            var negocio = Texto(_pie!.Izquierda, Semi, Navy, 8.5, pixelsPorDip, ancho * 0.32);
            dc.DrawText(negocio, new Point(izquierda, textoY));

            var numero = Texto($"Página {pagina} de {total}", Normal, Gris, 8.5, pixelsPorDip, ancho * 0.2);
            numero.TextAlignment = TextAlignment.Right;
            dc.DrawText(numero, new Point(derecha - numero.MaxTextWidth, textoY));

            var centro = Texto(_pie.Centro, Normal, Gris, 8.5, pixelsPorDip, ancho * 0.44);
            centro.TextAlignment = TextAlignment.Center;
            dc.DrawText(centro, new Point(izquierda + (ancho - centro.MaxTextWidth) / 2, textoY));

            return visual;
        }

        private static FormattedText Texto(string texto, Typeface tipo, Brush color, double tamano,
            double pixelsPorDip, double anchoMaximo) =>
            new(texto, CultureInfo.GetCultureInfo("es-DO"), FlowDirection.LeftToRight, tipo,
                tamano * 96.0 / 72.0, color, pixelsPorDip)
            {
                MaxTextWidth = Math.Max(1, anchoMaximo),
                MaxLineCount = 1,
                Trimming = TextTrimming.CharacterEllipsis
            };
    }
}
