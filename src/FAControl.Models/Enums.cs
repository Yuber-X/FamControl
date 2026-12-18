namespace FAControl.Models;

/// <summary>Frecuencia de pago del préstamo. Coincide con ENUM prestamo.modalidad.</summary>
public enum Modalidad
{
    Diaria,
    Semanal,
    Quincenal,
    Mensual,
    /// <summary>
    /// Pago único: UNA sola cuota (capital + interés) en la fecha acordada.
    /// El interés se aplica una vez, no por período. Pedido del cliente 2026-07-17.
    /// </summary>
    PagoUnico
}

/// <summary>
/// Método de cálculo de la tabla de amortización.
/// CuotaFija = interés simple dominicano (interés fijo sobre capital original).
/// Frances = sistema francés (interés sobre saldo insoluto, cuota constante).
/// </summary>
public enum MetodoAmortizacion
{
    Frances,
    CuotaFija,
    /// <summary>
    /// Préstamo ABIERTO ("a sola firma"): el cliente paga SOLO el interés cada
    /// período y el capital queda abierto hasta que decida saldarlo.
    ///
    /// Es como trabaja de verdad buena parte de la cartera de Familia Almonte
    /// (7 de los 10 préstamos del listado del 29-07-2026): "Cuotas: abierto,
    /// Abono a capital: abierto, Total a pagar: solo el interés".
    ///
    /// En la tabla se representa con N cuotas de puro interés y el CAPITAL
    /// COMPLETO en la última. Ese plazo N es el horizonte acordado (o el que se
    /// use para proyectar), no una obligación de saldar: si el cliente sigue
    /// pagando interés, el préstamo se renueva.
    /// </summary>
    SoloInteres,

    /// <summary>
    /// Interés fijo primero y capital después (pedido del cliente 2026-08-06):
    /// "ellos le prestan con una tasa fija de 6 meses, y del 7 en adelante
    /// cambia según el capital que dejaron".
    ///
    /// Las primeras cuotas son de PURO INTERÉS, igual que el abierto. A partir
    /// de la cuota que se elija, cada cuota lleva además un abono a capital
    /// CONSTANTE (capital ÷ cuotas que quedan) y el interés pasa a calcularse
    /// sobre el saldo, que ahora sí baja. Por eso la cuota total va bajando.
    ///
    /// Ejemplo que pasó el cliente: 150,000 al 5% mensual, 18 cuotas con 6 de
    /// interés fijo. Cuotas 1-6: 7,500. Cuota 7: 7,500 de interés + 12,500 de
    /// capital = 20,000. Cuota 18: 625 + 12,500 = 13,125 y el saldo queda en 0.
    ///
    /// Es distinto del ABIERTO (aquí el capital sí se termina de pagar) y del
    /// FRANCÉS (aquí la cuota no es fija: va bajando).
    /// </summary>
    CapitalDiferido,

    /// <summary>
    /// Interés fijo primero, capital después — ABIERTO A ABONOS (pedido del
    /// cliente 2026-09-11, Marleni: "trae hasta 500,000... necesito que reste al
    /// capital y reduzca interés para pagar el siguiente mes").
    ///
    /// La tabla nace IGUAL que <see cref="CapitalDiferido"/>. La diferencia es
    /// qué hace un abono extraordinario a capital: baja el saldo y las cuotas
    /// que todavía no vencen se REPROGRAMAN con el MISMO PLAZO — capital
    /// restante ÷ cuotas que faltan, interés sobre el saldo (regla confirmada
    /// por Yuber el 2026-09-13).
    ///
    /// Ejemplo del cliente: 1,000,000 al 5%, 6 meses de interés, abono de
    /// 500,000 en el mes 7 → meses 8 a 13 con 83,333.33 de capital y el interés
    /// bajando desde 25,000.
    /// </summary>
    CapitalDiferidoAbierto,

    /// <summary>
    /// Sistema francés ABIERTO A ABONOS (pedido del cliente 2026-09-11).
    ///
    /// Las primeras cuotas pueden ser de solo interés (igual que el diferido) y
    /// desde la cuota elegida se paga una cuota francesa fija. Un abono
    /// extraordinario baja el saldo y se conserva la MISMA CUOTA: como el
    /// interés baja, va más a capital y el préstamo termina antes (regla
    /// confirmada por Yuber el 2026-09-13). Las cuotas que sobran quedan
    /// canceladas en cero.
    ///
    /// Es la tabla real que mandó el cliente: 2,500,000 al 1.5%, primer
    /// depósito de 37,500 (solo interés) y después 50,000 fijos al mes.
    /// </summary>
    FrancesAbierto
}

/// <summary>Preguntas sobre un método que se hacen desde varias capas.</summary>
public static class MetodosAmortizacion
{
    /// <summary>
    /// El método tiene cuotas de solo interés al principio y se guarda en qué
    /// cuota empieza el capital (prestamo.cuota_inicio_capital).
    /// </summary>
    public static bool UsaCuotaInicioCapital(this MetodoAmortizacion metodo) =>
        metodo is MetodoAmortizacion.CapitalDiferido
            or MetodoAmortizacion.CapitalDiferidoAbierto;

    /// <summary>
    /// Un abono a capital reprograma las cuotas que no han vencido: baja el
    /// saldo y reescribe lo que falta.
    ///
    /// AHORA ES SIEMPRE TRUE, y queda como método por si algún producto futuro
    /// necesita lo contrario. Hasta el 2026-10-02 solo valía para los dos
    /// métodos abiertos; en los de tabla cerrada el abono PAGABA las próximas
    /// cuotas y les EXONERABA el interés.
    ///
    /// Eso fue lo que reclamó el cliente el 2026-10-01, con el recibo R-000077
    /// del préstamo P-0004 (francés sobre saldo) en la mano: "hay que arreglar
    /// esa parte de que exoneré interés que no debería hacerlo, solo debería
    /// abonar a capital sin exonerar intereses". El recibo decía "Interés
    /// exonerado: RD$ 3,901.40" — plata que el negocio regalaba sin quererlo.
    ///
    /// La regla nueva, confirmada por Yuber el 2026-10-02: se cobra la cuota
    /// que toca —y queda pagada—, el abono baja el capital, y las cuotas que
    /// siguen se recalculan sobre el saldo nuevo. Nadie adelanta cuotas y nadie
    /// exonera nada. Cómo se recalcula depende del método: ver
    /// <see cref="ReprogramacionAbierta.Reprogramar"/>.
    /// </summary>
    public static bool ReprogramaConAbonos(this MetodoAmortizacion metodo) => true;

    /// <summary>
    /// PRÉSTAMO ABIERTO SIN CUOTAS (pedido de Verónica, 2026-09-17). El cliente
    /// paga el interés del mes y abona a capital lo que quiera, cuando quiera;
    /// no hay cuadro de cuotas pactado. Eso cambia cuatro cosas:
    ///
    ///   - la tabla es de solo interés y el capital queda para el final;
    ///   - la cantidad de cuotas no se pide: el sistema proyecta un año
    ///     (<see cref="AmortizacionService.PlazoAbiertoPorDefecto"/>);
    ///   - el pagaré no imprime cuotas, sino el total y la fecha del préstamo;
    ///   - Cobros muestra solo la cuota que se está cobrando y el detalle,
    ///     solo lo pagado.
    ///
    /// Por dentro el préstamo SIGUE teniendo su tabla: los vencimientos, el
    /// semáforo y los recibos trabajan con ella.
    /// </summary>
    public static bool EsAbiertoSinCuotas(this MetodoAmortizacion metodo) =>
        metodo is MetodoAmortizacion.FrancesAbierto;

    /// <summary>
    /// Las cuotas NO miden todas lo mismo. El acta no puede decir "cuotas de
    /// X cada una" porque sería falso.
    /// </summary>
    public static bool TieneCuotasVariables(this MetodoAmortizacion metodo) =>
        metodo is MetodoAmortizacion.SoloInteres
            or MetodoAmortizacion.CapitalDiferido
            or MetodoAmortizacion.CapitalDiferidoAbierto
            or MetodoAmortizacion.FrancesAbierto;
}

/// <summary>Estado del contrato de préstamo. Coincide con ENUM prestamo.estado.</summary>
public enum EstadoPrestamo
{
    Activo,
    Pagado,
    Cancelado
}

/// <summary>Estado de un cobro (052). Coincide con ENUM cobro.estado.</summary>
public enum EstadoCobro
{
    Activo,
    Anulado
}

/// <summary>Estado persistido de una cuota. Coincide con ENUM cuota.estado.</summary>
public enum EstadoCuota
{
    Pendiente,
    Pagada,
    Vencida,
    EnMora,
    Cancelada
}

/// <summary>
/// Estado calculado en tiempo real para el semáforo de cobros (no se persiste).
/// </summary>
public enum SemaforoCuota
{
    AlDia,       // vence después de hoy, sin pagar
    PorVencer,   // vence en los próximos 7 días
    Vencida,     // venció hace 1 a 15 días sin pagar
    EnMora,      // venció hace más de 15 días sin pagar
    Pagada,      // cubierta por pagos
    Cancelada    // préstamo cancelado
}

/// <summary>Método de pago de un abono. Coincide con ENUM pago.metodo_pago.</summary>
public enum MetodoPago
{
    Efectivo,
    Transferencia,
    Cheque,
    Otro
}

/// <summary>Tipo/carrocería del vehículo (DealerControl). Coincide con ENUM vehiculo.tipo.</summary>
public enum TipoVehiculo
{
    Sedan,
    Suv,
    Jeepeta,
    Camioneta,
    Camion,
    Motor,
    Otro
}

/// <summary>
/// Estado del vehículo en el inventario del dealer. Coincide con ENUM vehiculo.estado.
/// El vehículo NACE 'disponible'; AutoControl lo pasa a 'vendido' al financiarlo.
/// </summary>
public enum EstadoVehiculo
{
    Disponible,
    Reservado,
    Vendido,
    Alquilado,
    Baja
}

/// <summary>Acción registrada en auditoría. Coincide con ENUM auditoria.accion.</summary>
public enum AccionAuditoria
{
    Crear,
    Modificar,
    Eliminar,
    Consultar,
    Login,
    Logout,
    /// <summary>
    /// Anular una factura del punto de venta (023). Es su propia acción y no un
    /// "modificar": una factura emitida nunca se borra ni se edita, se anula, y
    /// eso tiene que poder buscarse solo en el historial.
    /// </summary>
    Anular
}
