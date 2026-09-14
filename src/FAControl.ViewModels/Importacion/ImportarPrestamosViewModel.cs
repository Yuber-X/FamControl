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

    /// <summary>Contratos a mostrar. Dueño null = borrador todavía sin registrar.</summary>
    public event Action<PagareNotarialImpreso, DuenoExpediente?>? ContratosSolicitados;

    /// <summary>Donde se archivan los contratos impresos de un préstamo ya registrado.</summary>
    public ExpedienteViewModel Expediente { get; }

    public IReadOnlyList<Opcion<MetodoAmortizacion>> Metodos { get; }
    public IReadOnlyList<Opcion<Modalidad>> Modalidades { get; }

    public ObservableCollection<ClienteImportacionVm> Clientes { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TieneDocumento), nameof(ContadorClientesTexto), nameof(RestantesTexto))]
    [NotifyCanExecuteChangedFor(nameof(ClienteAnteriorCommand), nameof(ClienteSiguienteCommand),
        nameof(RegistrarCommand), nameof(OmitirCommand), nameof(ImprimirContratosCommand),
        nameof(ImprimirTodosCommand), nameof(AgregarPrestamoCommand))]
    private ClienteImportacionVm? _clienteActual;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ContadorPrestamosTexto))]
    [NotifyCanExecuteChangedFor(nameof(PrestamoAnteriorCommand), nameof(PrestamoSiguienteCommand),
        nameof(QuitarPrestamoCommand), nameof(ImprimirContratosCommand))]
    private PrestamoImportacionVm? _prestamoActual;

    [ObservableProperty] private bool _ocupado;
    [ObservableProperty] private string _documentoTexto = string.Empty;
    [ObservableProperty] private bool _desdeOcr;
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

    /// <summary>La vista elige el archivo; acá se lee.</summary>
    public async Task ImportarAsync(string ruta, FormatoImportacion formato)
    {
        if (Clientes.Any(c => !c.Registrado && !c.Omitido) &&
            !_dialogos.Confirmar("Importar otro documento",
                "Hay clientes de este documento que todavía no se registraron. Si importas otro, se pierde " +
                "lo que no registraste. ¿Seguir?"))
            return;

        Ocupado = true;
        try
        {
            var resultado = await _importacion.LeerAsync(ruta, formato);
            Cargar(resultado);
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
        {
            ClienteImportacionVm? clienteVm = null;
            clienteVm = new ClienteImportacionVm(ficha, resultado.DesdeOcr, () => AlCambiar(clienteVm));
            foreach (var p in ficha.Prestamos)
                clienteVm.Prestamos.Add(new PrestamoImportacionVm(p, resultado.DesdeOcr,
                    () => AlCambiar(clienteVm), Metodos, Modalidades));
            clienteVm.PropertyChanged += ClienteCambio;
            Clientes.Add(clienteVm);
        }

        NombreArchivo = resultado.NombreArchivo;
        DesdeOcr = resultado.DesdeOcr;
        var prestamos = resultado.Fichas.Sum(f => f.Prestamos.Count);
        DocumentoTexto =
            $"{resultado.NombreArchivo}  ·  {NombreTipo(resultado.Tipo)}  ·  " +
            $"{resultado.Fichas.Count} cliente(s), {prestamos} préstamo(s)";

        ClienteActual = Clientes.FirstOrDefault();
        PrestamoActual = ClienteActual?.Prestamos.FirstOrDefault();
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
        OnPropertyChanged(nameof(ContadorClientesTexto));
        OnPropertyChanged(nameof(RestantesTexto));
        OnPropertyChanged(nameof(ContadorPrestamosTexto));
        OnPropertyChanged(nameof(EstadoRegistroTexto));
        RegistrarCommand.NotifyCanExecuteChanged();
        ImprimirContratosCommand.NotifyCanExecuteChanged();
        ImprimirTodosCommand.NotifyCanExecuteChanged();
    }

    partial void OnClienteActualChanged(ClienteImportacionVm? value)
    {
        PrestamoActual = value?.Prestamos.FirstOrDefault();
        OnPropertyChanged(nameof(EstadoRegistroTexto));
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
        var nuevo = new PrestamoImportacionVm(new PrestamoLeido { Modalidad = Modalidad.Mensual }, false,
            () => AlCambiar(cliente), Metodos, Modalidades);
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

    private bool PuedeRegistrar() => ClienteActual is { Registrado: false, Omitido: false, Listo: true } && !Ocupado;

    [RelayCommand(CanExecute = nameof(PuedeRegistrar))]
    private async Task RegistrarAsync()
    {
        var cliente = ClienteActual!;
        var pendientes = cliente.Prestamos.Where(p => p.Editable).ToList();
        if (pendientes.Count == 0)
            return;

        var total = pendientes.Sum(p => p.ANuevoPrestamo().MontoCapital);
        if (!_dialogos.Confirmar("Registrar",
                $"Se va a registrar a {cliente.TituloTexto} con {pendientes.Count} préstamo(s) por un total de " +
                $"RD$ {total.ToString("N2", Textos.CulturaRd)}.{Environment.NewLine}{Environment.NewLine}" +
                (cliente.EsExistente ? "El cliente ya existe: solo se le agregan los préstamos." : "Se crea el cliente nuevo.") +
                $"{Environment.NewLine}{Environment.NewLine}¿Registrar?"))
            return;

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
                    _dialogos.Informar("Registrar", "No se registró nada: falta la autorización de un administrador.");
                    return;
                }
            }

            var resultado = await _importacion.RegistrarAsync(cliente.ADatos(),
                [.. pendientes.Select(p => p.ANuevoPrestamo())], NombreArchivo, autorizacion);

            for (var i = 0; i < resultado.Prestamos.Count; i++)
            {
                pendientes[i].CodigoRegistrado = resultado.Prestamos[i].Codigo;
                pendientes[i].PrestamoIdRegistrado = resultado.Prestamos[i].PrestamoId;
            }
            cliente.Registrado = true;
            Refrescar();

            var siguiente = Clientes.Skip(IndiceCliente + 1).Concat(Clientes.Take(IndiceCliente))
                .FirstOrDefault(c => !c.Registrado && !c.Omitido);
            _dialogos.Informar("Registrado",
                $"{cliente.TituloTexto}: {string.Join(", ", resultado.Prestamos.Select(p => p.Codigo))}." +
                (siguiente is null ? $"{Environment.NewLine}{Environment.NewLine}Ya no queda ningún cliente por registrar."
                                   : $"{Environment.NewLine}{Environment.NewLine}Sigue {siguiente.TituloTexto}."));
            if (siguiente is not null)
                ClienteActual = siguiente;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or UnauthorizedAccessException)
        {
            _dialogos.MostrarError("No se pudo registrar", ex.Message);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Importación: falló el registro de {Cliente}", cliente.TituloTexto);
            _dialogos.MostrarError("No se pudo registrar", ex.Message);
        }
        finally
        {
            Ocupado = false;
            Refrescar();
        }
    }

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
    /// Se habilita apenas el préstamo tiene los datos necesarios (pedido del
    /// cliente), aunque todavía no se haya registrado. Registrado: el contrato
    /// real, con su código, y lo impreso queda en el expediente. Sin registrar:
    /// un borrador para revisarlo con el cliente.
    /// </summary>
    private bool PuedeImprimir() =>
        ClienteActual is not null && PrestamoActual is not null &&
        (PrestamoActual.CodigoRegistrado is not null ||
         (PrestamoActual.Listo && ValidadorImportacion.SePuedeRegistrar(ClienteActual.Hallazgos)));

    [RelayCommand(CanExecute = nameof(PuedeImprimir))]
    private async Task ImprimirContratosAsync() => await MostrarContratosAsync(ClienteActual!, PrestamoActual!);

    private bool PuedeImprimirTodos() =>
        ClienteActual is { Prestamos.Count: > 1 } c && c.Prestamos.All(p => p.CodigoRegistrado is not null);

    /// <summary>Los contratos de TODOS los préstamos del cliente, uno detrás del otro.</summary>
    [RelayCommand(CanExecute = nameof(PuedeImprimirTodos))]
    private async Task ImprimirTodosAsync()
    {
        foreach (var p in ClienteActual!.Prestamos)
            await MostrarContratosAsync(ClienteActual, p);
    }

    private async Task MostrarContratosAsync(ClienteImportacionVm cliente, PrestamoImportacionVm prestamo)
    {
        try
        {
            if (prestamo.PrestamoIdRegistrado is { } id)
            {
                var contrato = await _contratos.ArmarNotarialAsync(id);
                ContratosSolicitados?.Invoke(contrato, DuenoExpediente.DePrestamo(id));
                return;
            }

            var nuevo = prestamo.ANuevoPrestamo();
            var tabla = new AmortizacionService().Calcular(new ParametrosAmortizacion(
                nuevo.MontoCapital, nuevo.TasaInteresMensual, nuevo.PlazoCuotas, nuevo.Modalidad,
                nuevo.Metodo, nuevo.FechaPrimerPago, nuevo.CuotaInicioCapital));
            var datos = cliente.ADatos();
            var borrador = new Prestamo
            {
                Codigo = "BORRADOR",
                MontoCapital = nuevo.MontoCapital,
                TasaInteres = nuevo.TasaInteresMensual,
                PlazoCuotas = nuevo.PlazoCuotas,
                Modalidad = nuevo.Modalidad,
                MetodoAmortizacion = nuevo.Metodo,
                CuotaInicioCapital = nuevo.CuotaInicioCapital,
                FechaInicio = nuevo.FechaPrimerPago,
                Garantia = nuevo.Garantia,
                CreatedAtUtc = DateTime.UtcNow
            };
            var clienteBorrador = cliente.Existente ?? new Cliente
            {
                Cedula = datos.Cedula, Nombre = datos.Nombre, Apellido = datos.Apellido,
                Telefono = datos.Telefono, Direccion = datos.Direccion, Email = datos.Email
            };
            ContratosSolicitados?.Invoke(_contratos.ArmarNotarialBorrador(borrador, clienteBorrador, tabla), null);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Importación: no se pudieron armar los contratos");
            _dialogos.MostrarError("Contratos", $"No se pudieron armar los contratos: {ex.Message}");
        }
    }

    partial void OnOcupadoChanged(bool value) => RegistrarCommand.NotifyCanExecuteChanged();
    partial void OnPrestamoActualChanged(PrestamoImportacionVm? value)
    {
        ImprimirContratosCommand.NotifyCanExecuteChanged();
        QuitarPrestamoCommand.NotifyCanExecuteChanged();
    }
}
