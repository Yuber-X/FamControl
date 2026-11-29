using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FAControl.Common;
using FAControl.Data;
using FAControl.Models;
using FAControl.Services;
using Serilog;

namespace FAControl.ViewModels;

/// <summary>
/// La pantalla del reporte al buró de crédito (Equifax).
///
/// Primero muestra lo que va a salir —cuántas cuentas, con qué estatus, y qué
/// datos faltan— y recién después deja exportar. Lo que se manda al buró le
/// marca el historial a gente real: conviene mirarlo antes.
///
/// También deja clasificar los préstamos acá mismo. La cartera vieja llegó
/// sin tipo (consumo, comercial, microcrédito...) y es un dato obligatorio;
/// pedirle a alguien que abra doscientas fichas para ponerlo es pedirle que
/// no lo haga.
/// </summary>
public partial class ReporteBuroViewModel : ObservableObject
{
    private readonly ReporteBuroService _servicio;
    private readonly BuroRepository _repositorio;
    private readonly IDialogService _dialogos;

    private ReporteBuro? _reporte;

    /// <summary>Pide la ruta del archivo. Lo resuelve la vista con el diálogo de Windows.</summary>
    public event Func<string, string?>? RutaSolicitada;

    public ReporteBuroViewModel(ReporteBuroService servicio, BuroRepository repositorio,
        IDialogService dialogos)
    {
        _servicio = servicio;
        _repositorio = repositorio;
        _dialogos = dialogos;
    }

    public ObservableCollection<FilaBuroVm> Filas { get; } = [];
    public ObservableCollection<ResumenFaltantes> Faltantes { get; } = [];

    [ObservableProperty] private bool _ocupado;
    [ObservableProperty] private string _resumen = "Todavía no se preparó el reporte.";
    [ObservableProperty] private string _mensajeFaltantes = string.Empty;
    [ObservableProperty] private bool _hayBloqueantes;
    [ObservableProperty] private DateTime _fechaCorte = FechaNegocio.Hoy.ToDateTime(TimeOnly.MinValue);

    public IReadOnlyList<OpcionBuro<TipoPrestamoBuro?>> OpcionesTipo { get; } =
    [
        new(null, "— sin clasificar —"),
        new(TipoPrestamoBuro.Consumo, "Consumo (CON)"),
        new(TipoPrestamoBuro.Vivienda, "Hipotecario / vivienda (VIV)"),
        new(TipoPrestamoBuro.Comercial, "Comercial (COM)"),
        new(TipoPrestamoBuro.Microcredito, "Microcrédito PYME (MIC)"),
        new(TipoPrestamoBuro.FinanciamientoVehiculo, "Financiamiento de vehículo (FIV)")
    ];

    [RelayCommand]
    public async Task PrepararAsync()
    {
        try
        {
            Ocupado = true;
            var corte = DateOnly.FromDateTime(FechaCorte);
            var reporte = await _servicio.PrepararAsync(corte);
            _reporte = reporte;

            Filas.Clear();
            foreach (var f in reporte.Filas)
                Filas.Add(new FilaBuroVm(f));

            Faltantes.Clear();
            foreach (var r in ReporteBuroService.AgruparFaltantes(reporte))
                Faltantes.Add(r);

            HayBloqueantes = reporte.HayBloqueantes;

            var porEstatus = reporte.Filas
                .GroupBy(f => f.Estatus)
                .OrderBy(g => g.Key)
                .Select(g => $"{Etiqueta(g.Key)}: {g.Count()}");

            Resumen = $"{reporte.TotalFilas} cuentas al {corte:dd/MM/yyyy}  ·  " +
                      string.Join("  ·  ", porEstatus);

            MensajeFaltantes = reporte.Faltantes.Count == 0
                ? "No falta ningún dato."
                : HayBloqueantes
                    ? $"Faltan datos obligatorios en {Faltantes.Count(f => f.Bloqueante)} cliente(s). " +
                      "Sin eso el buró rechaza el registro."
                    : $"{reporte.ClientesConFaltantes} cliente(s) con datos incompletos. " +
                      "El archivo sale igual, pero conviene completarlos.";
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Error preparando el reporte al buró");
            _dialogos.MostrarError("Reporte al buró", $"No se pudo preparar el reporte.\n\n{ex.Message}");
        }
        finally
        {
            Ocupado = false;
        }
    }

    /// <summary>Guarda los tipos de préstamo que se tocaron en la grilla.</summary>
    [RelayCommand]
    public async Task GuardarClasificacionAsync()
    {
        var cambiadas = Filas.Where(f => f.Cambiada).ToList();
        if (cambiadas.Count == 0)
        {
            _dialogos.Informar("Clasificación", "No hay cambios para guardar.");
            return;
        }

        try
        {
            Ocupado = true;
            foreach (var f in cambiadas)
                await _repositorio.ActualizarClasificacionAsync(f.PrestamoId, f.Tipo, f.Reestructurado);

            _dialogos.Informar("Clasificación",
                $"Se guardó la clasificación de {cambiadas.Count} préstamo(s).");

            // Rehacer el reporte: cambió lo que falta.
            await PrepararAsync();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Error guardando la clasificación del buró");
            _dialogos.MostrarError("Clasificación", $"No se pudo guardar.\n\n{ex.Message}");
        }
        finally
        {
            Ocupado = false;
        }
    }

    [RelayCommand]
    public async Task ExportarAsync()
    {
        if (_reporte is null)
        {
            _dialogos.Informar("Reporte al buró", "Primero hay que preparar el reporte.");
            return;
        }

        if (_reporte.HayBloqueantes)
        {
            var cuantos = _reporte.Faltantes.Count(f => f.Bloqueante);
            var seguir = _dialogos.Confirmar("Faltan datos obligatorios",
                $"Hay {cuantos} dato(s) que el buró exige y que están vacíos. " +
                "Los registros afectados pueden ser rechazados.\n\n¿Generar el archivo igual?");
            if (!seguir)
                return;
        }

        var ruta = RutaSolicitada?.Invoke(
            ReporteBuroService.NombreSugerido(DateOnly.FromDateTime(FechaCorte)));
        if (string.IsNullOrWhiteSpace(ruta))
            return;

        try
        {
            Ocupado = true;
            var filas = await Task.Run(() =>
                ReporteBuroService.Escribir(_reporte, ruta, permitirIncompleto: true));
            _dialogos.Informar("Reporte al buró",
                $"Se generó el archivo con {filas} cuentas.\n\n{ruta}");
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Error exportando el reporte al buró");
            _dialogos.MostrarError("Reporte al buró", $"No se pudo generar el archivo.\n\n{ex.Message}");
        }
        finally
        {
            Ocupado = false;
        }
    }

    private static string Etiqueta(EstatusCuentaBuro e) => e switch
    {
        EstatusCuentaBuro.Normal => "Al día",
        EstatusCuentaBuro.Saldado => "Saldados",
        EstatusCuentaBuro.Atraso => "En atraso",
        EstatusCuentaBuro.Legal => "Legal",
        _ => "Castigados"
    };
}

/// <summary>
/// Un renglón de la grilla. Envuelve la fila calculada y deja editar lo único
/// que se puede cambiar desde acá: la clasificación del préstamo.
/// </summary>
public partial class FilaBuroVm : ObservableObject
{
    private readonly TipoPrestamoBuro? _tipoOriginal;
    private readonly bool _reestructuradoOriginal;

    public FilaBuroVm(FilaReporteBuro fila)
    {
        Fila = fila;
        _tipoOriginal = fila.TipoPrestamo;
        _reestructuradoOriginal = fila.Reestructurado;
        _tipo = fila.TipoPrestamo;
        _reestructurado = fila.Reestructurado;
    }

    public FilaReporteBuro Fila { get; }

    public long PrestamoId => Fila.PrestamoId;
    public string Cliente => $"{Fila.Nombres} {Fila.Apellidos}".Trim();
    public string Cuenta => Fila.NumeroCuenta;
    public string Cedula => Fila.CedulaORnc;
    public decimal MontoAdeudado => Fila.MontoAdeudado;
    public decimal TotalAtraso => Fila.TotalAtraso;
    public int DiasEnAtraso => Fila.DiasEnAtraso;

    public string EstatusTexto => Fila.Estatus switch
    {
        EstatusCuentaBuro.Normal => "Al día (N)",
        EstatusCuentaBuro.Saldado => "Saldado (S)",
        EstatusCuentaBuro.Atraso => "Atraso (A)",
        EstatusCuentaBuro.Legal => "Legal (L)",
        _ => "Castigado (C)"
    };

    [ObservableProperty] private TipoPrestamoBuro? _tipo;
    [ObservableProperty] private bool _reestructurado;

    /// <summary>True si alguien tocó la clasificación y todavía no se guardó.</summary>
    public bool Cambiada => Tipo != _tipoOriginal || Reestructurado != _reestructuradoOriginal;

    partial void OnTipoChanged(TipoPrestamoBuro? value) => OnPropertyChanged(nameof(Cambiada));
    partial void OnReestructuradoChanged(bool value) => OnPropertyChanged(nameof(Cambiada));
}
