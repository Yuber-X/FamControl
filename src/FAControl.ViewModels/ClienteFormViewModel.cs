using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FAControl.Common;
using FAControl.Models;
using FAControl.Services;
using Serilog;

namespace FAControl.ViewModels;

/// <summary>
/// Formulario de cliente (nuevo y edición comparten la misma pantalla).
/// Los errores de validación se muestran inline; los de infraestructura, en diálogo.
/// </summary>
public partial class ClienteFormViewModel : ObservableObject
{
    private readonly ClienteService _servicio;
    private readonly IDialogService _dialogos;
    private long? _clienteId; // null = nuevo

    public event Action<long>? Guardado;
    public event Action? Cancelado;

    public ClienteFormViewModel(ClienteService servicio, IDialogService dialogos)
    {
        _servicio = servicio;
        _dialogos = dialogos;
    }

    [ObservableProperty] private string _titulo = "Nuevo cliente";
    [ObservableProperty] private string _cedula = string.Empty;
    [ObservableProperty] private string _nombre = string.Empty;
    [ObservableProperty] private string _apellido = string.Empty;
    [ObservableProperty] private string _telefono = string.Empty;
    [ObservableProperty] private string _direccion = string.Empty;
    [ObservableProperty] private string _email = string.Empty;
    [ObservableProperty] private string _notas = string.Empty;
    [ObservableProperty] private string _mensajeError = string.Empty;
    [ObservableProperty] private bool _ocupado;

    // ---- Buró de crédito (051) ----
    // Van en una sección plegada del formulario: son dieciséis campos que
    // solo usa el reporte a Equifax y que no hacen falta para prestar. Quien
    // da de alta un préstamo no tiene por qué pasar por ellos.

    [ObservableProperty] private TipoEntidadBuro _tipoEntidad = TipoEntidadBuro.Persona;
    [ObservableProperty] private SexoPersona _sexo = SexoPersona.NoIndicado;
    [ObservableProperty] private EstadoCivilBuro? _estadoCivil;
    [ObservableProperty] private string _ocupacion = string.Empty;
    [ObservableProperty] private DateTime? _fechaNacimiento;
    [ObservableProperty] private string _nacionalidad = string.Empty;
    [ObservableProperty] private string _sector = string.Empty;
    [ObservableProperty] private string _calleNumero = string.Empty;
    [ObservableProperty] private string _municipio = string.Empty;
    [ObservableProperty] private string _ciudad = string.Empty;
    [ObservableProperty] private string _provincia = string.Empty;
    [ObservableProperty] private string _pais = string.Empty;
    [ObservableProperty] private string _telefono2 = string.Empty;
    [ObservableProperty] private string _empresaTrabajo = string.Empty;
    [ObservableProperty] private string _monedaSalario = string.Empty;
    /// <summary>Texto y no decimal?: un TextBox vacío no se liga a un decimal nulo sin pelear.</summary>
    [ObservableProperty] private string _salarioMensual = string.Empty;

    public IReadOnlyList<OpcionBuro<TipoEntidadBuro>> OpcionesTipoEntidad { get; } =
    [
        new(TipoEntidadBuro.Persona, "Persona física (cédula)"),
        new(TipoEntidadBuro.Empresa, "Empresa (RNC)")
    ];

    public IReadOnlyList<OpcionBuro<SexoPersona>> OpcionesSexo { get; } =
    [
        new(SexoPersona.NoIndicado, "— sin indicar —"),
        new(SexoPersona.Masculino, "Masculino"),
        new(SexoPersona.Femenino, "Femenino")
    ];

    public IReadOnlyList<OpcionBuro<EstadoCivilBuro?>> OpcionesEstadoCivil { get; } =
    [
        new(null, "— sin indicar —"),
        new(EstadoCivilBuro.Soltero, "Soltero/a"),
        new(EstadoCivilBuro.Casado, "Casado/a"),
        new(EstadoCivilBuro.UnionLibre, "Unión libre"),
        new(EstadoCivilBuro.Divorciado, "Divorciado/a")
    ];

    public IReadOnlyList<OpcionBuro<string>> OpcionesMoneda { get; } =
    [
        new(string.Empty, "— sin indicar —"),
        new("DOP", "RD$ — pesos dominicanos"),
        new("USD", "US$ — dólares")
    ];

    public void PrepararNuevo()
    {
        _clienteId = null;
        Titulo = "Nuevo cliente";
        Cedula = Nombre = Apellido = Telefono = Direccion = Email = Notas = string.Empty;
        MensajeError = string.Empty;
        CargarBuro(new DatosBuroCliente());
    }

    public async Task PrepararEdicionAsync(long clienteId)
    {
        var cliente = await _servicio.ObtenerPorIdAsync(clienteId)
            ?? throw new InvalidOperationException("El cliente no existe o fue eliminado.");

        _clienteId = clienteId;
        Titulo = $"Editar cliente — {cliente.NombreCompleto}";
        Cedula = cliente.Cedula;
        Nombre = cliente.Nombre;
        Apellido = cliente.Apellido;
        Telefono = cliente.Telefono ?? string.Empty;
        Direccion = cliente.Direccion ?? string.Empty;
        Email = cliente.Email ?? string.Empty;
        Notas = cliente.Notas ?? string.Empty;
        MensajeError = string.Empty;
        CargarBuro(cliente.Buro);
    }

    private void CargarBuro(DatosBuroCliente b)
    {
        TipoEntidad = b.TipoEntidad;
        Sexo = b.Sexo;
        EstadoCivil = b.EstadoCivil;
        Ocupacion = b.Ocupacion ?? string.Empty;
        FechaNacimiento = b.FechaNacimiento?.ToDateTime(TimeOnly.MinValue);
        Nacionalidad = b.Nacionalidad ?? string.Empty;
        Sector = b.Sector ?? string.Empty;
        CalleNumero = b.CalleNumero ?? string.Empty;
        Municipio = b.Municipio ?? string.Empty;
        Ciudad = b.Ciudad ?? string.Empty;
        Provincia = b.Provincia ?? string.Empty;
        Pais = b.Pais ?? string.Empty;
        Telefono2 = b.Telefono2 ?? string.Empty;
        EmpresaTrabajo = b.EmpresaTrabajo ?? string.Empty;
        MonedaSalario = b.MonedaSalario ?? string.Empty;
        SalarioMensual = b.SalarioMensual?.ToString("0.##") ?? string.Empty;
    }

    /// <summary>
    /// Lo cargado en la sección del buró. Un campo en blanco se guarda como
    /// NULL y no como cadena vacía: el reporte distingue "no lo sabemos" de
    /// "está vacío a propósito", y los faltantes se listan a partir de eso.
    /// </summary>
    private DatosBuroCliente ArmarBuro()
    {
        static string? Limpio(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

        decimal? salario = decimal.TryParse(SalarioMensual, out var monto) ? monto : null;

        return new DatosBuroCliente(
            TipoEntidad: TipoEntidad,
            Sexo: Sexo,
            EstadoCivil: EstadoCivil,
            Ocupacion: Limpio(Ocupacion),
            FechaNacimiento: FechaNacimiento is null ? null : DateOnly.FromDateTime(FechaNacimiento.Value),
            Nacionalidad: Limpio(Nacionalidad),
            Sector: Limpio(Sector),
            CalleNumero: Limpio(CalleNumero),
            Municipio: Limpio(Municipio),
            Ciudad: Limpio(Ciudad),
            Provincia: Limpio(Provincia),
            Pais: Limpio(Pais),
            Telefono2: Limpio(Telefono2),
            EmpresaTrabajo: Limpio(EmpresaTrabajo),
            MonedaSalario: Limpio(MonedaSalario),
            SalarioMensual: salario);
    }

    [RelayCommand]
    private async Task GuardarAsync()
    {
        if (!string.IsNullOrWhiteSpace(SalarioMensual) && !decimal.TryParse(SalarioMensual, out _))
        {
            MensajeError = "El salario mensual tiene que ser un número (o quedar vacío).";
            return;
        }

        var datos = new ClienteDatos(Cedula, Nombre, Apellido, Telefono, Direccion, Email, Notas,
                                     ArmarBuro());
        try
        {
            Ocupado = true;
            MensajeError = string.Empty;

            long id;
            if (_clienteId is null)
            {
                id = await _servicio.CrearAsync(datos);
                _dialogos.Informar("Cliente creado", $"{datos.Nombre} {datos.Apellido} se registró correctamente.");
            }
            else
            {
                id = _clienteId.Value;
                await _servicio.ActualizarAsync(id, datos);
            }

            Guardado?.Invoke(id);
        }
        catch (ArgumentException ex)
        {
            // Validación de negocio: inline, sin diálogo
            MensajeError = ex.Message;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Error guardando el cliente");
            _dialogos.MostrarError("Guardar cliente", $"No se pudo guardar el cliente.\n\n{ex.Message}");
        }
        finally
        {
            Ocupado = false;
        }
    }

    [RelayCommand]
    private void Cancelar() => Cancelado?.Invoke();
}

/// <summary>
/// Una opción de los desplegables del buró: el valor que se guarda y el
/// texto que lee una persona. El buró recibe letras sueltas ("S", "U", "M")
/// que no significan nada a simple vista, así que en pantalla nunca se
/// muestran esas letras.
/// </summary>
public record OpcionBuro<T>(T Valor, string Texto);
