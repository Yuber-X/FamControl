using FluentAssertions;
using FAControl.Models;
using FAControl.Services;

namespace FAControl.Services.Tests;

/// <summary>
/// Duda del cliente (2026-09-14): "en los métodos normales, cuando se paga la
/// cuota y se agregan abonos suficientes para pagar la siguiente, en Estado
/// debe salir Pagada".
///
/// Salía MAL. El abono paga el capital de la siguiente y le exonera el interés,
/// así que la cuota queda 'pagada' en la base con menos cobrado que su total.
/// El semáforo miraba solo los montos y la mostraba "Al día", y al llegar su
/// fecha "Vencida" o "En mora". Y el saldo del préstamo seguía contando ese
/// interés exonerado como deuda.
/// </summary>
public class CuotaPagadaConAbonoTests
{
    private static readonly DateOnly PrimerPago = new(2026, 1, 10);

    private static List<Cuota> Tabla()
    {
        var calculadas = new AmortizacionService().Calcular(new ParametrosAmortizacion(
            12_000m, 5m, 12, Modalidad.Mensual, MetodoAmortizacion.CuotaFija, PrimerPago));
        return [.. calculadas.Select(c => new Cuota
        {
            Id = c.NumeroCuota, NumeroCuota = c.NumeroCuota, FechaVencimiento = c.FechaVencimiento,
            Capital = c.Capital, Interes = c.Interes, MontoTotal = c.MontoTotal,
            SaldoDespues = c.SaldoDespues, Estado = EstadoCuota.Pendiente
        })];
    }

    private static void Aplicar(IEnumerable<AplicacionPago> aplicaciones)
    {
        foreach (var a in aplicaciones)
        {
            a.Cuota.MontoPagado += a.MontoAplicado;
            a.Cuota.CapitalPagado += a.CapitalAplicado;
            if (a.QuedaPagada)
                a.Cuota.Estado = EstadoCuota.Pagada;
        }
    }

    [Fact]
    public void La_cuota_que_paga_el_abono_sale_Pagada_aunque_ya_haya_pasado_su_fecha()
    {
        var tabla = Tabla();
        // Cuota fija: 1,000 de capital + 600 de interés = 1,600 cada una.
        // El cliente paga la 1 y abona el capital completo de la 2.
        Aplicar(PagoService.DistribuirConAbono(tabla[0].MontoTotal, tabla[1].Capital, tabla, PrimerPago));

        tabla[1].Estado.Should().Be(EstadoCuota.Pagada);
        tabla[1].MontoPagado.Should().BeLessThan(tabla[1].MontoTotal, "su interés se exoneró");

        // Mucho después de su vencimiento, tiene que seguir diciendo Pagada
        var dentroDeUnAnio = tabla[1].FechaVencimiento.AddYears(1);
        CuotaEstadoCalculator.Calcular(tabla[1], dentroDeUnAnio).Should().Be(SemaforoCuota.Pagada,
            "una cuota pagada no puede figurar como morosa");
        tabla[1].SaldoPorCobrar.Should().Be(0m, "el interés exonerado no es deuda");
    }

    [Fact]
    public void Un_abono_que_no_alcanza_para_la_siguiente_la_deja_abierta()
    {
        var tabla = Tabla();
        Aplicar(PagoService.DistribuirConAbono(tabla[0].MontoTotal, 400m, tabla, PrimerPago));

        tabla[1].Estado.Should().Be(EstadoCuota.Pendiente, "le faltan 600 de capital");
        CuotaEstadoCalculator.Calcular(tabla[1], tabla[1].FechaVencimiento.AddDays(20))
            .Should().Be(SemaforoCuota.EnMora);
        tabla[1].SaldoPorCobrar.Should().Be(tabla[1].MontoTotal - 400m);
        tabla[1].CapitalPagado.Should().Be(400m, "la columna Abonado muestra lo que fue a capital");
    }

    [Fact]
    public void Un_prestamo_liquidado_no_debe_nada()
    {
        var tabla = Tabla();
        Aplicar(PagoService.DistribuirLiquidacion(tabla, PrimerPago));

        tabla.Should().OnlyContain(c => c.Estado == EstadoCuota.Pagada);
        tabla.Sum(c => c.MontoTotal - c.MontoPagado).Should().BeGreaterThan(0m,
            "la resta vieja contaba el interés exonerado de las cuotas futuras");
        tabla.Sum(c => c.SaldoPorCobrar).Should().Be(0m);
    }

    [Fact]
    public void Pagada_en_la_base_manda_sobre_los_montos()
    {
        CuotaEstadoCalculator.Calcular(new DateOnly(2026, 1, 1), 1_600m, 1_000m,
                EstadoCuota.Pagada, new DateOnly(2026, 6, 1))
            .Should().Be(SemaforoCuota.Pagada);
    }
}
