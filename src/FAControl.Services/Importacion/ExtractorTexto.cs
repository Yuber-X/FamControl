using System.IO;
using System.Text;
using DocumentFormat.OpenXml.Packaging;
using W = DocumentFormat.OpenXml.Wordprocessing;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;
using Serilog;

namespace FAControl.Services.Importacion;

/// <summary>
/// Reconocimiento de texto en imágenes. La interfaz vive acá y las
/// implementaciones en la App: el OCR que trae Windows necesita un target de
/// Windows 10 que Services no tiene, y Tesseract trae DLL nativas.
///
/// DOS LECTORES (2026-09-14). Se registran en orden: el primero es el
/// principal (Tesseract) y el segundo da una SEGUNDA OPINIÓN (Windows). Si el
/// principal no puede arrancar en esa PC, el segundo pasa a ser el principal.
/// </summary>
public interface IMotorOcr
{
    /// <summary>Null si se puede usar; si no, el porqué explicado para el usuario.</summary>
    string? MotivoNoDisponible { get; }

    Task<string> LeerImagenAsync(string ruta, CancellationToken ct = default);
}

/// <summary>Los botones de la pantalla de importación.</summary>
public enum FormatoImportacion
{
    Pdf,
    Word,
    Excel,
    Foto
}

/// <summary>Texto sacado de un archivo, y si hubo que leerlo con OCR.</summary>
/// <param name="SegundaLectura">
/// Lo que leyó el segundo lector de la misma imagen, para comparar números.
/// Null si no hubo foto o si en esa PC hay un solo lector que funcione.
/// </param>
public sealed record TextoExtraido(string Texto, bool DesdeOcr, string? SegundaLectura = null);

/// <summary>
/// Saca el texto de cada tipo de archivo. No interpreta nada: eso lo hace
/// <see cref="LectorDocumentos"/>. Los errores se explican para el usuario
/// (pedido del cliente: "si no se pudo analizar, lanzar un mensaje con su
/// explicación").
/// </summary>
public sealed class ExtractorTexto
{
    private readonly IReadOnlyList<IMotorOcr> _motores;

    /// <param name="motores">En orden: principal primero, segunda opinión después.</param>
    public ExtractorTexto(IEnumerable<IMotorOcr> motores) => _motores = [.. motores];

    /// <summary>Extensiones que acepta cada botón.</summary>
    public static IReadOnlyList<string> Extensiones(FormatoImportacion formato) => formato switch
    {
        FormatoImportacion.Pdf => [".pdf"],
        FormatoImportacion.Word => [".docx"],
        FormatoImportacion.Excel => [".xlsx", ".xlsm"],
        _ => [".jpg", ".jpeg", ".png", ".bmp", ".tif", ".tiff", ".webp"]
    };

    public async Task<TextoExtraido> ExtraerAsync(string ruta, FormatoImportacion formato, CancellationToken ct = default)
    {
        if (!File.Exists(ruta))
            throw new DocumentoNoReconocidoException($"No se encontró el archivo {Path.GetFileName(ruta)}.");

        var extension = Path.GetExtension(ruta).ToLowerInvariant();
        if (formato == FormatoImportacion.Word && extension == ".doc")
            throw new DocumentoNoReconocidoException(
                "El archivo es un Word viejo (.doc). Ábrelo en Word y usa Guardar como → Documento de Word (.docx).");
        if (formato == FormatoImportacion.Excel && extension == ".xls")
            throw new DocumentoNoReconocidoException(
                "El archivo es un Excel viejo (.xls). Ábrelo en Excel y usa Guardar como → Libro de Excel (.xlsx).");
        if (!Extensiones(formato).Contains(extension))
            throw new DocumentoNoReconocidoException(
                $"El archivo {Path.GetFileName(ruta)} no es de tipo {formato}. Elige el botón que corresponde a ese archivo.");

        try
        {
            return formato switch
            {
                FormatoImportacion.Pdf => await LeerPdfAsync(ruta, ct),
                FormatoImportacion.Word => new TextoExtraido(LeerWord(ruta), false),
                FormatoImportacion.Excel => new TextoExtraido(LeerExcelComoTexto(ruta), false),
                _ => await LeerFotoAsync(ruta, ct)
            };
        }
        catch (DocumentoNoReconocidoException)
        {
            throw;
        }
        catch (IOException ex)
        {
            throw new DocumentoNoReconocidoException(
                $"No se pudo abrir {Path.GetFileName(ruta)}: {ex.Message} Si está abierto en otro programa, ciérralo y vuelve a intentar.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new DocumentoNoReconocidoException(
                $"El archivo {Path.GetFileName(ruta)} está dañado o protegido con contraseña, y no se pudo leer. ({ex.Message})");
        }
    }

    // ------------------------------------------------------------------

    private async Task<TextoExtraido> LeerPdfAsync(string ruta, CancellationToken ct)
    {
        var sb = new StringBuilder();
        var imagenes = new List<byte[]>();

        using (var pdf = PdfDocument.Open(ruta))
        {
            foreach (var pagina in pdf.GetPages())
            {
                // ContentOrderTextExtractor respeta los saltos de línea; el texto
                // "plano" de la página los pierde y pega "Capital RD$150,000Porcentaje".
                sb.AppendLine(ContentOrderTextExtractor.GetText(pagina));
                foreach (var imagen in pagina.GetImages())
                {
                    if (imagen.TryGetPng(out var png))
                        imagenes.Add(png);
                    else if (imagen.RawBytes.ToArray() is { Length: > 0 } crudo)
                        imagenes.Add(crudo);
                }
            }
        }

        var texto = sb.ToString();
        if (texto.Count(char.IsLetterOrDigit) >= 40)
            return new TextoExtraido(texto, false);

        // Sin texto: es un PDF escaneado. Sus páginas son imágenes; se leen con OCR.
        if (imagenes.Count == 0)
            throw new DocumentoNoReconocidoException(
                "El PDF no tiene texto ni imágenes que leer. Puede estar vacío o dañado.");
        var principal = new StringBuilder();
        var segunda = new StringBuilder();
        var haySegunda = true;
        foreach (var bytes in imagenes)
        {
            var temporal = Path.Combine(Path.GetTempPath(), $"facontrol-import-{Guid.NewGuid():N}.img");
            try
            {
                await File.WriteAllBytesAsync(temporal, bytes, ct);
                var (texto1, texto2) = await LeerConLectoresAsync(temporal,
                    "El PDF es un documento ESCANEADO (una foto dentro de un PDF) y no se puede leer como texto. ", ct);
                principal.AppendLine(texto1);
                if (texto2 is null)
                    haySegunda = false;
                else
                    segunda.AppendLine(texto2);
            }
            finally
            {
                if (File.Exists(temporal))
                    File.Delete(temporal);
            }
        }
        return new TextoExtraido(principal.ToString(), true, haySegunda ? segunda.ToString() : null);
    }

    private async Task<TextoExtraido> LeerFotoAsync(string ruta, CancellationToken ct)
    {
        var (texto, segunda) = await LeerConLectoresAsync(ruta, string.Empty, ct);
        if (texto.Count(char.IsLetterOrDigit) < 20)
            throw new DocumentoNoReconocidoException(
                "No se pudo leer texto en la foto. Tómala de frente, con buena luz, sin sombras y con el " +
                "papel completo y enfocado. Una captura de pantalla se lee mejor que una foto a la pantalla.");
        return new TextoExtraido(texto, true, segunda);
    }

    /// <summary>
    /// Lee la imagen con el primer lector que funcione y, si hay otro, con ese
    /// también (segunda opinión). Que falle el segundo nunca impide importar:
    /// solo se pierde la comparación.
    /// </summary>
    private async Task<(string Principal, string? Segunda)> LeerConLectoresAsync(string ruta, string contexto, CancellationToken ct)
    {
        // Averiguar si un lector sirve puede cargar su modelo (Tesseract: ~14 MB):
        // fuera del hilo de la pantalla.
        var disponibles = await Task.Run(() => _motores.Where(m => m.MotivoNoDisponible is null).ToList(), ct);
        if (disponibles.Count == 0)
            throw new DocumentoNoReconocidoException(contexto +
                (_motores.Select(m => m.MotivoNoDisponible).FirstOrDefault(m => m is not null)
                 ?? "El reconocimiento de texto no está disponible en esta computadora."));

        string? principal = null;
        var siguiente = 0;
        Exception? ultimoError = null;
        for (; siguiente < disponibles.Count && principal is null; siguiente++)
        {
            try
            {
                principal = await disponibles[siguiente].LeerImagenAsync(ruta, ct);
            }
            catch (Exception ex) when (ex is not DocumentoNoReconocidoException and not OperationCanceledException)
            {
                Log.Warning(ex, "Importación: el lector {Lector} falló; se prueba con el siguiente",
                    disponibles[siguiente].GetType().Name);
                ultimoError = ex;
            }
        }
        if (principal is null)
            throw new DocumentoNoReconocidoException(contexto +
                $"No se pudo leer la imagen con el reconocimiento de texto ({ultimoError?.Message}).");

        if (siguiente >= disponibles.Count)
            return (principal, null);
        try
        {
            return (principal, await disponibles[siguiente].LeerImagenAsync(ruta, ct));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Log.Warning(ex, "Importación: la segunda opinión ({Lector}) no pudo leer la imagen",
                disponibles[siguiente].GetType().Name);
            return (principal, null);
        }
    }

    /// <summary>
    /// Word: párrafos en orden, y cada fila de una tabla como una línea con sus
    /// celdas separadas (así "Nombre | Jose Luis" queda "Nombre  Jose Luis").
    /// </summary>
    internal static string LeerWord(string ruta)
    {
        using var doc = WordprocessingDocument.Open(ruta, false);
        var cuerpo = doc.MainDocumentPart?.Document?.Body
            ?? throw new DocumentoNoReconocidoException("El documento de Word está vacío.");

        var sb = new StringBuilder();
        foreach (var elemento in cuerpo.ChildElements)
        {
            switch (elemento)
            {
                case W.Paragraph p:
                    sb.AppendLine(p.InnerText);
                    break;
                case W.Table t:
                    foreach (var fila in t.Elements<W.TableRow>())
                        sb.AppendLine(string.Join("  ", fila.Elements<W.TableCell>().Select(c => c.InnerText.Trim())));
                    break;
            }
        }
        return sb.ToString();
    }

    /// <summary>
    /// Un Excel que NO es la plantilla: cada fila como una línea de texto. Si la
    /// primera fila tiene encabezados reconocibles (Nombre, Cédula, Capital…),
    /// cada fila de datos se convierte en una ficha "Etiqueta valor" para que el
    /// lector de fichas la entienda.
    /// </summary>
    internal static string LeerExcelComoTexto(string ruta)
    {
        using var libro = new ClosedXML.Excel.XLWorkbook(ruta);
        var sb = new StringBuilder();
        foreach (var hoja in libro.Worksheets)
        {
            var usado = hoja.RangeUsed();
            if (usado is null)
                continue;

            var filas = usado.RowsUsed().ToList();
            var encabezados = filas[0].Cells().Select(c => c.GetFormattedString().Trim()).ToList();
            var reconocidos = encabezados.Count(e => EtiquetaConocida(e));

            if (reconocidos >= 3)
            {
                foreach (var fila in filas.Skip(1))
                {
                    var celdas = fila.Cells().Select(c => c.GetFormattedString().Trim()).ToList();
                    if (celdas.All(string.IsNullOrWhiteSpace))
                        continue;
                    for (var i = 0; i < encabezados.Count && i < celdas.Count; i++)
                        if (!string.IsNullOrWhiteSpace(encabezados[i]))
                            sb.AppendLine($"{encabezados[i]} {celdas[i]}");
                    sb.AppendLine();
                }
            }
            else
            {
                foreach (var fila in filas)
                    sb.AppendLine(string.Join("  ", fila.Cells().Select(c => c.GetFormattedString().Trim())
                        .Where(t => t.Length > 0)));
            }
        }
        return sb.ToString();
    }

    private static readonly string[] EtiquetasExcel =
        ["nombre", "cedula", "capital", "porcentaje", "tasa", "cuotas", "telefono", "celular", "residencia", "direccion", "garantia", "interes", "primer pago", "fecha"];

    private static bool EtiquetaConocida(string encabezado)
    {
        var e = LectorDocumentos.QuitarAcentos(encabezado).ToLowerInvariant();
        return EtiquetasExcel.Any(x => e.StartsWith(x, StringComparison.Ordinal));
    }
}
