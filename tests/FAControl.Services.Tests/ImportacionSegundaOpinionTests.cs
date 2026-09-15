using FAControl.Models;
using FAControl.Services.Importacion;
using FluentAssertions;

namespace FAControl.Services.Tests;

/// <summary>
/// Dos lectores de texto sobre la misma foto (2026-09-14). Datos inventados.
/// </summary>
public class ImportacionSegundaOpinionTests
{
    // Lo que lee bien el lector principal
    private const string LecturaPrincipal = """
        TABLA DE AMORTIZACIÓN
        Monto del préstamo: RD$640,000.00
        Interés: 4% mensual
        Plazo: 10 meses (3 meses de interés fijo)
        """;

    // El mismo papel leído por el segundo: el monto sale roto ("RD$I")
    private const string LecturaConMontoRoto = """
        TABLA DE AMORTIZACIÓN
        Monto del préstamo: RD$I
        Interés: 4% mensual
        Plazo: 10 meses (3 meses de interés fijo)
        """;

    private const string LecturaConTasaDistinta = """
        TABLA DE AMORTIZACIÓN
        Monto del préstamo: RD$640,000.00
        Interés: 9% mensual
        Plazo: 10 meses (3 meses de interés fijo)
        """;

    private static ResultadoImportacion Leer(string texto) => LectorDocumentos.Leer(texto, true, "foto.jpg");

    private static IEnumerable<Hallazgo> Avisos(ResultadoImportacion r, string campo) =>
        r.Fichas[0].Prestamos[0].AvisosDeLectura.Where(h => h.Campo == campo);

    [Fact]
    public void Si_los_dos_leen_lo_mismo_se_dice_sin_quitar_la_confirmacion()
    {
        var r = SegundaOpinionOcr.Aplicar(Leer(LecturaPrincipal), Leer(LecturaPrincipal));

        Avisos(r, CamposImportacion.Tasa).Should().Contain(h => h.Mensaje.Contains("leyeron lo mismo") && !h.Bloquea);
        r.AvisoLectura.Should().Contain("coincidieron");
        // La confirmación de la foto la sigue exigiendo el validador
        ValidadorImportacion.ValidarPrestamo(r.Fichas[0].Prestamos[0], true, new HashSet<string>())
            .Should().Contain(h => h.Campo == CamposImportacion.Tasa && h.Bloquea);
    }

    [Fact]
    public void Si_no_coinciden_se_deja_el_principal_y_se_muestra_lo_que_leyo_cada_uno()
    {
        var r = SegundaOpinionOcr.Aplicar(Leer(LecturaPrincipal), Leer(LecturaConTasaDistinta));

        r.Fichas[0].Prestamos[0].TasaMensual.Should().Be(4m);
        Avisos(r, CamposImportacion.Tasa).Should().Contain(h =>
            h.Bloquea && h.Mensaje.Contains("NO coinciden") && h.Mensaje.Contains("4%") && h.Mensaje.Contains("9%"));
        r.AvisoLectura.Should().Contain("NO coincidieron en 1");
    }

    [Fact]
    public void Si_solo_el_segundo_encontro_el_monto_se_usa_con_aviso()
    {
        var r = SegundaOpinionOcr.Aplicar(Leer(LecturaConMontoRoto), Leer(LecturaPrincipal));

        r.Fichas[0].Prestamos[0].Capital.Should().Be(640_000m);
        Avisos(r, CamposImportacion.Capital).Should().Contain(h => h.Bloquea && h.Mensaje.Contains("solo lo encontró uno"));
    }

    [Fact]
    public void La_tabla_acepta_la_etiqueta_Prestamo_sin_del()
    {
        const string texto = """
            TABLA DE AMORTIZACIÓN
            Préstamo: RD$85,000.00
            Tasa: 3% mensual
            Plazo: 6 meses
            """;

        var p = LectorDocumentos.Leer(texto, false, "tabla.pdf").Fichas[0].Prestamos[0];
        p.Capital.Should().Be(85_000m);
        p.TasaMensual.Should().Be(3m);
        p.Cuotas.Should().Be(6);
    }
}
