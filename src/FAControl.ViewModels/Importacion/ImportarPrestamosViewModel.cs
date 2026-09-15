using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FAControl.Common;
using FAControl.Models;
using FAControl.Services;
using FAControl.Services.Importacion;
using Serilog;

namespace FAControl.ViewModels.Importacion;

/// <summary>
/// Importar préstamos (pedido del cliente 2026-09-14).
///
/// FLUJO. El usuario elige el tipo de archivo (PDF, Word, Excel o Foto), el
/// sistema lee el documento y llena los campos. Si el documento trae varios
/// clientes, se revisan de a uno: los contadores dicen cuántos clientes faltan
/// y cuántos préstamos tiene el que está en pantalla. Cada campo dudoso lleva
/// su ⚠ y cada campo vacío su ⓘ; "Registrar" no se habilita hasta que no quede
/// ninguno que bloquee.
///
/// Si el documento traía solo el préstamo, los campos del cliente vienen vacíos
/// y se llenan acá mismo.
/// </summary>
public sealed partial class ImportarPrestamosViewModel : ObservableObject
{
    private readonly ImportacionService _importacion;
    private readonly ContratoService _contratos;
    private readonly IDialogService _dialogos;
    private readonly IAutorizadorAdmin _autorizador;

    public ImportarPrestamosViewModel(ImportacionService importacion, ContratoService contratos,
        IDialogService dialogos, IAutorizadorAdmin autorizador, ExpedienteViewModel expediente)
    {
        _importacion = importacion;
        _contratos = contratos;
        _dialogos = dialogos;
        _autorizador = autorizador;
        Expediente = expediente;

        Metodos = [.. Enum.GetValues<MetodoAmortizacion>().Select(m => new Opcion<MetodoAmortizacion>(m, Textos.De(m)))];
        Modalidades = [.. Enum.GetValues<Modalidad>().Select(m => new Opcion<Modalidad>(m, Textos.De(m)))];
    }

    /// <summary>
    /// Vista previa de contratos (2026-09-14): los préstamos registrados del
    /// cliente, para elegir con casillas cuáles contratos se imprimen.
    /// </summary>
    public event Action<IReadOnlyList<ContratoParaImprimir>>? ContratosSolicitados;

    /// <summary>Donde se archivan los contratos impresos de un préstamo ya registrado.</summary>
    public ExpedienteViewModel Expediente { get; }

    public IReadOnlyList<Opcion<MetodoAmortizacion>> Metodos { get; }
    public IReadOnlyList<Opcion<Modalidad>> Modalidades { get; }

    public ObservableCollection<ClienteImportacionVm> Clientes { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TieneDocumento), nameof(ContadorClientesTexto), nameof(RestantesTexto))]
    [NotifyCanExecuteChangedFor(nameof(ClienteAnteriorCommand), nameof(ClienteSiguienteCommand),
        nameof(RegistrarCommand), nameof(OmitirCommand), nameof(ImprimirContratosCommand),
        nameof(AgregarPrestamoCommand))]
    private ClienteImportacionVm? _clienteActual;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ContadorPrestamosTexto))]
    [NotifyCanExecuteChangedFor(nameof(PrestamoAnteriorCommand), nameof(PrestamoSiguienteCommand),
        nameof(QuitarPrestamoCommand), nameof(ImprimirContratosCommand))]
    private PrestamoImportacionVm? _prestamoActual;

    [ObservableProperty] private bool _ocupado;
    [ObservableProperty] private string _documentoTexto = string.Empty;
    [ObservableProperty] private bool _desdeOcr;
    /// <summary>Qué salió de comparar los dos lectores de texto de la foto.</summary>
    [ObservableProperty] private string? _avisoLectura;
    [ObservableProperty] private string _nombreArchivo = string.Empty;

    public bool TieneDocumento => Clientes.Count > 0;

    // ---------- Contadores (pedido: clientes que faltan y préstamos del cliente) ----------

    public int IndiceCliente => ClienteActual is null ? -1 : Clientes.IndexOf(ClienteActual);
    public int IndicePrestamo => PrestamoActual is null || ClienteActual is null ? -1 : ClienteActual.Prestamos.IndexOf(PrestamoActual);

    public string ContadorClientesTexto => ClienteActual is null ? string.Empty
        : $"Cliente {IndiceCliente + 1} de {Clientes.Count}";

    public string RestantesTexto
    {
        get
        {
            var faltan = Clientes.Count(c => !c.Registrado && !c.Omitido);
            return faltan switch
            {
                0 => "No queda ningún cliente por registrar",
                1 => "Falta 1 cliente por registrar",
                _ => $"Faltan {faltan} clientes por registrar"
            };
        }
    }

    public string ContadorPrestamosTexto => PrestamoActual is null || ClienteActual is null ? string.Empty
        : $"Préstamo {IndicePrestamo + 1} de {ClienteActual.Prestamos.Count} de este cliente";

    /// <summary>"Faltan 3 datos por llenar o confirmar" / "Listo para registrar".</summary>
    public string EstadoRegistroTexto => ClienteActual switch
    {
        null => string.Empty,
        { Registrado: true } => "Este cliente ya se registró.",
        { Omitido: true } => "Este cliente se omitió: no se va a registrar.",
        { Listo: true } => "Todo en orden: listo para registrar.",
        { } c => c.Pendientes == 1
            ? "Falta 1 dato por llenar o confirmar (mira los avisos ⚠ y ⓘ)."
            : $"Faltan {c.Pendientes} datos por llenar o confirmar (mira los avisos ⚠ y ⓘ)."
    };

    // ==================================================================
    // Leer un documento
    // ==================================================================

    /// <summary>
    /// Hay algo en pantalla sin registrar: al importar otro archivo, la vista
    /// pregunta si se empieza de nuevo o se completa lo que ya está.
    /// </summary>
    public bool HayPendientes => Clientes.Any(c => !c.Registrado && !c.Omitido);

    /// <summary>"Completar este cliente" solo tiene sentido si todavía se puede editar.</summary>
    public bool PuedeCompletarActual => ClienteActual is { Registrado: false, Omitido: false };

    public string ClienteActualTexto => ClienteActual?.TituloTexto ?? string.Empty;

    /// <summary>La vista elige el archivo (y el modo, si ya había algo cargado); acá se lee.</summary>
    public async Task ImportarAsync(string ruta, FormatoImportacion formato,
        ModoImportacion modo = ModoImportacion.Nuevo, bool reemplazar = false)
    {
        if (modo == ModoImportacion.Nuevo && HayPendientes &&
            !_dialogos.Confirmar("Importar otro documento",
                "Hay clientes de este documento que todavía no se registraron. Si empiezas con otro documento, " +
                "se pierde lo que no registraste. ¿Seguir?"))
            return;
        if (modo == ModoImportacion.CompletarActual && !PuedeCompletarActual)
            modo = ModoImportacion.AgregarClientes;
        if (!TieneDocumento)
            modo = ModoImportacion.Nuevo;

        Ocupado = true;
        try
        {
            var resultado = await _importacion.LeerAsync(ruta, formato);
            switch (modo)
            {
                case ModoImportacion.Nuevo:
                    Cargar(resultado);
                    break;
                case ModoImportacion.CompletarActual:
                    CompletarActual(resultado, reemplazar);
                    break;
                default:
                    AgregarClientes(resultado, reemplazar);
                    break;
            }
            foreach (var cliente in Clientes)
                await BuscarExistenteAsync(cliente);
            Refrescar();
        }
        catch (DocumentoNoReconocidoException ex)
        {
            _dialogos.MostrarError("No se pudo leer el documento", ex.Message);
        }
        catch (UnauthorizedAccessException ex)
        {
            _dialogos.MostrarError("Importar préstamos", ex.Message);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Importación: falló la lectura de {Ruta}", ruta);
            _dialogos.MostrarError("No se pudo leer el documento",
                $"Ocurrió un error inesperado al leer el archivo: {ex.Message}");
        }
        finally
        {
            Ocupado = false;
        }
    }

    private void Cargar(ResultadoImportacion resultado)
    {
        foreach (var c in Clientes)
            c.PropertyChanged -= ClienteCambio;
        Clientes.Clear();

        foreach (var ficha in resultado.Fichas)
            Clientes.Add(NuevoCliente(ficha, resultado.DesdeOcr));

        NombreArchivo = resultado.NombreArchivo;
        DesdeOcr = resultado.DesdeOcr;
        AvisoLectura = resultado.AvisoLectura;
        DocumentoTexto = DescribirDocumento(resultado);

        ClienteActual = Clientes.FirstOrDefault();
        PrestamoActual = ClienteActual?.Prestamos.FirstOrDefault();
    }

    private ClienteImportacionVm NuevoCliente(FichaImportada ficha, bool desdeOcr)
    {
        ClienteImportacionVm? clienteVm = null;
        clienteVm = new ClienteImportacionVm(ficha, desdeOcr, () => AlCambiar(clienteVm));
        foreach (var p in ficha.Prestamos)
            clienteVm.Prestamos.Add(NuevoPrestamo(clienteVm, p, desdeOcr));
        clienteVm.PropertyChanged += ClienteCambio;
        return clienteVm;
    }

    private PrestamoImportacionVm NuevoPrestamo(ClienteImportacionVm cliente, PrestamoLeido p, bool desdeOcr) =>
        new(p, desdeOcr, () => AlCambiar(cliente), Metodos, Modalidades);

    private static string DescribirDocumento(ResultadoImportacion r) =>
        $"{r.NombreArchivo}  ·  {NombreTipo(r.Tipo)}  ·  " +
        $"{r.Fichas.Count} cliente(s), {r.Fichas.Sum(f => f.Prestamos.Count)} préstamo(s)";

    /// <summary>Anota el segundo archivo en el encabezado y en el origen que se guarda al registrar.</summary>
    private void SumarDocumento(ResultadoImportacion resultado)
    {
        if (!NombreArchivo.Split(" + ").Contains(resultado.NombreArchivo))
            NombreArchivo = $"{NombreArchivo} + {resultado.NombreArchivo}";
        DesdeOcr |= resultado.DesdeOcr;
        if (resultado.AvisoLectura is { } aviso)
            AvisoLectura = AvisoLectura is null ? $"{resultado.NombreArchivo}: {aviso}" : $"{AvisoLectura}{Environment.NewLine}{resultado.NombreArchivo}: {aviso}";
        DocumentoTexto = $"{DocumentoTexto}{Environment.NewLine}+ {DescribirDocumento(resultado)}";
    }

    /// <summary>
    /// COMPLETAR EL CLIENTE EN PANTALLA con otro archivo (pedido 2026-09-14): el
    /// cliente en un documento y el préstamo en otro, o una foto con lo que al
    /// PDF le faltaba. De ese archivo se toma la ficha con la misma cédula, o la
    /// primera. Sus datos del cliente llenan lo vacío (o reemplazan, si el usuario
    /// lo pidió); su primer préstamo completa el préstamo en pantalla y los demás
    /// se agregan. Si el archivo traía más clientes, se suman a la lista.
    /// </summary>
    private void CompletarActual(ResultadoImportacion resultado, bool reemplazar)
    {
        var cliente = ClienteActual!;
        var cedula = LectorValores.Cedula(cliente.Cedula)?.Valor;
        var ficha = resultado.Fichas.FirstOrDefault(f =>
                        cedula is not null && LectorValores.Cedula(f.Cliente.Cedula ?? string.Empty)?.Valor == cedula)
                    ?? resultado.Fichas[0];

        cliente.Completar(ficha, resultado.DesdeOcr, reemplazar);

        var prestamos = ficha.Prestamos.Where(p => !p.EstaVacio).ToList();
        if (prestamos.Count > 0)
        {
            var destino = PrestamoActual is { Editable: true } actual && cliente.Prestamos.Contains(actual)
                ? actual
                : cliente.Prestamos.FirstOrDefault(p => p.Editable);
            if (destino is not null)
            {
                destino.Completar(prestamos[0], resultado.DesdeOcr, reemplazar);
                prestamos.RemoveAt(0);
            }
            foreach (var p in prestamos)
                cliente.Prestamos.Add(NuevoPrestamo(cliente, p, resultado.DesdeOcr));
            PrestamoActual = destino ?? cliente.Prestamos.LastOrDefault();
        }

        var otros = resultado.Fichas.Where(f => !ReferenceEquals(f, ficha)).ToList();
        foreach (var f in otros)
            Clientes.Add(NuevoCliente(f, resultado.DesdeOcr));

        SumarDocumento(resultado);
        AlCambiar(cliente);

        if (otros.Count > 0)
            _dialogos.Informar("Completar con otro archivo",
                $"Se completó a {cliente.TituloTexto} con {resultado.NombreArchivo}. Ese archivo traía " +
                $"{otros.Count} cliente(s) más: se agregaron al final de la lista.");
    }

    /// <summary>
    /// AGREGAR los clientes de otro archivo a la lista. Si alguno tiene la misma
    /// cédula que un cliente que todavía no se registró, no se duplica: se
    /// completa ese cliente.
    /// </summary>
    private void AgregarClientes(ResultadoImportacion resultado, bool reemplazar)
    {
        ClienteImportacionVm? primero = null;
        foreach (var ficha in resultado.Fichas)
        {
            var cedula = LectorValores.Cedula(ficha.Cliente.Cedula ?? string.Empty)?.Valor;
            var mismo = cedula is null ? null : Clientes.FirstOrDefault(c =>
                !c.Registrado && !c.Omitido && LectorValores.Cedula(c.Cedula)?.Valor == cedula);
            if (mismo is not null)
            {
                mismo.Completar(ficha, resultado.DesdeOcr, reemplazar);
                foreach (var p in ficha.Prestamos.Where(p => !p.EstaVacio))
                {
                    if (mismo.Prestamos.FirstOrDefault(x => x.Editable && x.SinDatosEnElDocumento) is { } vacio)
                        vacio.Completar(p, resultado.DesdeOcr, reemplazar);
                    else
                        mismo.Prestamos.Add(NuevoPrestamo(mismo, p, resultado.DesdeOcr));
                }
                primero ??= mismo;
                AlCambiar(mismo);
            }
            else
            {
                var nuevo = NuevoCliente(ficha, resultado.DesdeOcr);
                Clientes.Add(nuevo);
                primero ??= nuevo;
            }
        }

        SumarDocumento(resultado);
        if (primero is not null)
        {
            ClienteActual = primero;
            PrestamoActual = primero.Prestamos.FirstOrDefault();
        }
    }

    private static string NombreTipo(TipoDocumentoImportado tipo) => tipo switch
    {
        TipoDocumentoImportado.PlantillaExcel => "Plantilla de Excel",
        TipoDocumentoImportado.FichasDeClientes => "Fichas de clientes",
        TipoDocumentoImportado.PagareNotarial => "Pagaré notarial",
        TipoDocumentoImportado.Pagare => "Pagaré",
        _ => "Tabla de amortización (sin datos del cliente)"
    };

    /// <summary>
    /// Busca en FAControl un cliente con esa cédula. Se llama al importar y
    /// cada vez que la cédula queda completa.
    /// </summary>
    private async Task BuscarExistenteAsync(ClienteImportacionVm cliente)
    {
        if (cliente.Registrado)
            return;
        try
        {
            cliente.Existente = LectorValores.Cedula(cliente.Cedula) is { Duda: null } or { Valor.Length: 13 }
                ? await _importacion.BuscarClienteAsync(cliente.Cedula)
                : null;
        }
        catch (Exception ex)
        {
            // Si la base no responde, se sigue: al registrar se vuelve a buscar.
            Log.Warning(ex, "Importación: no se pudo buscar la cédula {Cedula}", cliente.Cedula);
        }
    }

    private void ClienteCambio(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (sender is ClienteImportacionVm c && e.PropertyName == nameof(ClienteImportacionVm.Cedula))
            _ = BuscarYRefrescarAsync(c);
    }

    private async Task BuscarYRefrescarAsync(ClienteImportacionVm c)
    {
        await BuscarExistenteAsync(c);
        Refrescar();
    }

    private void AlCambiar(ClienteImportacionVm? cliente)
    {
        cliente?.PrestamosCambiaron();
        Refrescar();
    }

    private void Refrescar()
    {
        OnPropertyChanged(nameof(TieneDocumento));
        OnPropertyChanged(nameof(HayPendientes));
        OnPropertyChanged(nameof(PuedeCompletarActual));
        OnPropertyChanged(nameof(ContadorClientesTexto));
        OnPropertyChanged(nameof(RestantesTexto));
        OnPropertyChanged(nameof(ContadorPrestamosTexto));
        OnPropertyChanged(nameof(EstadoRegistroTexto));
        RegistrarCommand.NotifyCanExecuteChanged();
        ImprimirContratosCommand.NotifyCanExecuteChanged();
        CancelarCommand.NotifyCanExecuteChanged();
    }

    partial void OnClienteActualChanged(ClienteImportacionVm? value)
    {
        PrestamoActual = value?.Prestamos.FirstOrDefault();
        OnPropertyChanged(nameof(EstadoRegistroTexto));
        OnPropertyChanged(nameof(PuedeCompletarActual));
        OnPropertyChanged(nameof(ClienteActualTexto));
    }

    // ==================================================================
    // Plantilla
    // ==================================================================

    public void GuardarPlantilla(string ruta)
    {
        try
        {
            PlantillaImportacion.Crear(ruta);
            _dialogos.Informar("Plantilla guardada",
                $"La plantilla quedó en:{Environment.NewLine}{ruta}{Environment.NewLine}{Environment.NewLine}" +
                "Llénala en Excel (la hoja \"Cómo llenar\" explica cada columna) y después impórtala con el botón Excel.");
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Importación: no se pudo crear la plantilla en {Ruta}", ruta);
            _dialogos.MostrarError("No se pudo guardar la plantilla",
                $"{ex.Message}{Environment.NewLine}Si el archivo está abierto en Excel, ciérralo y vuelve a intentar.");
        }
    }

    // ==================================================================
    // Navegación
    // ==================================================================

    private bool HayClienteAnterior() => IndiceCliente > 0;
    private bool HayClienteSiguiente() => IndiceCliente >= 0 && IndiceCliente < Clientes.Count - 1;

    [RelayCommand(CanExecute = nameof(HayClienteAnterior))]
    private void ClienteAnterior() => ClienteActual = Clientes[IndiceCliente - 1];

    [RelayCommand(CanExecute = nameof(HayClienteSiguiente))]
    private void ClienteSiguiente() => ClienteActual = Clientes[IndiceCliente + 1];

    private bool HayPrestamoAnterior() => IndicePrestamo > 0;
    private bool HayPrestamoSiguiente() =>
        ClienteActual is not null && IndicePrestamo >= 0 && IndicePrestamo < ClienteActual.Prestamos.Count - 1;

    [RelayCommand(CanExecute = nameof(HayPrestamoAnterior))]
    private void PrestamoAnterior() => PrestamoActual = ClienteActual!.Prestamos[IndicePrestamo - 1];

    [RelayCommand(CanExecute = nameof(HayPrestamoSiguiente))]
    private void PrestamoSiguiente() => PrestamoActual = ClienteActual!.Prestamos[IndicePrestamo + 1];

    [RelayCommand]
    private void ConfirmarCampoCliente(string campo) => ClienteActual?.Confirmar(campo);

    [RelayCommand]
    private void ConfirmarCampoPrestamo(string campo) => PrestamoActual?.Confirmar(campo);

    private bool ClienteEditable() => ClienteActual is { Registrado: false, Omitido: false };

    /// <summary>Un préstamo más para este cliente, cargado a mano.</summary>
    [RelayCommand(CanExecute = nameof(ClienteEditable))]
    private void AgregarPrestamo()
    {
        var cliente = ClienteActual!;
        var nuevo = NuevoPrestamo(cliente, new PrestamoLeido { Modalidad = Modalidad.Mensual }, false);
        cliente.Prestamos.Add(nuevo);
        PrestamoActual = nuevo;
        AlCambiar(cliente);
    }

    private bool PuedeQuitarPrestamo() =>
        ClienteEditable() && PrestamoActual is { Editable: true } && ClienteActual!.Prestamos.Count > 1;

    [RelayCommand(CanExecute = nameof(PuedeQuitarPrestamo))]
    private void QuitarPrestamo()
    {
        var cliente = ClienteActual!;
        if (!_dialogos.Confirmar("Quitar préstamo", "¿Quitar este préstamo de la importación? No se registra."))
            return;
        var indice = IndicePrestamo;
        cliente.Prestamos.Remove(PrestamoActual!);
        PrestamoActual = cliente.Prestamos[Math.Min(indice, cliente.Prestamos.Count - 1)];
        AlCambiar(cliente);
    }

    // ==================================================================
    // Registrar
    // ==================================================================

    // ==================================================================
    // Cancelar (pedido 2026-09-14)
    // ==================================================================

    private bool PuedeCancelar() => TieneDocumento && !Ocupado;

    /// <summary>
    /// Limpia toda la pantalla para empezar de nuevo: para cuando se eligió el
    /// documento o la foto equivocada y ya hay medio formulario lleno. Lo que ya
    /// se registró queda guardado; solo se descarta lo que no.
    /// </summary>
    [RelayCommand(CanExecute = nameof(PuedeCancelar))]
    private void Cancelar()
    {
        var nl = Environment.NewLine;
        var registrados = Clientes.Count(c => c.Registrado);
        if (HayPendientes &&
            !_dialogos.Confirmar("Cancelar importación",
                $"Se van a limpiar todos los campos y se descarta lo que no se registró.{nl}{nl}" +
                (registrados > 0 ? $"Los {registrados} cliente(s) que ya registraste quedan guardados.{nl}{nl}" : string.Empty) +
                "¿Cancelar la importación?"))
            return;

        Limpiar();
    }

    private void Limpiar()
    {
        foreach (var c in Clientes)
            c.PropertyChanged -= ClienteCambio;
        Clientes.Clear();
        ClienteActual = null;
        PrestamoActual = null;
        NombreArchivo = string.Empty;
        DocumentoTexto = string.Empty;
        DesdeOcr = false;
        AvisoLectura = null;
        Refrescar();
        OnPropertyChanged(nameof(EstadoRegistroTexto));
    }

    private bool PuedeRegistrar() => ClienteActual is { Registrado: false, Omitido: false, Listo: true } && !Ocupado;

    [RelayCommand(CanExecute = nameof(PuedeRegistrar))]
    private async Task RegistrarAsync()
    {
        var cliente = ClienteActual!;
        var codigos = await RegistrarClienteAsync(cliente, "Registrar");
        if (codigos is null)
            return;

        var siguiente = SiguientePendiente();
        _dialogos.Informar("Registrado",
            $"{cliente.TituloTexto}: {string.Join(", ", codigos)}." +
            (siguiente is null ? $"{Environment.NewLine}{Environment.NewLine}Ya no queda ningún cliente por registrar."
                               : $"{Environment.NewLine}{Environment.NewLine}Sigue {siguiente.TituloTexto}."));
        if (siguiente is not null)
            ClienteActual = siguiente;
    }

    /// <summary>
    /// Registra al cliente y sus préstamos pendientes: confirma, pide la
    /// autorización de administrador si hace falta, y marca todo como
    /// registrado. Lo usan Registrar e Imprimir contratos (pedido 2026-09-14:
    /// la importación de un cliente termina con cualquiera de los dos).
    /// </summary>
    /// <returns>Los códigos creados, o null si no se registró nada.</returns>
    private async Task<IReadOnlyList<string>?> RegistrarClienteAsync(ClienteImportacionVm cliente, string titulo,
        string? motivoExtra = null)
    {
        var pendientes = cliente.Prestamos.Where(p => p.Editable).ToList();
        if (pendientes.Count == 0)
            return [];

        var nuevos = pendientes.Select(p => p.ANuevoPrestamo()).ToList();

        // Pedido 2026-09-14: un préstamo idéntico a uno que el cliente ya tiene
        // (lo típico: importar dos veces el mismo papel) se avisa, y se elige
        // sobrescribirlo o cancelar.
        IReadOnlyDictionary<int, long>? reemplazos = null;
        try
        {
            var duplicados = await _importacion.BuscarDuplicadosAsync(cliente.Cedula, nuevos);
            if (duplicados.Count > 0)
            {
                reemplazos = PreguntarPorDuplicados(cliente, nuevos, duplicados);
                if (reemplazos is null)
                    return null;
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Importación: no se pudieron buscar duplicados de {Cliente}", cliente.TituloTexto);
            _dialogos.MostrarError(titulo, $"No se pudo comprobar si los préstamos ya existen: {ex.Message}");
            return null;
        }

        var total = nuevos.Sum(p => p.MontoCapital);
        if (!_dialogos.Confirmar(titulo,
                (motivoExtra is null ? string.Empty : motivoExtra + Environment.NewLine + Environment.NewLine) +
                $"Se va a registrar a {cliente.TituloTexto} con {pendientes.Count} préstamo(s) por un total de " +
                $"RD$ {total.ToString("N2", Textos.CulturaRd)}.{Environment.NewLine}{Environment.NewLine}" +
                (cliente.EsExistente ? "El cliente ya existe: solo se le agregan los préstamos." : "Se crea el cliente nuevo.") +
                (reemplazos is { Count: > 0 }
                    ? $"{Environment.NewLine}Se sobrescribe(n) {reemplazos.Count} préstamo(s) que ya tenía (van a Reciclaje)."
                    : string.Empty) +
                $"{Environment.NewLine}{Environment.NewLine}¿Registrar?"))
            return null;

        Ocupado = true;
        try
        {
            // La misma regla que Nuevo Préstamo: sin permiso de autorizar, un administrador aprueba.
            AutorizacionPrestamo? autorizacion = null;
            if (!AutorizacionService.UsuarioActualPuedeAutorizar)
            {
                autorizacion = await _autorizador.PedirAsync(
                    $"{SesionActual.Nombre} está importando {pendientes.Count} préstamo(s) por " +
                    $"{total.ToString("N2", Textos.CulturaRd)} DOP para {cliente.TituloTexto}. " +
                    "Un administrador debe autorizarlo.");
                if (autorizacion is null)
                {
                    _dialogos.Informar(titulo, "No se registró nada: falta la autorización de un administrador.");
                    return null;
                }
            }

            var resultado = await _importacion.RegistrarAsync(cliente.ADatos(), nuevos, NombreArchivo,
                autorizacion, reemplazos: reemplazos);

            MarcarRegistrados(pendientes, resultado);
            cliente.Registrado = true;
            return [.. resultado.Prestamos.Select(p => p.Codigo)];
        }
        catch (RegistroImportacionParcialException ex)
        {
            // Lo que entró queda marcado (no editable) para que el reintento
            // registre SOLO lo que falta y no duplique préstamos.
            MarcarRegistrados(pendientes, ex.Parcial);
            await BuscarExistenteAsync(cliente);   // el cliente ya está en la base
            Log.Warning(ex, "Importación: registro parcial de {Cliente}", cliente.TituloTexto);
            _dialogos.MostrarError("No se pudo registrar todo", ex.Message);
            return null;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or UnauthorizedAccessException)
        {
            _dialogos.MostrarError("No se pudo registrar", ex.Message);
            return null;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Importación: falló el registro de {Cliente}", cliente.TituloTexto);
            _dialogos.MostrarError("No se pudo registrar", ex.Message);
            return null;
        }
        finally
        {
            Ocupado = false;
            Refrescar();
        }
    }

    /// <summary>
    /// Avisa de los préstamos duplicados y pregunta. Devuelve los reemplazos
    /// elegidos, o null si se cancela. Un existente con cobros NO se puede
    /// sobrescribir (decisión de Yuber, 2026-09-14): se perderían pagos y recibos.
    /// </summary>
    private IReadOnlyDictionary<int, long>? PreguntarPorDuplicados(ClienteImportacionVm cliente,
        IReadOnlyList<NuevoPrestamo> nuevos, IReadOnlyList<DuplicadoImportacion> duplicados)
    {
        var nl = Environment.NewLine;
        string Describir(DuplicadoImportacion d)
        {
            var p = nuevos[d.Indice];
            return $"• El préstamo {d.Indice + 1} de la importación (RD$ {p.MontoCapital.ToString("N2", Textos.CulturaRd)}, " +
                   $"{p.TasaInteresMensual.ToString("0.##", Textos.CulturaRd)}% {Textos.De(p.Modalidad).ToLowerInvariant()}, " +
                   $"{p.PlazoCuotas} cuotas, primer pago {p.FechaPrimerPago:dd/MM/yyyy}) es idéntico a {d.Codigo}" +
                   (d.SePuedeSobrescribir ? "." : $", que ya tiene {d.Cobros} cobro(s).");
        }

        var conCobros = duplicados.Where(d => !d.SePuedeSobrescribir).ToList();
        if (conCobros.Count > 0)
        {
            _dialogos.MostrarError("Préstamo duplicado",
                $"{cliente.TituloTexto} ya tiene en FAControl un préstamo idéntico:{nl}{nl}" +
                string.Join(nl, conCobros.Select(Describir)) + $"{nl}{nl}" +
                "No se puede sobrescribir un préstamo que ya tiene cobros: se perderían sus pagos y recibos. " +
                $"Se canceló el registro; no se guardó nada.{nl}{nl}" +
                "Si es el mismo préstamo, quítalo de la importación con \"Quitar este préstamo\" (u \"Omitir cliente\"). " +
                "Si es otro préstamo, revisa sus datos.");
            return null;
        }

        if (!SesionActual.EsAdmin && !SesionActual.TienePermiso(Permisos.PrestamosEliminar))
        {
            _dialogos.MostrarError("Préstamo duplicado",
                $"{cliente.TituloTexto} ya tiene en FAControl un préstamo idéntico:{nl}{nl}" +
                string.Join(nl, duplicados.Select(Describir)) + $"{nl}{nl}" +
                "Sobrescribirlo necesita el permiso de eliminar préstamos, y tu usuario no lo tiene. " +
                "Se canceló el registro; pídeselo a un administrador o quita ese préstamo de la importación.");
            return null;
        }

        var codigos = string.Join(", ", duplicados.Select(d => d.Codigo));
        if (!_dialogos.Confirmar("Préstamo duplicado",
                $"{cliente.TituloTexto} ya tiene en FAControl un préstamo idéntico:{nl}{nl}" +
                string.Join(nl, duplicados.Select(Describir)) + $"{nl}{nl}" +
                $"¿Sobrescribir {codigos}?{nl}{nl}" +
                $"Sí: {codigos} se elimina (queda 15 días en Reciclaje por si hay que restaurarlo) y se registra el importado en su lugar.{nl}" +
                "No: se cancela el registro y no se guarda nada."))
            return null;

        return duplicados.ToDictionary(d => d.Indice, d => d.PrestamoId);
    }

    private static void MarcarRegistrados(IReadOnlyList<PrestamoImportacionVm> pendientes, ResultadoRegistroImportacion resultado)
    {
        for (var i = 0; i < resultado.Prestamos.Count && i < pendientes.Count; i++)
        {
            pendientes[i].CodigoRegistrado = resultado.Prestamos[i].Codigo;
            pendientes[i].PrestamoIdRegistrado = resultado.Prestamos[i].PrestamoId;
        }
    }

    private ClienteImportacionVm? SiguientePendiente() =>
        Clientes.Skip(IndiceCliente + 1).Concat(Clientes.Take(IndiceCliente))
            .FirstOrDefault(c => !c.Registrado && !c.Omitido);

    [RelayCommand(CanExecute = nameof(ClienteEditable))]
    private void Omitir()
    {
        var cliente = ClienteActual!;
        if (!_dialogos.Confirmar("Omitir cliente", $"¿Omitir a {cliente.TituloTexto}? Sus préstamos no se registran."))
            return;
        cliente.Omitido = true;
        Refrescar();
        if (Clientes.FirstOrDefault(c => !c.Registrado && !c.Omitido) is { } siguiente)
            ClienteActual = siguiente;
    }

    // ==================================================================
    // Contratos
    // ==================================================================

    /// <summary>
    /// Se habilita apenas el cliente y sus préstamos tienen los datos
    /// necesarios, o si ya se registró.
    /// </summary>
    private bool PuedeImprimir() =>
        !Ocupado && ClienteActual is { Omitido: false } c && c.Prestamos.Count > 0 &&
        (c.Registrado || c.Listo);

    /// <summary>
    /// Imprimir contratos (pedido 2026-09-14): si el cliente todavía no se
    /// registró, se registra primero —el contrato sale con su código real y lo
    /// impreso queda en el expediente— y después se abre la vista previa de los
    /// tres contratos de sus préstamos, con casillas para elegir.
    /// </summary>
    [RelayCommand(CanExecute = nameof(PuedeImprimir))]
    private async Task ImprimirContratosAsync()
    {
        var cliente = ClienteActual!;
        if (!cliente.Registrado)
        {
            var codigos = await RegistrarClienteAsync(cliente, "Imprimir contratos",
                "Para imprimir los contratos, primero se registra el cliente con sus préstamos: así salen con su código y quedan guardados en el expediente.");
            if (codigos is null)
                return;
        }

        try
        {
            var contratos = new List<ContratoParaImprimir>();
            foreach (var p in cliente.Prestamos.Where(p => p.PrestamoIdRegistrado is not null))
            {
                var id = p.PrestamoIdRegistrado!.Value;
                contratos.Add(new ContratoParaImprimir(p.CodigoRegistrado!,
                    await _contratos.ArmarNotarialAsync(id), DuenoExpediente.DePrestamo(id)));
            }
            if (contratos.Count > 0)
                ContratosSolicitados?.Invoke(contratos);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Importación: no se pudieron armar los contratos");
            _dialogos.MostrarError("Contratos", $"No se pudieron armar los contratos: {ex.Message}");
            return;
        }

        // La importación de este cliente terminó: se pasa al siguiente
        if (SiguientePendiente() is { } siguiente)
            ClienteActual = siguiente;
    }

    partial void OnOcupadoChanged(bool value)
    {
        CancelarCommand.NotifyCanExecuteChanged();
        RegistrarCommand.NotifyCanExecuteChanged();
        ImprimirContratosCommand.NotifyCanExecuteChanged();
    }

    partial void OnPrestamoActualChanged(PrestamoImportacionVm? value)
    {
        ImprimirContratosCommand.NotifyCanExecuteChanged();
        QuitarPrestamoCommand.NotifyCanExecuteChanged();
    }
}
