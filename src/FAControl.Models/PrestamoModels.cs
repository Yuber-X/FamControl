namespace FAControl.Models;

/// <summary>Datos que el usuario captura en el wizard "Nuevo préstamo".</summary>
public record NuevoPrestamo(
    long ClienteId,
    decimal MontoCapital,
    decimal TasaInteresMensual,
    int PlazoCuotas,
    Modalidad Modalidad,
    MetodoAmortizacion Metodo,
    DateOnly FechaPrimerPago,
    string? Garantia,
    string? Notas,
    /// <summary>AutoControl: vehículo en garantía. NULL = préstamo personal (PrestControl).</summary>
    long? VehiculoId = null,
    /// <summary>Comprobante fiscal pegado a mano (Facturador Gratuito DGII). NULL = sin comprobante.</summary>
    string? Ncf = null,
    /// <summary>True = tomar el siguiente NCF de la secuencia configurada (ignora <see cref="Ncf"/>).</summary>
    bool AsignarNcfAuto = false,
    /// <summary>
    /// Préstamo ANTIGUO con fecha atrasada (pedido 2026-07-25): las primeras N
    /// cuotas nacen pagadas, con recibos históricos fechados en su vencimiento.
    /// </summary>
    int CuotasPagadasAlCrear = 0,
    /// <summary>
    /// Solo para <see cref="MetodoAmortizacion.CapitalDiferido"/> (2026-08-06):
    /// primera cuota que ya lleva abono a capital (modo manual). NULL = que lo
    /// decida el sistema (modo automático).
    /// </summary>
    int? CuotaInicioCapital = null,
    /// <summary>
    /// Datos del acta notarial (044). NULL = no se cargaron; el acta se imprime
    /// igual con los huecos en blanco.
    /// </summary>
    ContratoNotarialNuevo? Notarial = null,
    /// <summary>
    /// Cuándo se entregó el dinero (049). Opcional: NULL = no se indicó. El
    /// pagaré del método abierto la imprime, y si falta usa la del primer pago.
    /// </summary>
    DateOnly? FechaPrestamo = null,
    /// <summary>
    /// Préstamo abierto (050): true = el plazo cargado es la fecha límite pactada.
    /// En los demás métodos no se usa: el plazo siempre es el del contrato.
    /// </summary>
    bool TieneFechaLimite = false);

/// <summary>
/// Lo que el formulario de Nuevo Préstamo captura para el pagaré notarial
/// (plantilla del cliente 2026-08-26). Todo opcional: son datos de un papel
/// que se firma ante notario, no condiciones del préstamo, así que ninguno
/// puede impedir que el préstamo se cree.
///
/// Los que quedan en NULL caen al valor de Configuración al imprimir; los que
/// no tienen valor ahí salen en blanco para llenarse a mano.
/// </summary>
public record ContratoNotarialNuevo(
    string? ActoNo = null,
    string? FolioNo = null,
    DateOnly? FechaActo = null,
    string? MunicipioActo = null,
    SexoPersona DeudorSexo = SexoPersona.NoIndicado,
    string? DeudorNacionalidad = null,
    string? DeudorEstadoCivil = null,
    string? DeudorOcupacion = null,
    int? CuotasExigibilidad = null,
    int? DiasGracia = null,
    decimal? MoraPorcentaje = null,
    string? RegistroTitulos = null,
    /// <summary>
    /// Las PARTES del acta (notario, quien firma por la empresa y los dos
    /// testigos) tal como estaban al firmar. Se congelan junto al préstamo
    /// (045): reimprimir el contrato el año que viene tiene que dar el mismo
    /// papel aunque el negocio haya cambiado de notario.
    ///
    /// NULL = no se llenó el acta; el documento se arma con la configuración
    /// vigente, que es lo único posible cuando no hay copia.
    /// </summary>
    DatosNotariales? Partes = null);

/// <summary>
/// Fila de la lista de préstamos: préstamo + cliente + agregados de sus cuotas
/// calculados en SQL (una sola consulta para toda la lista).
/// </summary>
public record PrestamoResumen(
    long Id,
    string Codigo,
    long ClienteId,
    string ClienteNombre,
    decimal MontoCapital,
    decimal TasaInteres,
    int PlazoCuotas,
    Modalidad Modalidad,
    MetodoAmortizacion Metodo,
    DateOnly FechaInicio,
    EstadoPrestamo Estado,
    decimal TotalAPagar,
    decimal TotalPagado,
    int CuotasPagadas,
    DateOnly? ProximoVencimiento,
    /// <summary>
    /// Primera cuota con capital (040). Cobros la necesita para la vista previa
    /// de un abono en los métodos abiertos (2026-09-11).
    /// </summary>
    int? CuotaInicioCapital = null,
    /// <summary>
    /// Lo que falta cobrar, contado solo en cuotas abiertas (2026-09-14). Null
    /// = no vino de la base; se cae a la resta vieja.
    /// </summary>
    decimal? SaldoPorCobrar = null)
{
    /// <summary>
    /// Lo que falta cobrar. NO es "total − pagado": una cuota pagada con
    /// interés exonerado queda con menos cobrado que su total y no debe nada.
    /// </summary>
    public decimal SaldoPendiente => SaldoPorCobrar ?? TotalAPagar - TotalPagado;
}

/// <summary>
/// Correccion de un prestamo ya registrado (029). El cliente lo pidio para
/// arreglar errores de digitacion, no para renegociar: renegociar es cancelar
/// y volver a prestar, que deja rastro de las dos cosas.
///
/// Que se puede tocar depende de si ya hubo cobros — ver
/// <see cref="EdicionPermitida"/> y PrestamoService.EditarAsync.
/// </summary>
public record EdicionPrestamo(
    long PrestamoId,
    decimal MontoCapital,
    decimal TasaInteresMensual,
    int PlazoCuotas,
    Modalidad Modalidad,
    MetodoAmortizacion Metodo,
    DateOnly FechaPrimerPago,
    string? Garantia,
    string? Notas,
    /// <summary>Por que se corrige. Va a la auditoria; obligatorio.</summary>
    string Motivo,
    /// <summary>
    /// Solo para <see cref="MetodoAmortizacion.CapitalDiferido"/>: primera cuota
    /// con abono a capital. NULL = automatico. Corregir un prestamo diferido sin
    /// este dato lo recalcularia con la cuota sugerida en vez de la pactada.
    /// </summary>
    int? CuotaInicioCapital = null,
    /// <summary>
    /// Los datos del acta corregidos (045). NULL = la pantalla no los tocó y
    /// se dejan como están: corregir el monto no puede borrar el acta.
    /// </summary>
    ContratoNotarialNuevo? Notarial = null);

/// <summary>
/// Que tanto se puede corregir de un prestamo, segun si ya tiene cobros.
///
/// EL PORQUE: al registrar un cobro se emite un recibo con numero unico y se
/// entrega impreso. Ese papel afirma un monto de cuota, un plazo y un saldo. Si
/// despues se cambiaran el capital o la tasa, la tabla de amortizacion se
/// recalcula y el recibo que tiene el cliente en la mano pasa a decir algo que
/// el sistema ya no sostiene. Por eso, con un solo cobro registrado, la plata
/// queda congelada y solo se corrige lo descriptivo.
/// </summary>
/// <param name="Motivo">Explicacion para mostrar en pantalla cuando hay limites.</param>
public record EdicionPermitida(bool Todo, int CobrosRegistrados, string Motivo)
{
    /// <summary>Garantia y notas se pueden corregir siempre: no son dinero.</summary>
    public bool SoloDescriptivo => !Todo;

    public static EdicionPermitida Completa() =>
        new(true, 0, "Este préstamo todavía no tiene cobros: se puede corregir por completo.");

    public static EdicionPermitida Limitada(int cobros) => new(false, cobros,
        $"Este préstamo ya tiene {cobros} cobro(s) con recibo emitido. Los montos, el plazo y " +
        "las fechas quedan fijos —el recibo que tiene el cliente depende de ellos—; " +
        "se pueden corregir la garantía y las notas.");
}
/// <summary>
/// Como queda la cuota con los valores que el usuario esta tipeando, para la
/// vista previa del formulario de correccion. El texto lo arma el ViewModel
/// llamando al MISMO AmortizacionService que despues persiste el servicio, asi
/// lo que se ve en pantalla es exactamente lo que se va a guardar.
/// </summary>
public record VistaPreviaCuota(string Titular, string Detalle);

/// <summary>
/// Todo lo que el dialogo de correccion necesita para abrirse. Incluye el
/// delegado de vista previa porque la capa de Views NO referencia Services (lo
/// impide el grafo de proyectos, a proposito): el calculo baja del ViewModel.
/// </summary>
/// <summary>
/// Lo que la ventana de edicion pide cuando el usuario elige eliminar en vez
/// de corregir (046). El motivo es obligatorio: sin el no hay forma de
/// entender manana por que desaparecio una cartera.
/// </summary>
public record EliminacionPrestamo(
    long PrestamoId,
    string Motivo,
    /// <summary>
    /// Si el comprobante fiscal vuelve a la bolsa para poder emitirse otra vez.
    /// Lo decide una persona: el sistema no sabe si ese NCF ya se le entrego a
    /// alguien o si ya se reporto en el 607.
    /// </summary>
    bool LiberarNcf);

/// <summary>
/// Lo que devuelve la ventana de edicion: una correccion, una eliminacion, o
/// nada si el usuario se arrepintio. Van juntas en un solo resultado porque
/// salen del mismo dialogo y solo una puede venir llena.
/// </summary>
public record ResultadoEdicion(
    EdicionPrestamo? Correccion = null,
    EliminacionPrestamo? Eliminacion = null);

public record PrestamoParaEditar(
    long PrestamoId,
    string Codigo,
    Prestamo Actual,
    EdicionPermitida Permitido,
    Func<ParametrosAmortizacion, VistaPreviaCuota> Previsualizar,
    /// <summary>
    /// La copia congelada del acta, o las partes de Configuración si este
    /// préstamo no tiene copia (es anterior a 045). La ventana la muestra para
    /// poder corregir un dato que se cargó mal el día de la firma.
    /// </summary>
    DatosNotariales? Acta = null,
    /// <summary>
    /// Si esta sesion puede eliminar prestamos (permiso prestamos_eliminar).
    /// Sin esto el boton no se dibuja.
    /// </summary>
    bool PuedeEliminar = false,
    /// <summary>
    /// Si el prestamo tiene algun cobro registrado, anulados incluidos. Decide
    /// si la casilla de liberar el NCF viene marcada: con un solo recibo
    /// emitido, ese comprobante pudo haber salido de la oficina.
    /// </summary>
    bool TieneCobros = false);
