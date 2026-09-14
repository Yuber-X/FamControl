using FluentAssertions;
using FAControl.Models;
using FAControl.Services.Importacion;

namespace FAControl.Services.Tests;

/// <summary>
/// Lo que el OCR de Windows leyó de verdad de las fotos del cliente
/// (2026-09-14). Son los textos tal cual: con las letras cortadas por el globo
/// de WhatsApp y el "$1" convertido en "SI".
/// </summary>
public class ImportacionOcrTests
{
    private const string FotoTabla = """
        bla de Amortización
        1/2
        nto del préstamo: RDSI 50,000
        terés: 5% mensual
        Plazo: 18 meses 6 meses de interés fio 12 meses amortizando ca ital
        Mes
        """;

    [Fact]
    public void La_tabla_se_reconoce_aunque_la_foto_corte_las_primeras_letras_y_el_uno_se_lea_SI()
    {
        var r = LectorDocumentos.Leer(FotoTabla, desdeOcr: true, "tabla.jpeg");

        r.Tipo.Should().Be(TipoDocumentoImportado.TablaAmortizacion);
        var p = r.Fichas.Single().Prestamos.Single();
        p.Capital.Should().Be(150_000m, "\"RDSI 50,000\" es RD$150,000: sin corregir se leía 50,000");
        p.TasaMensual.Should().Be(5m);
        p.Cuotas.Should().Be(18);
        p.Metodo.Should().Be(MetodoAmortizacion.CapitalDiferido, "\"interés fio\" es \"interés fijo\"");
        p.CuotaInicioCapital.Should().Be(7);

        p.AvisosDeLectura.Should().ContainSingle(h => h.Campo == CamposImportacion.Capital)
            .Which.Mensaje.Should().Contain("RDSI 50,000", "el aviso muestra lo que decía la foto para compararlo");
    }

    [Fact]
    public void Las_correcciones_de_ocr_solo_se_hacen_si_el_texto_viene_de_una_foto()
    {
        var r = LectorDocumentos.Leer(FotoTabla, desdeOcr: false, "tabla.pdf");
        r.Fichas.Single().Prestamos.Single().Capital.Should().Be(50_000m,
            "un PDF o un Word no tienen confusiones de OCR: se lee exactamente lo que dice");
    }

    [Theory]
    [InlineData("Capital RDS 1,0oo.oo", "Capital RD$1,000.00")]
    [InlineData("Total RD$I 250,000", "Total RD$1 250,000")]
    [InlineData("Interés 2O,000", "Interés 20,000")]
    [InlineData("Nombre Olga Lopez", "Nombre Olga Lopez")]
    public void Confusiones_tipicas_del_ocr(string leido, string esperado)
    {
        var correcciones = new List<string>();
        LectorDocumentos.CorregirOcr(leido, correcciones).Should().Be(esperado);
        correcciones.Should().HaveCount(leido == esperado ? 0 : 1, "cada corrección queda anotada");
    }
}
