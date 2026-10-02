using FAControl.Models;

namespace FAControl.Services;

/// <summary>
/// Un cobro con abono a capital, repartido para un método abierto: qué recibe
/// cada cuota, en cuál quedó el abono y qué cuotas se van a reprogramar.
/// </summary>
public sealed record DistribucionAbierta(
    List<AplicacionPago> Aplicaciones,
    Cuota CuotaDelAbono,
    decimal Abono,
    IReadOnlyList<Cuota> Reprogramables);

/// <summary>Cómo queda una cuota después de reprogramar.</summary>
public sealed record CuotaReprogramada(
    Cuota Cuota,
    decimal Capital,
    decimal Interes,
    decimal MontoTotal,
    decimal SaldoDespues,
    EstadoCuota Estado);

/// <summary>
/// Abonos a capital en los préstamos ABIERTOS A ABONOS (pedido del cliente
/// 2026-09-11; reglas confirmadas por Yuber el 2026-09-13):
///
///  - <see cref="MetodoAmortizacion.CapitalDiferidoAbierto"/>: MISMO PLAZO, la
///    cuota baja. El capital que queda se reparte entre las cuotas que faltan.
///  - <see cref="MetodoAmortizacion.FrancesAbierto"/> (abierto sin cuotas,
///    2026-09-17): cada cuota que falta es el INTERÉS DEL SALDO y el capital
///    se paga al final; el abono baja el capital y con él los intereses.
///    Antes era: MISMA CUOTA, el plazo
///    se acorta. Las cuotas que sobran quedan canceladas en cero.
///  - El interés pagado NO rebaja capital; solo los abonos.
///
/// DESDE EL 2026-10-02 ESTO VALE PARA TODOS LOS MÉTODOS. Antes, en los de
/// tabla cerrada, el abono PAGABA las próximas cuotas y les EXONERABA el
/// interés: el cliente adelantaba cuotas y el negocio regalaba ese interés sin
/// quererlo. El cliente lo reclamó con el recibo R-000077 en la mano ("solo
/// debería abonar a capital sin exonerar intereses") y Yuber fijó la regla: se
/// cobra la cuota que toca, el abono baja el capital, y lo que sigue se
/// recalcula. El abono no paga cuotas: BAJA EL SALDO, y con el saldo baja todo
/// lo que viene.
///
/// CÓMO SE REGISTRA. El abono se suma al capital de la cuota que se está
/// cobrando (la "cuota del abono") y se cobra ahí mismo, así que esa cuota
/// muestra en el recibo y en la tabla lo que de verdad pasó: "abono a capital
/// 500,000". Las cuotas siguientes que todavía no vencen y no tienen nada
/// cobrado se reescriben. La suma del capital de todas las cuotas sigue siendo
/// el monto prestado: nada se crea ni se pierde.
///
/// QUÉ NO SE TOCA. Una cuota vencida, o con algo cobrado, no se reescribe: su
/// interés ya se devengó sobre plata que el deudor tenía (mismo criterio que
/// el recálculo del préstamo abierto del 2026-08-27).
///
/// Todo es lógica pura, sin base de datos: PagoService la usa dentro de su
/// transacción y la vista de Cobros la usa para la vista previa.
/// </summary>
public static class ReprogramacionAbierta
{
    /// <summary>
    /// Reparte un cobro con abono. El monto base paga las cuotas como siempre;
    /// el abono va a capital de la última cuota que tocó el monto base (o de la
    /// primera impaga si solo hay abono).
    /// </summary>
    public static DistribucionAbierta DistribuirConAbono(
        decimal montoBase, decimal abono, IReadOnlyList<Cuota> cuotasImpagas, DateOnly hoy)
    {
        if (abono <= 0m)
            throw new ArgumentException("El abono tiene que ser mayor que cero.", nameof(abono));
        if (cuotasImpagas.Count == 0)
            throw new ArgumentException("El préstamo no tiene cuotas pendientes de cobro.", nameof(cuotasImpagas));

        var ordenadas = cuotasImpagas.OrderBy(c => c.NumeroCuota).ToList();

        var aplicaciones = montoBase > 0m
            ? PagoService.DistribuirPago(montoBase, ordenadas)
            : [];

        var cuotaDelAbono = aplicaciones.Count > 0 ? aplicaciones[^1].Cuota : ordenadas[0];

        var reprogramables = Reprogramables(ordenadas, cuotaDelAbono, hoy);
        var capitalQueSePuedeAbonar = reprogramables.Sum(c => c.Capital);

        if (reprogramables.Count == 0)
            throw new ArgumentException(
                $"Después de la cuota {cuotaDelAbono.NumeroCuota} no quedan cuotas por vencer que " +
                "reprogramar, así que no hay adónde llevar el abono. Cobra el saldo completo o usa " +
                "la liquidación anticipada.");

        if (abono > capitalQueSePuedeAbonar)
            throw new ArgumentException(
                $"El abono ({abono:N2}) pasa el capital de las cuotas que faltan " +
                $"({capitalQueSePuedeAbonar:N2}). Para saldar el préstamo usa la liquidación anticipada.");

        var existente = aplicaciones.FindIndex(a => a.Cuota.Id == cuotaDelAbono.Id);
        if (existente >= 0)
        {
            var a = aplicaciones[existente];
            // La cuota crece en capital lo mismo que se cobra: lo que le faltaba
            // antes le sigue faltando, así que "queda pagada" no cambia.
            aplicaciones[existente] = a with
            {
                MontoAplicado = a.MontoAplicado + abono,
                CapitalAplicado = a.CapitalAplicado + abono
            };
        }
        else
        {
            aplicaciones.Add(new AplicacionPago(cuotaDelAbono, abono, 0m, abono, QuedaPagada: false));
        }

        return new DistribucionAbierta(aplicaciones, cuotaDelAbono, abono, reprogramables);
    }

    /// <summary>
    /// Las cuotas que se pueden reescribir: las que vienen DESPUÉS de la cuota
    /// del abono, todavía no vencen y no tienen nada cobrado. Se toma el tramo
    /// final corrido: si una cuota del medio no califica, las anteriores a ella
    /// tampoco, para que el saldo se arrastre sin saltos.
    /// </summary>
    private static List<Cuota> Reprogramables(List<Cuota> ordenadas, Cuota cuotaDelAbono, DateOnly hoy)
    {
        var tramo = new List<Cuota>();
        for (var k = ordenadas.Count - 1; k >= 0; k--)
        {
            var c = ordenadas[k];
            if (c.NumeroCuota <= cuotaDelAbono.NumeroCuota)
                break;
            if (c.FechaVencimiento <= hoy || c.MontoPagado != 0m || c.Estado == EstadoCuota.Pagada)
                break;
            tramo.Add(c);
        }
        tramo.Reverse();
        return tramo;
    }

    /// <summary>
    /// Cómo quedan las cuotas después del abono. Devuelve SOLO las que
    /// cambian. Se llama con los datos del contrato (no con la tabla guardada,
    /// que un abono anterior ya pudo haber movido).
    /// </summary>
    /// <param name="cuotasImpagas">Las mismas del reparto, ya con lo cobrado aplicado.</param>
    public static IReadOnlyList<CuotaReprogramada> Reprogramar(
        MetodoAmortizacion metodo, decimal montoCapital, decimal tasaMensual, int plazoCuotas,
        Modalidad modalidad, int? cuotaInicioCapital,
        IReadOnlyList<Cuota> cuotasImpagas, DistribucionAbierta distribucion)
    {
        var abono = distribucion.Abono;
        var cambios = new List<CuotaReprogramada>();

        // 1) La cuota del abono crece en capital, y ella y las impagas que la
        //    siguen sin reprogramarse (vencidas, por ejemplo) quedan debiendo
        //    `abono` menos de saldo.
        var idsReprogramables = distribucion.Reprogramables.Select(c => c.Id).ToHashSet();
        foreach (var c in cuotasImpagas.OrderBy(c => c.NumeroCuota))
        {
            if (c.NumeroCuota < distribucion.CuotaDelAbono.NumeroCuota || idsReprogramables.Contains(c.Id))
                continue;

            var esLaDelAbono = c.Id == distribucion.CuotaDelAbono.Id;
            var capital = esLaDelAbono ? c.Capital + abono : c.Capital;
            var total = esLaDelAbono ? c.MontoTotal + abono : c.MontoTotal;
            cambios.Add(new CuotaReprogramada(c, capital, c.Interes, total,
                Math.Max(0m, c.SaldoDespues - abono), c.Estado));
        }

        // 2) Las que faltan, con el saldo que quedó.
        var tramo = distribucion.Reprogramables;
        var saldo = tramo.Sum(c => c.Capital) - abono;
        var i = AmortizacionService.TasaPorPeriodo(tasaMensual, modalidad);
        var n = modalidad == Modalidad.PagoUnico ? 1 : plazoCuotas;
        var inicio = cuotaInicioCapital ?? AmortizacionService.CuotaInicioCapitalSugerida(n);

        // Diferido: el capital por cuota se calcula UNA vez, sobre las cuotas
        // del tramo que llevan capital, y la última se lleva el redondeo.
        var cuotasConCapital = tramo.Count(c => c.NumeroCuota >= inicio);
        var capitalPorCuota = cuotasConCapital > 0
            ? Math.Round(saldo / cuotasConCapital, 2, MidpointRounding.AwayFromZero)
            : 0m;

        // CÓMO SE REESCRIBE LO QUE FALTA, SEGÚN EL MÉTODO. Las cuatro reglas
        // tienen algo en común: el plazo NO cambia y nadie exonera interés.
        //
        //  · SOLO INTERÉS y FRANCÉS ABIERTO — no hay cuota pactada que
        //    conservar: cada cuota que falta es el interés del saldo y el
        //    capital se paga al final (2026-09-17). El abono baja ese capital
        //    y con él todos los intereses que siguen.
        //  · FRANCÉS — la cuota se vuelve a NIVELAR sobre el saldo rebajado,
        //    con la misma fórmula que armó la tabla. Es la definición del
        //    sistema francés: cuota pareja. El cliente paga menos por mes, no
        //    menos meses.
        //  · CUOTA FIJA (interés simple dominicano) — el interés se pactó sobre
        //    el capital ORIGINAL y no depende del saldo, así que abonar no lo
        //    cambia: se reparte solo el capital y el interés de cada cuota
        //    queda como estaba. Bajarlo sería regalar interés por la puerta de
        //    atrás, que es justamente lo que se vino a corregir.
        //  · CAPITAL DIFERIDO (y su versión abierta) — capital restante ÷
        //    cuotas que faltan, interés sobre el saldo (regla del 2026-09-13).
        var soloInteresAlFinal = metodo is MetodoAmortizacion.FrancesAbierto
            or MetodoAmortizacion.SoloInteres;
        var frances = metodo == MetodoAmortizacion.Frances;
        var interesPactado = metodo == MetodoAmortizacion.CuotaFija;

        // Francés: la cuota nueva sale del saldo y de las cuotas que quedan.
        var cuotaNivelada = frances
            ? AmortizacionService.CuotaFrancesa(saldo, i, tramo.Count)
            : 0m;

        for (var k = 0; k < tramo.Count; k++)
        {
            var c = tramo[k];
            var esUltima = k == tramo.Count - 1;

            if (saldo <= 0m)
            {
                // Ya no se debe nada: la cuota sobra. Se CANCELA en cero y no
                // se borra (una cuota de un préstamo activo nunca se borra).
                cambios.Add(new CuotaReprogramada(c, 0m, 0m, 0m, 0m, EstadoCuota.Cancelada));
                continue;
            }

            // En cuota fija el interés es el pactado: no se mueve con el saldo.
            var interes = interesPactado
                ? c.Interes
                : Math.Round(saldo * i, 2, MidpointRounding.AwayFromZero);

            decimal capital;
            if (soloInteresAlFinal)
                capital = esUltima ? saldo : 0m;                  // solo interés; el capital, al final
            else if (esUltima)
                capital = saldo;                                  // cierra el saldo exacto
            else if (frances)
                // Cuota pareja: lo que sobra después del interés va a capital.
                // Nunca más que el saldo, por si el redondeo se pasa.
                capital = Math.Min(Math.Max(0m, cuotaNivelada - interes), saldo);
            else if (c.NumeroCuota < inicio)
                capital = 0m;                                     // meses de solo interés
            else
                capital = Math.Min(capitalPorCuota, saldo);

            saldo -= capital;
            cambios.Add(new CuotaReprogramada(c, capital, interes, capital + interes, saldo, c.Estado));
        }

        return [.. cambios.Where(Cambio)];
    }

    private static bool Cambio(CuotaReprogramada r) =>
        r.Capital != r.Cuota.Capital || r.Interes != r.Cuota.Interes ||
        r.MontoTotal != r.Cuota.MontoTotal || r.SaldoDespues != r.Cuota.SaldoDespues ||
        r.Estado != r.Cuota.Estado;
}
