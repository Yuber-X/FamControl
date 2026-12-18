using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FAControl.Common;
using FAControl.Data;
using FAControl.Models;
using FAControl.Services;
using Serilog;

namespace FAControl.ViewModels;

/// <summary>Una fila del historial de reportes, ya formateada para el DataGrid.</summary>
public sealed record ReporteFila(
    long Id, string Fecha, string Usuario, string Pantalla, string Seccion,
    string Origen, string Estado, string Version, string Descripcion);

/// <summary>
/// Apartado OCULTO del desarrollador (053). Muestra el historial de bugs de TODO
/// el software y permite enviarlo al técnico ("Enviar Historial de Bugs"). Solo
/// se llega aquí con el rol Programador (lo gatea MainViewModel).
/// </summary>
public partial class ProgramadorViewModel : ObservableObject
{
    private readonly ReporteBugRepository _repo;
    private readonly ReporteBugService _reportes;

    public ProgramadorViewModel(ReporteBugRepository repo, ReporteBugService reportes)
    {
        _repo = repo;
        _reportes = reportes;

        PantallasReporte = new ObservableCollection<string>(CatalogoPantallas.NombresPantallas);
        _pantallaReporte = PantallasReporte.FirstOrDefault() ?? string.Empty;
        SeccionesReporte = new ObservableCollection<string>(CatalogoPantallas.SeccionesDe(_pantallaReporte));
        _seccionReporte = SeccionesReporte.FirstOrDefault() ?? CatalogoPantallas.SeccionGeneral;
    }

    /// <summary>La View abre una URL externa (WhatsApp del técnico) cuando se pide.</summary>
    public Action<string>? AbrirUrlSolicitado { get; set; }

    public ObservableCollection<ReporteFila> Historial { get; } = [];

    public ObservableCollection<string> PantallasReporte { get; }
    public ObservableCollection<string> SeccionesReporte { get; }

    [ObservableProperty] private string _pantallaReporte;
    [ObservableProperty] private string _seccionReporte;
    [ObservableProperty] private string _textoReporte = string.Empty;
    [ObservableProperty] private string _mensajeReporte = string.Empty;
    [ObservableProperty] private bool _ocupado;

    partial void OnPantallaReporteChanged(string value)
    {
        SeccionesReporte.Clear();
        foreach (var s in CatalogoPantallas.SeccionesDe(value))
            SeccionesReporte.Add(s);
        SeccionReporte = SeccionesReporte.FirstOrDefault() ?? CatalogoPantallas.SeccionGeneral;
    }

    /// <summary>Recarga el historial completo desde la base.</summary>
    public async Task RefrescarAsync()
    {
        try
        {
            var todos = await _repo.ObtenerTodosAsync();
            Historial.Clear();
            foreach (var r in todos)
            {
                Historial.Add(new ReporteFila(
                    r.Id,
                    FechaNegocio.AUtcLocal(r.FechaUtc).ToString("dd/MM/yyyy hh:mm tt"),
                    r.UsuarioNombre ?? "—",
                    r.Pantalla ?? "—",
                    r.Seccion ?? "—",
                    r.Origen == OrigenReporte.Programador ? "programador" : "cliente",
                    r.Enviado ? "enviado" : "pendiente",
                    r.AppVersion ?? "—",
                    r.Descripcion));
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Error cargando el historial de reportes");
            MensajeReporte = $"No se pudo cargar el historial: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task EnviarHistorialAsync()
    {
        MensajeReporte = string.Empty;
        if (string.IsNullOrWhiteSpace(TextoReporte))
        {
            MensajeReporte = "Escribe una nota (qué se arregló o qué revisar) antes de enviar el historial.";
            return;
        }
        try
        {
            Ocupado = true;
            var r = await _reportes.ReportarAsync(
                OrigenReporte.Programador, PantallaReporte, SeccionReporte, TextoReporte);
            MensajeReporte = r.MensajeUsuario;
            if (!r.Enviado && !string.IsNullOrEmpty(r.UrlWhatsApp))
                AbrirUrlSolicitado?.Invoke(r.UrlWhatsApp!);
            if (r.Enviado) TextoReporte = string.Empty;
            await RefrescarAsync();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Error enviando el historial de bugs");
            MensajeReporte = $"No se pudo enviar: {ex.Message}";
        }
        finally
        {
            Ocupado = false;
        }
    }
}
