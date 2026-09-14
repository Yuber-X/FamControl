using FluentAssertions;
using FAControl.Services.Importacion;

namespace FAControl.Services.Tests;

/// <summary>
/// Cada caso sale de un papel REAL del cliente (cartera del 29-07-2026, pagaré,
/// acta notarial). La regla que se prueba: lo limpio se lee limpio, y lo
/// ambiguo se lee con la duda escrita — nunca se corrige en silencio.
/// </summary>
public class ImportacionLectorValoresTests
{
    [Theory]
    [InlineData("RD$150,000.00", 150_000)]
    [InlineData("RD$ 1,100,000.00", 1_100_000)]
    [InlineData("RD 1,800", 1_800)]
    [InlineData("$R.D 350000.00", 350_000)]
    [InlineData("10499.79", 10_499.79)]
    [InlineData("RD$  0", 0)]
    public void Montos_limpios_se_leen_sin_duda(string texto, double esperado)
    {
        var l = LectorValores.Monto(texto);
        l.Should().NotBeNull();
        l!.Value.Valor.Should().Be((decimal)esperado);
        l.Value.Duda.Should().BeNull();
    }

    [Theory]
    [InlineData("RD$ 1,00,000.00", 100_000)]   // Richard: ¿100 mil o un millón? lo decide una persona
    [InlineData("RD$16,5000", 165_000)]        // Dionicio: 16,500 con un cero de más
    [InlineData("(18,117,00)", 18_117.00)]     // acta: coma donde va el punto
    [InlineData("10,0000", 100_000)]
    [InlineData("1.500.000", 1_500_000)]
    public void Montos_ambiguos_se_leen_con_duda(string texto, double esperado)
    {
        var l = LectorValores.Monto(texto);
        l.Should().NotBeNull();
        l!.Value.Valor.Should().Be((decimal)esperado);
        l.Value.Duda.Should().NotBeNullOrWhiteSpace("un número dudoso nunca entra callado");
    }

    [Fact]
    public void Sin_cifras_no_hay_monto()
    {
        LectorValores.Monto("RD$ abierto").Should().BeNull();
        LectorValores.Monto("").Should().BeNull();
    }

    [Theory]
    [InlineData("3% mensual", 3)]
    [InlineData("1.5% mensual", 1.5)]
    [InlineData("un Cinco (05%) de interés mensual", 5)]
    [InlineData("2,5%", 2.5)]
    public void Porcentajes(string texto, double esperado) =>
        LectorValores.Porcentaje(texto)!.Value.Valor.Should().Be((decimal)esperado);

    [Fact]
    public void Una_tasa_anual_pide_confirmacion() =>
        LectorValores.Porcentaje("24% anual")!.Value.Duda.Should().Contain("ANUAL");

    [Theory]
    [InlineData("2 de junio de 2026", 2026, 6, 2)]
    [InlineData("25 de mayo  2026", 2026, 5, 25)]
    [InlineData("16 Abril  2026", 2026, 4, 16)]
    [InlineData("24 diciembre   2025", 2025, 12, 24)]
    [InlineData("7/7/26", 2026, 7, 7)]
    [InlineData("05-08-2025", 2025, 8, 5)]
    [InlineData("iniciando los pagos en fecha Tres (3) del mes de Mayo del año 2026", 2026, 5, 3)]
    public void Fechas(string texto, int anio, int mes, int dia)
    {
        var f = LectorValores.Fecha(texto);
        f.Should().NotBeNull();
        f!.Value.Valor.Should().Be(new DateOnly(anio, mes, dia));
    }

    [Fact]
    public void Un_monto_despues_de_la_fecha_no_se_toma_como_anio()
    {
        // Papel real: "Primer pago 14 de mayo 10,000 pago junio y julio" se leía 14/05/2010
        var f = LectorValores.Fecha("14 de mayo 10,000 pago junio y julio", anioSiFalta: 2026);
        f!.Value.Valor.Should().Be(new DateOnly(2026, 5, 14));
        f.Value.Duda.Should().Contain("año");
    }

    [Fact]
    public void Una_fecha_sin_anio_usa_el_sugerido_y_lo_avisa()
    {
        var f = LectorValores.Fecha("19 febrero", anioSiFalta: 2026);
        f!.Value.Valor.Should().Be(new DateOnly(2026, 2, 19));
        f.Value.Duda.Should().Contain("año");
    }

    [Theory]
    [InlineData("18 de cada mes", 18)]
    [InlineData("Pagara los dias 30 de cada mes", 30)]
    [InlineData("1 primero de cada mes", 1)]
    public void Dia_de_pago(string texto, int dia) => LectorValores.DiaDePago(texto).Should().Be(dia);

    [Fact]
    public void Cedula_con_digito_verificador_bueno_y_malo()
    {
        // 001-0000001-? : se calcula el verificador correcto y se prueba uno malo
        var base10 = "0010000001";
        var bueno = Enumerable.Range(0, 10).Select(d => base10 + d)
            .First(LectorValores.DigitoVerificadorValido);
        var malo = base10 + ((bueno[10] - '0' + 1) % 10);

        LectorValores.Cedula(bueno)!.Value.Duda.Should().BeNull();
        LectorValores.Cedula(bueno)!.Value.Valor.Should().Be($"{bueno[..3]}-{bueno[3..10]}-{bueno[10]}");
        LectorValores.Cedula(malo)!.Value.Duda.Should().Contain("verificador");
        LectorValores.Cedula("40220134460")!.Value.Valor.Should().Be("402-2013446-0");
    }

    [Fact]
    public void Un_documento_que_no_es_cedula_se_avisa() =>
        LectorValores.Cedula("PAS-12345")!.Value.Duda.Should().Contain("11 dígitos");

    [Theory]
    [InlineData("809-494-4144", "809-494-4144")]
    [InlineData("8298564602", "829-856-4602")]
    [InlineData("+1 849 917 7310", "849-917-7310")]
    public void Telefonos_dominicanos(string texto, string esperado)
    {
        var t = LectorValores.Telefono(texto)!.Value;
        t.Valor.Should().Be(esperado);
        t.Duda.Should().BeNull();
    }

    [Fact]
    public void El_telefono_raro_del_papel_se_avisa() =>
        LectorValores.Telefono("1649-342-6206")!.Value.Duda.Should().NotBeNull();

    [Fact]
    public void Proximo_dia_de_pago()
    {
        // Préstamo del 3 de julio, paga los 30: el primero es el 30 de julio
        LectorValores.ProximoDia(new DateOnly(2026, 7, 3), 30).Should().Be(new DateOnly(2026, 7, 30));
        // Préstamo del 2 de junio, paga los 2: el primero es el 2 de julio
        LectorValores.ProximoDia(new DateOnly(2026, 6, 2), 2).Should().Be(new DateOnly(2026, 7, 2));
        // Día 30 en febrero: el último del mes
        LectorValores.ProximoDia(new DateOnly(2026, 1, 30), 30).Should().Be(new DateOnly(2026, 2, 28));
    }
}
