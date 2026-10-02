using FluentAssertions;
using FAControl.Models;
using FAControl.Services;

namespace FAControl.Services.Tests;

/// <summary>
/// Qué pasa con las cuotas cuando se cobra la cuota del mes Y se abona a
/// capital, en un método de tabla cerrada.
///
/// ⚠ ESTA REGLA REEMPLAZA LA DEL 2026-09-14. Entonces el cliente preguntó: "en
/// los métodos normales, cuando se paga la cuota y se agregan abonos
/// suficientes para pagar la siguiente, en Estado debe salir Pagada", y así se
/// hizo: el abono pagaba el capital de la cuota siguiente y le EXONERABA el
/// interés.
///
/// El 2026-10-01 el mismo cliente reclamó exactamente eso, con el recibo
/// R-000077 del préstamo P-0004 en la mano: "hay que arreglar esa parte de que
/// exoneré interés que no debería hacerlo, solo debería abonar a capital sin
/// exonerar intereses". El recibo decía "Interés exonerado: RD$ 3,901.40".
///
/// Regla nueva (Yuber, 2026-10-02): el abono NO adelanta cuotas. Se cobra la
/// cuota que toca —y esa queda pagada—, el abono baja el capital, y las cuotas
/// que siguen se reescriben sobre el saldo nuevo. Nadie exonera nada.
/// </summary>
public class CuotaPagadaConAbonoTests
{
    private static readonly DateOnly PrimerPago = new(2026, 1, 10);
    private const decimal Capital = 12_000m;
    private const decimal Tasa = 5m;
    private const int Plazo = 12;

    private static List<Cuota> Tabla()
    {
        var calculadas = new AmortizacionService().Calcular(new ParametrosAmortizacion(
            Capital, Tasa, Plazo, Modalidad.Mensual, MetodoAmortizacion.CuotaFija, PrimerPago));
        return [.. calculadas.Select(c => new Cuota
        {
            Id = c.NumeroCuota, NumeroCuota = c.NumeroCuota, FechaVencimiento = c.FechaVencimiento,
            Capital = c.Capital, Interes = c.Interes, MontoTotal = c.MontoTotal,
            SaldoDespues = c.SaldoDespues, Estado = EstadoCuota.Pendiente
        })];
    }

    /// <summary>Cobra como lo haría PagoService: aplica y reprograma.</summary>
    private static DistribucionAbierta Cobrar(List<Cuota> tabla, decimal montoBase, decimal abono)
    {
        var distribucion = ReprogramacionAbierta.DistribuirConAbono(montoBase, abono, tabla, PrimerPago);

        foreach (var a in distribucion.Aplicaciones)
        {
            a.Cuota.MontoPagado += a.MontoAplicado;
            a.Cuota.CapitalPagado += a.CapitalAplicado;
            if (a.QuedaPagada)
                a.Cuota.Estado = EstadoCuota.Pagada;
        }

        foreach (var r in ReprogramacionAbierta.Reprogramar(
                     MetodoAmortizacion.CuotaFija, Capital, Tasa, Plazo,
                     Modalidad.Mensual, null, tabla, distribucion))
        {
            r.Cuota.Capital = r.Capital;
            r.Cuota.Interes = r.Interes;
            r.Cuota.MontoTotal = r.MontoTotal;
            r.Cuota.SaldoDespues = r.SaldoDespues;
            r.Cuota.Estado = r.Estado;
        }

        return distribucion;
    }

    [Fact]
    public void La_cuota_del_mes_queda_pagada_y_el_abono_no_adelanta_la_siguiente()
    {
        var tabla = Tabla();
        var capitalDeLaSegunda = tabla[1].Capital;

        var distribucion = Cobrar(tabla, tabla[0].MontoTotal, capitalDeLaSegunda);

        tabla[0].Estado.Should().Be(EstadoCuota.Pagada, "se cobró completa");
        tabla[1].Estado.Should().Be(EstadoCuota.Pendiente,
            "el abono baja el capital; NO adelanta la cuota siguiente");

        distribucion.Aplicaciones.Should().OnlyContain(a => a.InteresExonerado == 0m,
            "un abono a capital ya no exonera interés (cliente 2026-10-01)");
    }

    [Fact]
    public void El_abono_baja_el_capital_que_queda_por_cobrar()
    {
        var tabla = Tabla();
        var abono = 1_000m;
        var capitalAntes = tabla.Sum(c => c.Capital);
        var capitalDeLaPrimera = tabla[0].Capital;

        Cobrar(tabla, tabla[0].MontoTotal, abono);

        // Lo que el préstamo sigue debiendo de capital: lo pactado menos lo
        // efectivamente cubierto. La cuota 1 pagó su capital y además el abono.
        var capitalCubierto = tabla.Sum(c => c.CapitalPagado);
        tabla.Sum(c => c.Capital).Should().Be(capitalAntes,
            "el capital del préstamo no cambia: se redistribuye, no se crea ni se pierde");
        capitalCubierto.Should().Be(capitalDeLaPrimera + abono);
    }

    [Fact]
    public void En_cuota_fija_el_interes_pactado_no_se_mueve_con_el_abono()
    {
        var tabla = Tabla();
        var interesesAntes = tabla.Select(c => c.Interes).ToList();

        Cobrar(tabla, tabla[0].MontoTotal, 1_000m);

        // El interés simple dominicano se pactó sobre el capital ORIGINAL: no
        // depende del saldo, así que abonar no lo baja. Bajarlo sería regalar
        // interés por la puerta de atrás — justo lo que se vino a corregir.
        tabla.Select(c => c.Interes).Should().Equal(interesesAntes);
    }

    [Fact]
    public void Un_abono_chico_tambien_entra_y_deja_la_siguiente_abierta()
    {
        var tabla = Tabla();
        var capitalDeLaPrimera = tabla[0].Capital;

        Cobrar(tabla, tabla[0].MontoTotal, 400m);

        tabla[1].Estado.Should().Be(EstadoCuota.Pendiente);
        tabla[0].CapitalPagado.Should().Be(capitalDeLaPrimera + 400m,
            "el abono se cobra en la cuota del mes: ahí se ve lo que de verdad pasó");
    }

    [Fact]
    public void Un_prestamo_liquidado_no_debe_nada()
    {
        var tabla = Tabla();
        foreach (var a in PagoService.DistribuirLiquidacion(tabla, PrimerPago))
        {
            a.Cuota.MontoPagado += a.MontoAplicado;
            a.Cuota.CapitalPagado += a.CapitalAplicado;
            if (a.QuedaPagada)
                a.Cuota.Estado = EstadoCuota.Pagada;
        }

        tabla.Should().OnlyContain(c => c.Estado == EstadoCuota.Pagada);
        tabla.Sum(c => c.SaldoPorCobrar).Should().Be(0m);
    }
}
