using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FAControl.Services.Importacion;
using Serilog;
using Tesseract;

namespace FAControl.App;

/// <summary>
/// Lector de texto PRINCIPAL para las fotos de Importar préstamos: Tesseract 5
/// (Apache 2.0) con el modelo "best" de español, que va dentro del instalador.
///
/// POR QUÉ SE AGREGÓ (2026-09-14). El cliente probó con la foto de una tabla
/// de amortización y el capital quedó vacío: el OCR de Windows lee
/// "RD$1,000,000.00" como "RD$I" con cualquier escala, recorte o contraste. Con
/// la misma foto Tesseract leyó el monto, la tasa y el plazo exactos. El de
/// Windows se sigue usando como SEGUNDA OPINIÓN (ver SegundaOpinionOcr).
///
/// Necesita el runtime de Visual C++ 2015-2022 (x64). El instalador lo instala
/// si falta; si igual no arranca, <see cref="MotivoNoDisponible"/> lo explica
/// y la importación sigue con el lector de Windows.
/// </summary>
public sealed class MotorOcrTesseract : IMotorOcr, IDisposable
{
    private readonly Lazy<(TesseractEngine? Motor, string? Motivo)> _motor = new(Crear);

    // TesseractEngine no se puede usar desde dos hilos a la vez
    private readonly SemaphoreSlim _turno = new(1, 1);

    public string? MotivoNoDisponible => _motor.Value.Motivo;

    private static (TesseractEngine?, string?) Crear()
    {
        var carpeta = Path.Combine(AppContext.BaseDirectory, "tessdata");
        if (!File.Exists(Path.Combine(carpeta, "spa.traineddata")))
            return (null, "Falta el archivo del idioma español del lector de texto (tessdata\\spa.traineddata). Reinstala FAControl.");
        try
        {
            // LstmOnly: el motor de red neuronal, el único que trae el modelo "best"
            return (new TesseractEngine(carpeta, "spa", EngineMode.LstmOnly), null);
        }
        catch (Exception ex)
        {
            // Lo típico: falta el runtime de Visual C++ y no cargan las DLL nativas
            Log.Warning(ex, "OCR: Tesseract no pudo arrancar");
            return (null, "El lector de texto principal no pudo arrancar en esta computadora " +
                          "(puede faltar el \"Microsoft Visual C++ Redistributable x64\").");
        }
    }

    public async Task<string> LeerImagenAsync(string ruta, CancellationToken ct = default)
    {
        var (motor, motivo) = _motor.Value;
        if (motor is null)
            throw new InvalidOperationException(motivo);

        var png = await Task.Run(() => Preparar(ruta), ct);

        await _turno.WaitAsync(ct);
        try
        {
            return await Task.Run(() =>
            {
                using var imagen = Pix.LoadFromMemory(png);
                using var pagina = motor.Process(imagen, PageSegMode.Auto);
                var texto = pagina.GetText();
                Log.Information("OCR Tesseract: {Archivo}, confianza media {Confianza:P0}",
                    Path.GetFileName(ruta), pagina.GetMeanConfidence());
                return texto;
            }, ct);
        }
        finally
        {
            _turno.Release();
        }
    }

    /// <summary>
    /// Abre la imagen con el decodificador de Windows (así entran también WEBP
    /// y las fotos del teléfono giradas por EXIF), la endereza, la agranda
    /// hasta ~2400 px de ancho y la entrega como PNG. La letra de una tabla
    /// mandada por WhatsApp mide pocos píxeles: agrandada 3 veces se lee entera.
    /// </summary>
    private static byte[] Preparar(string ruta)
    {
        BitmapFrame cuadro;
        try
        {
            using var archivo = File.OpenRead(ruta);
            cuadro = BitmapDecoder.Create(archivo, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
        }
        catch (Exception ex) when (ex is NotSupportedException or FileFormatException or ArgumentException)
        {
            throw new DocumentoNoReconocidoException(
                "El archivo no es una imagen que se pueda abrir (formatos: JPG, PNG, BMP, TIFF, WEBP).");
        }

        BitmapSource imagen = cuadro;
        var giro = Orientacion(cuadro) switch
        {
            3 => 180,
            6 => 90,
            8 => 270,
            _ => 0
        };
        if (giro != 0)
            imagen = new TransformedBitmap(imagen, new RotateTransform(giro));

        var escala = Math.Clamp(2400.0 / Math.Max(1, imagen.PixelWidth), 1.0, 4.0);
        if (escala > 1.01)
        {
            var escalada = new TransformedBitmap(imagen, new ScaleTransform(escala, escala));
            // Fant da bordes de letra más limpios que el vecino más cercano
            RenderOptions.SetBitmapScalingMode(escalada, BitmapScalingMode.Fant);
            imagen = escalada;
        }

        var codificador = new PngBitmapEncoder();
        codificador.Frames.Add(BitmapFrame.Create(imagen));
        using var memoria = new MemoryStream();
        codificador.Save(memoria);
        return memoria.ToArray();
    }

    private static int Orientacion(BitmapFrame cuadro)
    {
        try
        {
            return cuadro.Metadata is BitmapMetadata m && m.GetQuery("/app1/ifd/{ushort=274}") is ushort o ? o : 1;
        }
        catch (Exception)
        {
            return 1;   // sin EXIF (PNG, capturas): ya viene derecha
        }
    }

    public void Dispose()
    {
        if (_motor.IsValueCreated)
            _motor.Value.Motor?.Dispose();
        _turno.Dispose();
    }
}
