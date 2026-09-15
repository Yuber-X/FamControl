using System.IO;
using System.Text;
using FAControl.Services.Importacion;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage;
using Windows.Storage.Streams;

namespace FAControl.App;

/// <summary>
/// El reconocimiento de texto que YA TRAE Windows 10/11 (Windows.Media.Ocr).
///
/// Desde la 2.6.0 es la SEGUNDA OPINIÓN: el principal es Tesseract
/// (MotorOcrTesseract), porque este leía "RD$1,000,000.00" como "RD$I" en la
/// tabla que probó el cliente. Sigue siendo útil: falla distinto que Tesseract,
/// y si los dos leen el mismo número la confianza es mucho mayor. Si Tesseract
/// no arranca en una PC, este pasa a ser el principal. Ningún OCR garantiza
/// números exactos, por eso el validador obliga a confirmar TODO número leído así.
///
/// Vive en la App y no en Services: necesita el target de Windows 10.
/// </summary>
public sealed class MotorOcrWindows : IMotorOcr
{
    private readonly Lazy<(OcrEngine? Motor, string? Motivo)> _motor = new(Crear);

    public string? MotivoNoDisponible => _motor.Value.Motivo;

    private static (OcrEngine?, string?) Crear()
    {
        try
        {
            // Español primero; si no está instalado, no se usa otro idioma: un
            // motor en inglés lee "Cédula" como basura y confunde más números.
            var espanol = OcrEngine.AvailableRecognizerLanguages
                .FirstOrDefault(l => l.LanguageTag.StartsWith("es", StringComparison.OrdinalIgnoreCase));
            if (espanol is null)
                return (null,
                    "Esta computadora no tiene instalado el reconocimiento de texto en español. Para " +
                    "agregarlo: Configuración de Windows → Hora e idioma → Idioma y región → Español → " +
                    "Opciones de idioma → Reconocimiento óptico de caracteres → Descargar. Mientras " +
                    "tanto, usa un PDF, un Word o la plantilla de Excel.");

            var motor = OcrEngine.TryCreateFromLanguage(new Language(espanol.LanguageTag));
            return motor is null
                ? (null, "No se pudo iniciar el reconocimiento de texto de Windows.")
                : (motor, null);
        }
        catch (Exception ex)
        {
            return (null, $"El reconocimiento de texto de Windows no está disponible en esta computadora ({ex.Message}).");
        }
    }

    public async Task<string> LeerImagenAsync(string ruta, CancellationToken ct = default)
    {
        var (motor, motivo) = _motor.Value;
        if (motor is null)
            throw new DocumentoNoReconocidoException(motivo ?? "El reconocimiento de texto no está disponible.");

        StorageFile archivo;
        try
        {
            archivo = await StorageFile.GetFileFromPathAsync(Path.GetFullPath(ruta));
        }
        catch (Exception ex)
        {
            throw new DocumentoNoReconocidoException($"No se pudo abrir la imagen: {ex.Message}");
        }

        using var flujo = await archivo.OpenAsync(FileAccessMode.Read);
        BitmapDecoder decodificador;
        try
        {
            decodificador = await BitmapDecoder.CreateAsync(flujo);
        }
        catch (Exception)
        {
            throw new DocumentoNoReconocidoException(
                "El archivo no es una imagen que se pueda abrir (formatos: JPG, PNG, BMP, TIFF).");
        }

        // Las fotos chicas se leen mal: se agrandan hasta ~2000 px de ancho (la
        // letra de una tabla de WhatsApp mide pocos píxeles). Nunca se pasa del
        // máximo que acepta el motor.
        var ancho = decodificador.PixelWidth;
        var alto = decodificador.PixelHeight;
        var escala = Math.Min(Math.Max(1.0, 2000.0 / Math.Max(1, ancho)), 3.0);
        var maximo = OcrEngine.MaxImageDimension;
        escala = Math.Min(escala, Math.Min((double)maximo / ancho, (double)maximo / alto));

        var transformacion = new BitmapTransform
        {
            ScaledWidth = (uint)Math.Round(ancho * escala),
            ScaledHeight = (uint)Math.Round(alto * escala),
            InterpolationMode = BitmapInterpolationMode.Fant
        };

        using var imagen = await decodificador.GetSoftwareBitmapAsync(
            BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, transformacion,
            ExifOrientationMode.RespectExifOrientation, ColorManagementMode.DoNotColorManage);

        ct.ThrowIfCancellationRequested();
        var resultado = await motor.RecognizeAsync(imagen);

        var sb = new StringBuilder();
        foreach (var linea in resultado.Lines)
            sb.AppendLine(linea.Text);
        return sb.ToString();
    }
}
