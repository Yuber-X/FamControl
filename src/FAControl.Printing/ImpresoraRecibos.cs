using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace FAControl.Printing;

/// <summary>
/// Impresión y exportación de recibos. El mismo visual de 80mm se manda a la
/// impresora (PrintVisual) o se rasteriza a 192 DPI dentro de un PDF de 80mm
/// de ancho (PdfSharp) — papel y archivo siempre idénticos.
/// </summary>
public static class ImpresoraRecibos
{
    /// <summary>Abre el diálogo de impresión del sistema. True si se envió a imprimir.</summary>
    public static bool Imprimir(FrameworkElement visual, string descripcion)
    {
        var dialogo = new PrintDialog();
        if (dialogo.ShowDialog() != true)
            return false;

        dialogo.PrintVisual(visual, descripcion);
        return true;
    }

    /// <summary>
    /// Imprime un FlowDocument, que PAGINA SOLO: sirve para documentos altos
    /// como el pagaré de 48 cuotas, que con PrintVisual se recortaba.
    ///
    /// La hoja sale paginada IGUAL que en la vista previa y en el PDF (ver
    /// <see cref="DocumentoImprimible"/>). Hasta el 2026-09-13 aquí se refluía
    /// el texto al área de la impresora con otro margen, y el corte de página
    /// caía en otro lugar: así se perdieron los nombres en las firmas del
    /// pagaré notarial. Ahora, si la impresora tiene menos área que la hoja,
    /// la página se achica entera en vez de rearmarse.
    /// </summary>
    public static bool ImprimirDocumento(System.Windows.Documents.FlowDocument documento, string descripcion)
    {
        var dialogo = new PrintDialog();
        if (dialogo.ShowDialog() != true)
            return false;

        var area = new Size(dialogo.PrintableAreaWidth, dialogo.PrintableAreaHeight);
        var paginador = DocumentoImprimible.Paginar(documento,
            area.Width > 0 && area.Height > 0 ? area : null);
        dialogo.PrintDocument(paginador, descripcion);
        return true;
    }

    /// <summary>
    /// Varios documentos con UN solo diálogo de impresora (imprimir contratos
    /// desde la importación, 2026-09-14): marcar tres contratos no tiene que
    /// significar elegir la impresora tres veces. Cada uno sale como su propio
    /// trabajo, con su nombre, para que en la cola se sepa qué es qué.
    /// </summary>
    public static bool ImprimirDocumentos(IReadOnlyList<(System.Windows.Documents.FlowDocument Documento, string Descripcion)> documentos)
    {
        if (documentos.Count == 0)
            return false;

        var dialogo = new PrintDialog();
        if (dialogo.ShowDialog() != true)
            return false;

        var area = new Size(dialogo.PrintableAreaWidth, dialogo.PrintableAreaHeight);
        foreach (var (documento, descripcion) in documentos)
        {
            var paginador = DocumentoImprimible.Paginar(documento,
                area.Width > 0 && area.Height > 0 ? area : null);
            dialogo.PrintDocument(paginador, descripcion);
        }
        return true;
    }

    /// <summary>
    /// Guarda un FlowDocument (p. ej. el pagaré) como PDF MULTIPÁGINA en hoja
    /// carta. Rasteriza cada página a 192 DPI sobre fondo blanco y la coloca en
    /// su hoja PDF — fiel a lo que se imprime, con el logo vectorial incluido.
    /// </summary>
    public static void GuardarDocumentoPdf(System.Windows.Documents.FlowDocument documento,
        string rutaDestino, string titulo)
    {
        const double escala = 2.0;                 // 96 → 192 DPI

        // La geometría de la fábrica, sin tocarla: el PDF archivado en el
        // expediente tiene que ser la misma hoja que se imprimió y se firmó.
        // Hasta el 2026-09-13 aquí se forzaba el margen a 64 y el acta notarial
        // (que usa 72) se paginaba distinto en el PDF que en el papel.
        var paginador = DocumentoImprimible.Paginar(documento);

        using var pdf = new PdfDocument();
        pdf.Info.Title = titulo;

        var temporales = new List<string>();
        try
        {
            for (var i = 0; i < paginador.PageCount; i++)
            {
                using var pagina = paginador.GetPage(i);
                var w = pagina.Size.Width;
                var h = pagina.Size.Height;

                var bitmap = new RenderTargetBitmap(
                    (int)Math.Ceiling(w * escala), (int)Math.Ceiling(h * escala),
                    96 * escala, 96 * escala, PixelFormats.Pbgra32);

                // Fondo blanco + contenido de la página (compone en dos pasadas)
                var fondo = new DrawingVisual();
                using (var dc = fondo.RenderOpen())
                    dc.DrawRectangle(Brushes.White, null, new Rect(pagina.Size));
                bitmap.Render(fondo);
                bitmap.Render(pagina.Visual);

                var rutaPng = Path.Combine(Path.GetTempPath(), $"facontrol-pagare-{Guid.NewGuid():N}.png");
                temporales.Add(rutaPng);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using (var archivo = File.Create(rutaPng))
                    encoder.Save(archivo);

                var pagPdf = pdf.AddPage();
                pagPdf.Width = XUnit.FromPoint(w * 72.0 / 96.0);   // DIU (96) → puntos (72)
                pagPdf.Height = XUnit.FromPoint(h * 72.0 / 96.0);
                using var grafico = XGraphics.FromPdfPage(pagPdf);
                using var imagen = XImage.FromFile(rutaPng);
                grafico.DrawImage(imagen, 0, 0, pagPdf.Width.Point, pagPdf.Height.Point);
            }
            pdf.Save(rutaDestino);
        }
        finally
        {
            foreach (var t in temporales)
                if (File.Exists(t))
                    File.Delete(t);
        }
    }

    /// <summary>
    /// Guarda un visual de UNA página como PDF del MISMO tamaño físico que el
    /// visual: el recibo de 302 DIU sale en 80mm y la factura o la ficha de
    /// 816 DIU salen en hoja carta (216mm).
    ///
    /// El ancho se DERIVA del visual y no se fija a mano: hasta el 2026-08-27
    /// esto escribía 80mm siempre, así que la factura de venta y la ficha del
    /// vehículo se guardaban en una tira de 8cm con el contenido de una carta
    /// encogido adentro.
    /// </summary>
    /// <param name="titulo">Título del PDF (el que muestra el lector en su barra).</param>
    public static void GuardarPdf(FrameworkElement visual, string rutaDestino,
        string titulo = "Documento — FAControl")
    {
        const double escala = 2.0; // 192 DPI: nítido sin archivos gigantes

        // Las factories miden y arreglan antes de devolver, pero un visual que
        // llegue sin layout daría 0×0: RenderTargetBitmap tira y la división
        // del alto se iría a infinito. Se mide aquí antes de confiar en el tamaño.
        if (visual.ActualWidth <= 0 || visual.ActualHeight <= 0)
        {
            visual.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            visual.Arrange(new Rect(visual.DesiredSize));
            visual.UpdateLayout();
        }
        if (visual.ActualWidth <= 0 || visual.ActualHeight <= 0)
            throw new InvalidOperationException(
                "El visual no tiene tamaño después de medirlo; no se puede exportar a PDF.");

        var ancho = (int)Math.Ceiling(visual.ActualWidth * escala);
        var alto = (int)Math.Ceiling(visual.ActualHeight * escala);

        var bitmap = new RenderTargetBitmap(ancho, alto, 96 * escala, 96 * escala, PixelFormats.Pbgra32);

        // Fondo blanco explícito: el visual puede tener zonas transparentes y
        // el PDF las mostraría negras en algunos lectores.
        var fondo = new DrawingVisual();
        using (var dc = fondo.RenderOpen())
            dc.DrawRectangle(Brushes.White, null,
                new Rect(0, 0, visual.ActualWidth, visual.ActualHeight));
        bitmap.Render(fondo);
        bitmap.Render(visual);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));

        var rutaPng = Path.Combine(Path.GetTempPath(), $"facontrol-recibo-{Guid.NewGuid():N}.png");
        try
        {
            using (var archivoPng = File.Create(rutaPng))
                encoder.Save(archivoPng);

            using var documento = new PdfDocument();
            documento.Info.Title = titulo;

            // DIU (96/pulgada) → puntos (72/pulgada), igual que GuardarDocumentoPdf
            var pagina = documento.AddPage();
            pagina.Width = XUnit.FromPoint(visual.ActualWidth * 72.0 / 96.0);
            pagina.Height = XUnit.FromPoint(visual.ActualHeight * 72.0 / 96.0);

            using (var grafico = XGraphics.FromPdfPage(pagina))
            using (var imagen = XImage.FromFile(rutaPng))
                grafico.DrawImage(imagen, 0, 0, pagina.Width.Point, pagina.Height.Point);

            documento.Save(rutaDestino);
        }
        finally
        {
            if (File.Exists(rutaPng))
                File.Delete(rutaPng);
        }
    }
}
