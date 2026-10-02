using FluentAssertions;
using FAControl.Models;
using FAControl.Services;

namespace FAControl.Services.Tests;

/// <summary>
/// El reclamo del cliente del 2026-10-01, con el recibo R-000077 del préstamo
/// P-0004 (francés sobre saldo) en la mano:
///
///   "hay que arreglar esa parte de que exoneré interés que no debería
///    hacerlo, solo debería abonar a capital sin exonerar intereses"
///
/// Ese recibo decía "Interés exonerado: RD$ 3,901.40" sobre un cobro de 18,000:
/// el abono había pagado el capital de las cuotas 2 y 3 y les había perdonado
/// el interés. Plata que el negocio regalaba sin querer.
///
/// Regla nueva (Yuber, 2026-10-02): se cobra la cuota que toca —y queda
/// pagada—, el abono baja el capital, y lo que falta se recalcula sobre el
/// saldo nuevo. El plazo NO cambia y nadie exonera nada.
/// </summary>
public class AbonoSinExonerarInteresTests
{
    private static readonly DateOnly PrimerPago = new(2026, 2, 1);
    private const decimal Capital = 300_000m;
    private const decimal Tasa = 2m;        // 2% mensual
    private const int Plazo = 12;

    private static List<Cuota> Tabla(MetodoAmortizacion metodo)
    {
        var calculadas = new AmortizacionService().Calcular(new ParametrosAmortizacion(
            Capital, Tasa, Plazo, Modalidad.Mensual, metodo, PrimerPago));
        return [.. calculadas.Select(c => new Cuota
        {
            Id = c.NumeroCuota, NumeroCuota = c.NumeroCuota, FechaVencimiento = c.FechaVencimiento,
            Capital = c.Capital, Interes = c.Interes, MontoTotal = c.MontoTotal,
            SaldoDespues = c.SaldoDespues, Estado = EstadoCuota.Pendiente
        })];
    }

    /// <summary>Hace lo que hace PagoService: aplica el cobro y reprograma.</summary>
    private static (DistribucionAbierta Distribucion, List<Cuota> Tabla) Cobrar(
        MetodoAmortizacion metodo, decimal montoBase, decimal abono)
    {
        var tabla = Tabla(metodo);
        var distribucion = ReprogramacionAbierta.DistribuirConAbono(montoBase, abono, tabla, PrimerPago);

        foreach (var a in distribucion.Aplicaciones)
        {
            a.Cuota.MontoPagado += a.MontoAplicado;
            a.Cuota.CapitalPagado += a.CapitalAplicado;
            if (a.QuedaPagada)
                a.Cuota.Estado = EstadoCuota.Pagada;
        }

        foreach (var r in ReprogramacionAbierta.Reprogramar(
                     metodo, Capital, Tasa, Plazo, Modalidad.Mensual, null, tabla, distribucion))
        {
            r.Cuota.Capital = r.Capital;
            r.Cuota.Interes = r.Interes;
            r.Cuota.MontoTotal = r.MontoTotal;
            r.Cuota.SaldoDespues = r.SaldoDespues;
            r.Cuota.Estado = r.Estado;
        }

        return (distribucion, tabla);
    }

    [Theory]
    [InlineData(MetodoAmortizacion.Frances)]
    [InlineData(MetodoAmortizacion.CuotaFija)]
    [InlineData(MetodoAmortizacion.SoloInteres)]
    [InlineData(MetodoAmortizacion.CapitalDiferido)]
    public void Ningun_metodo_exonera_interes_al_abonar(MetodoAmortizacion metodo)
    {
        var tabla = Tabla(metodo);
        var (distribucion, _) = Cobrar(metodo, tabla[0].MontoTotal, 20_000m);

        distribucion.Aplicaciones.Should().OnlyContain(a => a.InteresExonerado == 0m,
            "el abono baja el capital; no perdona interés (cliente 2026-10-01)");
    }

    [Theory]
    [InlineData(MetodoAmortizacion.Frances)]
    [InlineData(MetodoAmortizacion.CuotaFija)]
    [InlineData(MetodoAmortizacion.CapitalDiferido)]
    public void El_abono_no_adelanta_cuotas(MetodoAmortizacion metodo)
    {
        var (distribucion, tabla) = Cobrar(metodo, Tabla(metodo)[0].MontoTotal, 20_000m);

        distribucion.CuotaDelAbono.NumeroCuota.Should().Be(1, "el abono se cobra en la cuota del mes");
        tabla[0].Estado.Should().Be(EstadoCuota.Pagada);
        tabla.Skip(1).Should().OnlyContain(c => c.Estado == EstadoCuota.Pendiente,
            "ninguna cuota futura se da por pagada con el abono");
    }

    [Theory]
    [InlineData(MetodoAmortizacion.Frances)]
    [InlineData(MetodoAmortizacion.CuotaFija)]
    [InlineData(MetodoAmortizacion.CapitalDiferido)]
    public void El_plazo_no_cambia_y_el_capital_cuadra(MetodoAmortizacion metodo)
    {
        var (_, tabla) = Cobrar(metodo, Tabla(metodo)[0].MontoTotal, 20_000m);

        tabla.Should().HaveCount(Plazo, "el préstamo no se acorta: baja lo que se paga por mes");
        tabla.Should().NotContain(c => c.Estado == EstadoCuota.Cancelada);

        // Nada se crea ni se pierde: el capital de la tabla sigue siendo el prestado.
        tabla.Sum(c => c.Capital).Should().BeApproximately(Capital, 0.05m);
    }

    /// <summary>
    /// Lo que de verdad pedía el cliente para el francés: la cuota se vuelve a
    /// NIVELAR sobre el saldo rebajado. Paga menos por mes, no menos meses.
    /// </summary>
    [Fact]
    public void En_frances_la_cuota_baja_pareja_despues_del_abono()
    {
        var original = Tabla(MetodoAmortizacion.Frances);
        var cuotaOriginal = original[1].MontoTotal;

        var (_, tabla) = Cobrar(MetodoAmortizacion.Frances, original[0].MontoTotal, 20_000m);

        var reprogramadas = tabla.Skip(1).ToList();
        reprogramadas.Should().OnlyContain(c => c.MontoTotal < cuotaOriginal,
            "con menos capital, la cuota francesa baja");

        // Pareja: todas iguales salvo la última, que cierra el saldo exacto.
        var parejas = reprogramadas.Take(reprogramadas.Count - 1).Select(c => c.MontoTotal).Distinct();
        parejas.Should().HaveCount(1, "la cuota francesa es constante: esa es su definición");
    }

    /// <summary>
    /// Y en cuota fija NO baja: el interés simple dominicano se pactó sobre el
    /// capital original y no depende del saldo. Bajarlo sería regalar interés
    /// por la puerta de atrás.
    /// </summary>
    [Fact]
    public void En_cuota_fija_el_interes_pactado_se_respeta()
    {
        var original = Tabla(MetodoAmortizacion.CuotaFija);
        var interesPactado = original[1].Interes;

        var (_, tabla) = Cobrar(MetodoAmortizacion.CuotaFija, original[0].MontoTotal, 20_000m);

        tabla.Skip(1).Should().OnlyContain(c => c.Interes == interesPactado);
    }
}
