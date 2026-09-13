using FluentAssertions;
using FAControl.Models;
using FAControl.Services;

namespace FAControl.Services.Tests;

/// <summary>
/// Métodos abiertos a abonos (pedido del cliente 2026-09-11; reglas
/// confirmadas por Yuber el 2026-09-13).
///
/// La prueba principal reproduce, número por número, la "TABLA DE
/// AMORTIZACIÓN" que mandó Marleni: RD$1,000,000 al 5% mensual, 6 meses de
/// interés fijo y un abono extraordinario de RD$500,000 en el mes 7. Si esa
/// tabla no da exacta, el método está mal.
/// </summary>
public class ReprogramacionAbiertaTests
{
    private static readonly DateOnly PrimerPago = new(2026, 1, 15);

    private static List<Cuota> Tabla(MetodoAmortizacion metodo, decimal capital, decimal tasa,
        int plazo, int inicio)
    {
        var calculadas = new AmortizacionService().Calcular(new ParametrosAmortizacion(
            capital, tasa, plazo, Modalidad.Mensual, metodo, PrimerPago, inicio));

        return [.. calculadas.Select(c => new Cuota
        {
            Id = c.NumeroCuota,
            NumeroCuota = c.NumeroCuota,
            FechaVencimiento = c.FechaVencimiento,
            Capital = c.Capital,
            Interes = c.Interes,
            MontoTotal = c.MontoTotal,
            SaldoDespues = c.SaldoDespues,
            Estado = EstadoCuota.Pendiente
        })];
    }

    /// <summary>
    /// Lo que hace PagoService dentro de la transacción, sin base de datos:
    /// reparte, aplica lo cobrado y reprograma.
    /// </summary>
    private static void Cobrar(MetodoAmortizacion metodo, decimal capital, decimal tasa, int plazo,
        int inicio, List<Cuota> todas, decimal montoBase, decimal abono, DateOnly hoy)
    {
        var impagas = todas.Where(c => c.Estado is EstadoCuota.Pendiente).ToList();
        var d = ReprogramacionAbierta.DistribuirConAbono(montoBase, abono, impagas, hoy);
        foreach (var a in d.Aplicaciones)
        {
            a.Cuota.MontoPagado += a.MontoAplicado;
            a.Cuota.CapitalPagado += a.CapitalAplicado;
            if (a.QuedaPagada)
                a.Cuota.Estado = EstadoCuota.Pagada;
        }
        foreach (var r in ReprogramacionAbierta.Reprogramar(metodo, capital, tasa, plazo,
                     Modalidad.Mensual, inicio, impagas, d))
        {
            r.Cuota.Capital = r.Capital;
            r.Cuota.Interes = r.Interes;
            r.Cuota.MontoTotal = r.MontoTotal;
            r.Cuota.SaldoDespues = r.SaldoDespues;
            r.Cuota.Estado = r.Estado;
        }
    }

    /// <summary>Paga completas las cuotas 1..hasta, como si el cliente hubiera ido al día.</summary>
    private static void PagarAlDia(List<Cuota> tabla, int hasta)
    {
        foreach (var c in tabla.Where(c => c.NumeroCuota <= hasta))
        {
            c.MontoPagado = c.MontoTotal;
            c.CapitalPagado = c.Capital;
            c.Estado = EstadoCuota.Pagada;
        }
    }

    // ==================================================================
    // Interés fijo primero, capital después — abierto
    // ==================================================================

    [Fact]
    public void Diferido_abierto_reproduce_la_tabla_del_millon_con_abono_de_500_mil_en_el_mes_7()
    {
        const decimal capital = 1_000_000m;
        var metodo = MetodoAmortizacion.CapitalDiferidoAbierto;
        var tabla = Tabla(metodo, capital, 5m, 13, inicio: 7);
        PagarAlDia(tabla, 6);

        // Mes 7: el cliente paga la cuota y lo que le sobra de los 550,000 es abono.
        var cuota7 = tabla[6];
        var abono = 500_000m - cuota7.Capital;
        Cobrar(metodo, capital, 5m, 13, 7, tabla, cuota7.MontoTotal, abono, cuota7.FechaVencimiento);

        tabla[6].Interes.Should().Be(50_000m);
        tabla[6].Capital.Should().Be(500_000m, "la fila 7 de la tabla del cliente: abono a capital 500,000");
        tabla[6].MontoTotal.Should().Be(550_000m);
        tabla[6].SaldoDespues.Should().Be(500_000m);
        tabla[6].Estado.Should().Be(EstadoCuota.Pagada);

        // Filas 8 a 13, tal cual el documento del cliente
        var esperadas = new (decimal Interes, decimal Capital, decimal Total, decimal Saldo)[]
        {
            (25_000.00m, 83_333.33m, 108_333.33m, 416_666.67m),
            (20_833.33m, 83_333.33m, 104_166.66m, 333_333.34m),
            (16_666.67m, 83_333.33m, 100_000.00m, 250_000.01m),
            (12_500.00m, 83_333.33m,  95_833.33m, 166_666.68m),
            ( 8_333.33m, 83_333.33m,  91_666.66m,  83_333.35m),
            ( 4_166.67m, 83_333.35m,  87_500.02m,       0.00m),
        };
        for (var k = 0; k < esperadas.Length; k++)
        {
            var c = tabla[7 + k];
            c.Interes.Should().Be(esperadas[k].Interes, $"interés del mes {8 + k}");
            c.Capital.Should().Be(esperadas[k].Capital, $"capital del mes {8 + k}");
            c.MontoTotal.Should().Be(esperadas[k].Total, $"pago total del mes {8 + k}");
            c.SaldoDespues.Should().Be(esperadas[k].Saldo, $"saldo final del mes {8 + k}");
        }

        tabla.Sum(c => c.Capital).Should().Be(capital, "el abono mueve capital entre cuotas, no lo crea ni lo pierde");
    }

    [Fact]
    public void Diferido_abierto_con_abono_en_los_meses_de_solo_interes_baja_el_interes_y_mantiene_el_plazo()
    {
        const decimal capital = 1_000_000m;
        var metodo = MetodoAmortizacion.CapitalDiferidoAbierto;
        var tabla = Tabla(metodo, capital, 5m, 13, inicio: 7);
        PagarAlDia(tabla, 2);

        // Mes 3: paga su interés y abona 200,000.
        Cobrar(metodo, capital, 5m, 13, 7, tabla, 50_000m, 200_000m, tabla[2].FechaVencimiento);

        tabla[2].Capital.Should().Be(200_000m);
        tabla[2].SaldoDespues.Should().Be(800_000m);

        // Meses 4 a 6: siguen siendo de solo interés, pero sobre 800,000
        foreach (var c in tabla.Skip(3).Take(3))
        {
            c.Capital.Should().Be(0m);
            c.Interes.Should().Be(40_000m);
        }

        // Meses 7 a 13: el MISMO plazo, con 800,000 repartidos en 7
        tabla.Skip(6).Should().HaveCount(7).And.OnlyContain(c => c.Estado == EstadoCuota.Pendiente);
        tabla[6].Capital.Should().Be(114_285.71m);
        tabla[6].Interes.Should().Be(40_000m);
        tabla[^1].SaldoDespues.Should().Be(0m);
        tabla.Sum(c => c.Capital).Should().Be(capital);
    }

    // ==================================================================
    // Francés abierto
    // ==================================================================

    [Fact]
    public void Frances_abierto_sin_meses_de_gracia_es_el_sistema_frances()
    {
        var servicio = new AmortizacionService();
        var frances = servicio.Calcular(new ParametrosAmortizacion(
            100_000m, 5m, 12, Modalidad.Mensual, MetodoAmortizacion.Frances, PrimerPago));
        var abierto = servicio.Calcular(new ParametrosAmortizacion(
            100_000m, 5m, 12, Modalidad.Mensual, MetodoAmortizacion.FrancesAbierto, PrimerPago, 1));

        abierto.Should().BeEquivalentTo(frances, "el francés abierto nace igual; lo abierto es qué hace un abono");
    }

    [Fact]
    public void Frances_abierto_arranca_con_solo_interes_como_el_deposito_de_37500_del_cliente()
    {
        // 2,500,000 al 1.5%: el primer depósito de la tabla del cliente fue
        // 37,500, puro interés, y el capital no se movió.
        var tabla = new AmortizacionService().Calcular(new ParametrosAmortizacion(
            2_500_000m, 1.5m, 90, Modalidad.Mensual, MetodoAmortizacion.FrancesAbierto, PrimerPago, 2));

        tabla[0].Interes.Should().Be(37_500m);
        tabla[0].Capital.Should().Be(0m);
        tabla[0].SaldoDespues.Should().Be(2_500_000m);

        // Desde la 2: cuota fija, interés sobre saldo, y a capital lo que sobra
        tabla[1].Interes.Should().Be(37_500m);
        tabla[2].Interes.Should().Be(Math.Round(tabla[1].SaldoDespues * 0.015m, 2, MidpointRounding.AwayFromZero));
        tabla.Skip(1).SkipLast(1).Select(c => c.MontoTotal).Distinct().Should().HaveCount(1, "la cuota es fija");
        tabla[^1].SaldoDespues.Should().Be(0m);
    }

    [Fact]
    public void Frances_abierto_con_abono_conserva_la_cuota_y_termina_antes()
    {
        const decimal capital = 100_000m;
        var metodo = MetodoAmortizacion.FrancesAbierto;
        var tabla = Tabla(metodo, capital, 5m, 12, inicio: 1);
        var cuotaPactada = tabla[0].MontoTotal;
        PagarAlDia(tabla, 2);

        Cobrar(metodo, capital, 5m, 12, 1, tabla, tabla[2].MontoTotal, 40_000m, tabla[2].FechaVencimiento);

        var vivas = tabla.Skip(3).Where(c => c.Estado == EstadoCuota.Pendiente).ToList();
        var canceladas = tabla.Skip(3).Where(c => c.Estado == EstadoCuota.Cancelada).ToList();

        canceladas.Should().NotBeEmpty("con 40,000 menos de saldo la misma cuota termina antes");
        canceladas.Should().OnlyContain(c => c.MontoTotal == 0m && c.Capital == 0m && c.Interes == 0m);
        canceladas.Min(c => c.NumeroCuota).Should().BeGreaterThan(vivas.Max(c => c.NumeroCuota),
            "las que sobran son las del final");

        // Todas las vivas menos la última pagan la cuota pactada
        vivas.SkipLast(1).Should().OnlyContain(c => c.MontoTotal == cuotaPactada);
        vivas[^1].MontoTotal.Should().BeLessThanOrEqualTo(cuotaPactada);
        vivas[^1].SaldoDespues.Should().Be(0m);

        // El interés de la siguiente bajó: se calcula sobre el saldo rebajado
        vivas[0].Interes.Should().Be(Math.Round(tabla[2].SaldoDespues * 0.05m, 2, MidpointRounding.AwayFromZero));

        tabla.Sum(c => c.Capital).Should().Be(capital);
    }

    [Fact]
    public void Un_segundo_abono_reprograma_sobre_lo_ya_reprogramado()
    {
        const decimal capital = 1_000_000m;
        var metodo = MetodoAmortizacion.CapitalDiferidoAbierto;
        var tabla = Tabla(metodo, capital, 5m, 13, inicio: 7);
        PagarAlDia(tabla, 6);
        Cobrar(metodo, capital, 5m, 13, 7, tabla, tabla[6].MontoTotal, 500_000m - tabla[6].Capital,
            tabla[6].FechaVencimiento);

        // Mes 8: paga su cuota y abona otros 100,000 → quedan 316,666.67 en 5 cuotas
        Cobrar(metodo, capital, 5m, 13, 7, tabla, tabla[7].MontoTotal, 100_000m, tabla[7].FechaVencimiento);

        tabla[7].SaldoDespues.Should().Be(316_666.67m);
        tabla[8].Interes.Should().Be(15_833.33m);
        tabla[8].Capital.Should().Be(63_333.33m);
        tabla[^1].SaldoDespues.Should().Be(0m);
        tabla.Sum(c => c.Capital).Should().Be(capital);
    }

    // ==================================================================
    // Límites
    // ==================================================================

    [Fact]
    public void El_abono_no_puede_pasar_el_capital_de_las_cuotas_que_faltan()
    {
        var tabla = Tabla(MetodoAmortizacion.FrancesAbierto, 100_000m, 5m, 12, 1);
        var impagas = tabla.ToList();

        var accion = () => ReprogramacionAbierta.DistribuirConAbono(
            tabla[0].MontoTotal, 200_000m, impagas, tabla[0].FechaVencimiento);

        accion.Should().Throw<ArgumentException>().WithMessage("*liquidación anticipada*");
    }

    [Fact]
    public void En_la_ultima_cuota_no_hay_adonde_llevar_el_abono()
    {
        var tabla = Tabla(MetodoAmortizacion.CapitalDiferidoAbierto, 100_000m, 5m, 6, 3);
        PagarAlDia(tabla, 5);
        var impagas = tabla.Where(c => c.Estado == EstadoCuota.Pendiente).ToList();

        var accion = () => ReprogramacionAbierta.DistribuirConAbono(
            impagas[0].MontoTotal, 1_000m, impagas, impagas[0].FechaVencimiento);

        accion.Should().Throw<ArgumentException>().WithMessage("*no quedan cuotas*");
    }

    [Fact]
    public void Las_cuotas_vencidas_no_se_reescriben()
    {
        const decimal capital = 1_000_000m;
        var metodo = MetodoAmortizacion.CapitalDiferidoAbierto;
        var tabla = Tabla(metodo, capital, 5m, 13, inicio: 7);
        PagarAlDia(tabla, 2);

        // Hoy es la fecha de la cuota 5, pero el cliente está pagando la 3:
        // la 4 y la 5 ya vencieron y su interés ya se devengó.
        var hoy = tabla[4].FechaVencimiento;
        var interes4 = tabla[3].Interes;
        var interes5 = tabla[4].Interes;

        Cobrar(metodo, capital, 5m, 13, 7, tabla, tabla[2].MontoTotal, 100_000m, hoy);

        tabla[3].Interes.Should().Be(interes4);
        tabla[4].Interes.Should().Be(interes5);
        tabla[5].Interes.Should().Be(45_000m, "la 6 todavía no vence: su interés ya es sobre 900,000");
        tabla.Sum(c => c.Capital).Should().Be(capital);
    }
}
