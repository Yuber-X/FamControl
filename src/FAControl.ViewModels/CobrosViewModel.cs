using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FAControl.Common;
using FAControl.Models;
using FAControl.Services;
using Serilog;

namespace FAControl.ViewModels;

/// <summary>
/// Registro de cobros: seleccionar préstamo activo → ver cuotas pendientes con
/// semáforo → capturar monto (con preview de cómo se distribuye) → registrar.
/// El recibo resultante se notifica con el evento PagoRegistrado (la View abre
/// la ventana de recibo — lógica de UI, no de negocio).
/// </summary>
public partial class CobrosViewModel : ObservableObject
{
    private static readonly CultureInfo CulturaRd = CultureInfo.GetCultureInfo("es-DO");

    private readonly PagoService _pagos;
    private readonly PrestamoService _prestamos;
    private readonly IDialogService _dialogos;
    private readonly NcfService _ncf;
    private IReadOnlyList<Cuota> _cuotasImpagas = [];

    public event Action<ReciboPago>? PagoRegistrado;

    /// <summary>
    /// "Ir al préstamo" (pedido del cliente 2026-09-14): abre el detalle del
    /// préstamo que se está cobrando. La navegación la resuelve MainViewModel.
    /// </summary>
    public event Action<long>? PrestamoSolicitado;

    /// <summary>El botón solo aparece a quien puede ver préstamos.</summary>
    public bool PuedeIrAlPrestamo => SesionActual.EsAdmin || SesionActual.TienePermiso(Permisos.Prestamos);

    [RelayCommand]
    private void IrAlPrestamo()
    {
        if (PrestamoSeleccionado is { } prestamo)
            PrestamoSolicitado?.Invoke(prestamo.Id);
    }

    public CobrosViewModel(PagoService pagos, PrestamoService prestamos, IDialogService dialogos,
        NcfService ncf)
    {
        _pagos = pagos;
        _prestamos = prestamos;
        _dialogos = dialogos;
        _ncf = ncf;

        Metodos =
        [
            new Opcion<MetodoPago>(MetodoPago.Efectivo, Textos.De(MetodoPago.Efectivo)),
            new Opcion<MetodoPago>(MetodoPago.Transferencia, Textos.De(MetodoPago.Transferencia)),
            new Opcion<MetodoPago>(MetodoPago.Cheque, Textos.De(MetodoPago.Cheque)),
            new Opcion<MetodoPago>(MetodoPago.Otro, Textos.De(MetodoPago.Otro))
        ];
        _metodoSeleccionado = Metodos[0];
    }

    // ---------- Selección de préstamo ----------

    public ObservableCollection<PrestamoResumen> PrestamosActivos { get; } = [];
    public IReadOnlyList<Opcion<MetodoPago>> Metodos { get; }

    [ObservableProperty] private PrestamoResumen? _prestamoSeleccionado;
    [ObservableProperty] private bool _cargando;

    // ---------- Cuotas y captura ----------

    public ObservableCollection<CuotaFila> CuotasPendientes { get; } = [];
    public ObservableCollection<AplicacionFila> PreviewDistribucion { get; } = [];
    public ObservableCollection<PagoFila> PagosRecientes { get; } = [];

    [ObservableProperty] private string _montoTexto = string.Empty;
    /// <summary>
    /// Abono a capital (cliente 2026-07-17). Se autocompleta con el excedente
    /// sobre la próxima cuota, y el usuario puede cambiarlo a su antojo.
    /// </summary>
    [ObservableProperty] private string _abonoTexto = string.Empty;
    [ObservableProperty] private bool _esLiquidacion;
    [ObservableProperty] private Opcion<MetodoPago> _metodoSeleccionado;
    [ObservableProperty] private string _notas = string.Empty;
    /// <summary>
    /// Comprobante fiscal del cobro (pedido 2026-08-24). Igual que en "Nuevo
    /// préstamo": o se pega el e-NCF del Facturador Gratuito de la DGII, o se
    /// prende el switch y se toma el siguiente de la secuencia configurada.
    /// </summary>
    [ObservableProperty] private string _ncfTexto = string.Empty;
    /// <summary>
    /// Proximo comprobante que entregaria la secuencia, para mostrarlo como
    /// marcador dentro de la caja de NCF (pedido del cliente 2026-09-03).
    /// Cadena vacia cuando esta estancia no tiene secuencia configurada, esta
    /// apagada, vencio o se agoto: en ese caso la caja no muestra marcador.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HayNcfConfigurado))]
    [NotifyPropertyChangedFor(nameof(NcfSwitchTexto))]
    private string _ncfMarcador = string.Empty;

    /// <summary>
    /// Hay una secuencia de la que tomar el proximo comprobante. Cuando es
    /// false el switch se apaga Y se deshabilita: prenderlo solo conseguiria
    /// que la operacion fallara al final con "esta estancia no tiene secuencia
    /// configurada", que es un error que conviene no dejar llegar tan tarde.
    /// </summary>
    public bool HayNcfConfigurado => NcfMarcador.Length > 0;

    /// <summary>Texto del switch: nombra el numero exacto que se va a usar.</summary>
    public string NcfSwitchTexto => HayNcfConfigurado
        ? $"Usar el comprobante {NcfMarcador}"
        : "No hay secuencia de comprobantes configurada (Configuración → Comprobante fiscal)";

    /// <summary>
    /// Si la secuencia dejo de estar disponible (se apago, vencio, se agoto o
    /// se cambio de estancia), el switch no puede quedar prendido apuntando a
    /// un talonario que ya no existe.
    /// </summary>
    partial void OnNcfMarcadorChanged(string value)
    {
        if (value.Length == 0)
            NcfDeSecuencia = false;
    }

    [ObservableProperty] private bool _ncfDeSecuencia;
    [ObservableProperty] private string _mensajeValidacion = string.Empty;
    [ObservableProperty] private bool _tienePreview;
    [ObservableProperty] private decimal _deudaTotal;
    [ObservableProperty] private decimal _saldoProximaCuota;
    [ObservableProperty] private decimal _montoLiquidacion;
    [ObservableProperty] private bool _tienePrestamo;

    /// <summary>
    /// Al prender el switch, el NCF escrito a mano se borra. El servicio ya lo
    /// ignora (AsignarNcfAuto manda), asi que dejarlo a la vista haria creer
    /// que se va a usar ese numero. Mismo criterio que pidio el cliente el
    /// 2026-08-02 para la secuencia de Configuracion.
    /// </summary>
    partial void OnNcfDeSecuenciaChanged(bool value)
    {
        if (value)
            NcfTexto = string.Empty;
    }

    partial void OnPrestamoSeleccionadoChanged(PrestamoResumen? value) =>
        _ = CargarCuotasAsync(); // fire-and-forget: CargarCuotasAsync captura sus propias excepciones

    partial void OnMontoTextoChanged(string value)
    {
        AutocompletarAbono();
        RecalcularPreview();
    }

    partial void OnAbonoTextoChanged(string value)
    {
        // Solo recalcula; NO reautocompleta (respeta la edición manual)
        RecalcularPreview();
    }

    partial void OnEsLiquidacionChanged(bool value)
    {
        if (value)
        {
            MontoTexto = MontoLiquidacion.ToString("0.##", CulturaRd);
            AbonoTexto = string.Empty;   // la liquidación ya exonera el interés futuro
        }
        RecalcularPreview();
    }

    /// <summary>
    /// Cuando el monto recibido supera la próxima cuota, el excedente se sugiere
    /// como abono a capital. El usuario puede editarlo después.
    /// </summary>
    private void AutocompletarAbono()
    {
        if (EsLiquidacion || SaldoProximaCuota <= 0m)
            return;
        if (!decimal.TryParse(MontoTexto, NumberStyles.Number, CulturaRd, out var monto))
            return;

        var excedente = monto - SaldoProximaCuota;
        AbonoTexto = excedente > 0m ? excedente.ToString("0.##", CulturaRd) : string.Empty;
    }

    public async Task CargarAsync(long? preseleccionarPrestamoId = null)
    {
        try
        {
            Cargando = true;
            // Aislado por modo: PrestControl cobra préstamos personales;
            // AutoControl cobra créditos vehiculares. Nunca se mezclan.
            var resumenes = await _prestamos.ObtenerResumenesAsync(SesionActual.SoloVehicularesDelModo);
            PrestamosActivos.Clear();
            foreach (var resumen in resumenes.Where(r => r.Estado == EstadoPrestamo.Activo))
                PrestamosActivos.Add(resumen);

            PrestamoSeleccionado = preseleccionarPrestamoId is null
                ? PrestamoSeleccionado is null ? null : PrestamosActivos.FirstOrDefault(p => p.Id == PrestamoSeleccionado.Id)
                : PrestamosActivos.FirstOrDefault(p => p.Id == preseleccionarPrestamoId);

            await CargarPagosRecientesAsync();
            NcfMarcador = await _ncf.ProximoNcfAsync() ?? string.Empty;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Error cargando la pantalla de cobros");
            _dialogos.MostrarError("Cobros", $"No se pudo cargar la pantalla de cobros.\n\n{ex.Message}");
        }
        finally
        {
            Cargando = false;
        }
    }

    private async Task CargarCuotasAsync()
    {
        CuotasPendientes.Clear();
        PreviewDistribucion.Clear();
        _cuotasImpagas = [];
        TienePrestamo = PrestamoSeleccionado is not null;
        // El ViewModel vive toda la corrida y la sesión cambia: se relee siempre.
        OnPropertyChanged(nameof(PuedeIrAlPrestamo));
        TienePreview = false;
        MensajeValidacion = string.Empty;
        DeudaTotal = SaldoProximaCuota = MontoLiquidacion = 0m;
        EsLiquidacion = false;
        MontoTexto = string.Empty;
        AbonoTexto = string.Empty;

        if (PrestamoSeleccionado is null)
            return;

        try
        {
            var hoy = FechaNegocio.Hoy;
            var cuotas = await _prestamos.ObtenerCuotasAsync(PrestamoSeleccionado.Id);
            _cuotasImpagas = cuotas
                .Where(c => c.Estado is EstadoCuota.Pendiente or EstadoCuota.Vencida or EstadoCuota.EnMora)
                .OrderBy(c => c.NumeroCuota)
                .ToList();

            // PRÉSTAMO ABIERTO (2026-09-17): no tiene cuadro de cuotas pactado,
            // así que listar las doce proyectadas confunde. Se muestra SOLO la
            // que se está cobrando; el reparto y la liquidación siguen usando
            // todas (_cuotasImpagas), que es lo que el préstamo debe de verdad.
            var aMostrar = PrestamoSeleccionado.Metodo.EsAbiertoSinCuotas()
                ? _cuotasImpagas.Take(1)
                : _cuotasImpagas;
            foreach (var cuota in aMostrar)
                CuotasPendientes.Add(new CuotaFila(cuota, CuotaEstadoCalculator.Calcular(cuota, hoy)));

            DeudaTotal = _cuotasImpagas.Sum(c => c.SaldoPendiente);
            SaldoProximaCuota = _cuotasImpagas.FirstOrDefault()?.SaldoPendiente ?? 0m;
            MontoLiquidacion = PagoService.CalcularLiquidacion(_cuotasImpagas, hoy);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Error cargando cuotas del préstamo {Id}", PrestamoSeleccionado.Id);
            _dialogos.MostrarError("Cobros", $"No se pudieron cargar las cuotas.\n\n{ex.Message}");
        }
    }

    private async Task CargarPagosRecientesAsync()
    {
        var recientes = await _pagos.ObtenerRecientesAsync(15);
        PagosRecientes.Clear();
        foreach (var pago in recientes)
            PagosRecientes.Add(new PagoFila(pago));
    }

    /// <summary>
    /// En los métodos abiertos a abonos (2026-09-11), cómo quedan las cuotas
    /// que faltan después del abono. Vacío en los demás métodos.
    /// </summary>
    [ObservableProperty] private string _avisoReprogramacion = string.Empty;

    /// <summary>La leyenda bajo el abono cambia con el método: no hace lo mismo en todos.</summary>
    public string AyudaAbonoTexto => PrestamoSeleccionado?.Metodo switch
    {
        MetodoAmortizacion.CapitalDiferidoAbierto =>
            "Baja el saldo: las cuotas que faltan se recalculan con el mismo plazo y bajan desde el mes siguiente.",
        MetodoAmortizacion.FrancesAbierto =>
            "Préstamo abierto: el abono baja el capital pendiente, y con él el interés de los " +
            "meses que siguen y el capital que queda para el final.",
        _ => "Se aplica al capital de las próximas cuotas y exonera su interés."
    };

    private void RecalcularPreview()
    {
        PreviewDistribucion.Clear();
        TienePreview = false;
        MensajeValidacion = string.Empty;
        AvisoReprogramacion = string.Empty;
        OnPropertyChanged(nameof(AyudaAbonoTexto));

        if (_cuotasImpagas.Count == 0 || string.IsNullOrWhiteSpace(MontoTexto))
        {
            RegistrarCommand.NotifyCanExecuteChanged();
            return;
        }

        try
        {
            var abono = ParsearAbono();
            List<AplicacionPago> aplicaciones;
            if (EsLiquidacion)
                aplicaciones = PagoService.DistribuirLiquidacion(_cuotasImpagas, FechaNegocio.Hoy);
            else if (abono > 0m)
                // Un solo camino para el abono en todos los métodos (2026-10-02):
                // el monto base paga las cuotas como siempre y el abono baja el
                // capital, reprogramando lo que falta.
                aplicaciones = PreviewAbierto(ParsearMonto() - abono, abono);
            else
                aplicaciones = PagoService.DistribuirPago(ParsearMonto(), _cuotasImpagas);

            foreach (var aplicacion in aplicaciones)
                PreviewDistribucion.Add(new AplicacionFila(aplicacion));
            TienePreview = true;
        }
        catch (ArgumentException ex)
        {
            MensajeValidacion = ex.Message;
        }

        RegistrarCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    /// Vista previa del abono en un método abierto. Trabaja sobre COPIAS de las
    /// cuotas: el reparto las modifica en memoria y la pantalla tiene que poder
    /// recalcular a cada tecla sin arrastrar lo de la tecla anterior.
    /// </summary>
    private List<AplicacionPago> PreviewAbierto(decimal montoBase, decimal abono)
    {
        var p = PrestamoSeleccionado!;
        var copias = _cuotasImpagas.Select(c => new Cuota
        {
            Id = c.Id, PrestamoId = c.PrestamoId, NumeroCuota = c.NumeroCuota,
            FechaVencimiento = c.FechaVencimiento, Capital = c.Capital, Interes = c.Interes,
            MontoTotal = c.MontoTotal, SaldoDespues = c.SaldoDespues, MontoPagado = c.MontoPagado,
            CapitalPagado = c.CapitalPagado, Estado = c.Estado
        }).ToList();

        var hoy = FechaNegocio.Hoy;
        var distribucion = ReprogramacionAbierta.DistribuirConAbono(montoBase, abono, copias, hoy);
        var cambios = ReprogramacionAbierta.Reprogramar(p.Metodo, p.MontoCapital, p.TasaInteres,
            p.PlazoCuotas, p.Modalidad, p.CuotaInicioCapital, copias, distribucion);

        var reprogramadas = cambios
            .Where(r => r.Cuota.Id != distribucion.CuotaDelAbono.Id && r.Estado != EstadoCuota.Cancelada)
            .ToList();
        var canceladas = cambios.Count(r => r.Estado == EstadoCuota.Cancelada);

        if (reprogramadas.Count > 0)
        {
            var proxima = reprogramadas[0];
            AvisoReprogramacion =
                $"Con el abono, la cuota {proxima.Cuota.NumeroCuota} pasa de " +
                $"RD$ {proxima.Cuota.MontoTotal.ToString("N2", CulturaRd)} a " +
                $"RD$ {proxima.MontoTotal.ToString("N2", CulturaRd)} " +
                $"({proxima.Interes.ToString("N2", CulturaRd)} de interés)." +
                (canceladas > 0
                    ? $" El préstamo termina {canceladas} cuota(s) antes."
                    : $" Se recalculan {reprogramadas.Count} cuota(s).");
        }
        else if (canceladas > 0)
        {
            AvisoReprogramacion = "Con el abono ya no queda capital en las cuotas que faltan: se cancelan.";
        }

        return distribucion.Aplicaciones;
    }

    private decimal ParsearMonto()
    {
        if (!decimal.TryParse(MontoTexto, NumberStyles.Number, CulturaRd, out var monto))
            throw new ArgumentException("Ingresa un monto válido (ej. 1,600.00).");
        return monto;
    }

    /// <summary>Abono a capital, 0 si está vacío. Valida que no supere el monto recibido.</summary>
    private decimal ParsearAbono()
    {
        if (string.IsNullOrWhiteSpace(AbonoTexto))
            return 0m;
        if (!decimal.TryParse(AbonoTexto, NumberStyles.Number, CulturaRd, out var abono) || abono < 0m)
            throw new ArgumentException("Ingresa un abono válido (o dejalo vacío).");
        if (abono > ParsearMonto())
            throw new ArgumentException("El abono no puede ser mayor que el monto recibido.");
        return abono;
    }

    // ---------- Atajos ----------

    [RelayCommand]
    private void UsarCuotaCompleta()
    {
        EsLiquidacion = false;
        MontoTexto = SaldoProximaCuota.ToString("0.##", CulturaRd);
    }

    [RelayCommand]
    private void UsarLiquidacion() => EsLiquidacion = true;

    // ---------- Registro ----------

    private bool PuedeRegistrar() => TienePreview && PrestamoSeleccionado is not null;

    [RelayCommand(CanExecute = nameof(PuedeRegistrar))]
    private async Task RegistrarAsync()
    {
        if (PrestamoSeleccionado is null)
            return;

        try
        {
            var abono = EsLiquidacion ? 0m : ParsearAbono();
            // El monto base (a cuotas) es el recibido menos lo que va como abono
            var montoBase = EsLiquidacion ? MontoLiquidacion : ParsearMonto() - abono;

            var solicitud = new SolicitudPago(
                PrestamoSeleccionado.Id,
                montoBase,
                MetodoSeleccionado.Valor,
                string.IsNullOrWhiteSpace(Notas) ? null : Notas.Trim(),
                EsLiquidacion,
                abono,
                Ncf: string.IsNullOrWhiteSpace(NcfTexto) ? null : NcfTexto.Trim(),
                AsignarNcfAuto: NcfDeSecuencia);

            var resultado = await _pagos.RegistrarPagoAsync(solicitud);

            if (resultado.PrestamoQuedoPagado)
                _dialogos.Informar("Préstamo saldado",
                    $"Con este cobro el préstamo {PrestamoSeleccionado.Codigo} quedó completamente pagado.");

            Notas = string.Empty;
            // El comprobante se limpia siempre: un NCF se consume una sola vez,
            // y dejarlo escrito invitaria a mandar el mismo al proximo cobro
            // (uq_pago_ncf lo rechazaria, pero el error saldria tarde y feo).
            NcfTexto = string.Empty;
            NcfDeSecuencia = false;
            PagoRegistrado?.Invoke(resultado.Recibo);
            await CargarAsync(resultado.PrestamoQuedoPagado ? null : PrestamoSeleccionado?.Id);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Error registrando el cobro");
            _dialogos.MostrarError("Registrar pago", $"No se pudo registrar el pago.\n\n{ex.Message}");
        }
    }

    // ---------- Anular un cobro (052) ----------

    /// <summary>
    /// Anula el cobro al que pertenece la fila: revierte las cuotas y el
    /// préstamo al estado anterior y deja el cobro como anulado en el Historial.
    /// Después la clienta registra el cobro correcto con el monto bien escrito.
    /// </summary>
    [RelayCommand]
    private async Task AnularCobroAsync(PagoFila? fila)
    {
        if (fila?.CobroId is not { } cobroId)
        {
            // Pago anterior a la actualización (sin cobro guardado): no se puede anular por aquí.
            _dialogos.Informar("Anular cobro",
                "Este pago es anterior a la actualización y no se puede anular desde aquí. " +
                "Para corregirlo, llámame (tu desarrollador) antes de tocar nada.");
            return;
        }
        if (!fila.SePuedeAnular)
        {
            _dialogos.MostrarError("Anular cobro", "No tienes permiso para anular cobros.");
            return;
        }

        var motivo = _dialogos.PedirTexto("Anular cobro",
            $"Vas a ANULAR el cobro del recibo {fila.NumeroRecibo} " +
            $"(RD$ {fila.MontoPagado.ToString("N2", CulturaRd)} — {fila.ClienteNombre}).\n\n" +
            "El préstamo y sus cuotas vuelven a como estaban ANTES de este cobro. " +
            "El cobro queda guardado como ANULADO en el Historial (no se borra).\n\n" +
            "Escribe el motivo (por qué lo anulas):");
        if (string.IsNullOrWhiteSpace(motivo))
            return;

        try
        {
            var resultado = await _pagos.AnularCobroAsync(cobroId, motivo.Trim());
            _dialogos.Informar("Cobro anulado",
                $"Listo. Se anuló el cobro del préstamo {resultado.PrestamoCodigo} por " +
                $"RD$ {resultado.MontoAnulado.ToString("N2", CulturaRd)}.\n\n" +
                "Ahora registra el cobro correcto con el monto bien escrito.");
            await CargarAsync(PrestamoSeleccionado?.Id);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Error anulando el cobro {CobroId}", cobroId);
            _dialogos.MostrarError("Anular cobro", $"No se pudo anular el cobro.\n\n{ex.Message}");
        }
    }
}
