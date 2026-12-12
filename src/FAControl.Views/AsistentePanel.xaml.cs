using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using FAControl.ViewModels;
using Serilog;

namespace FAControl.Views;

/// <summary>
/// Panel del asistente del cliente (chat desplegable a la derecha del shell).
/// Solo lógica de UI aquí: hacer scroll al último mensaje y poner el foco en
/// la caja al abrir. Toda la inteligencia vive en <see cref="AsistenteViewModel"/>.
/// </summary>
public partial class AsistentePanel : UserControl
{
    private AsistenteViewModel? _vm;

    public AsistentePanel()
    {
        InitializeComponent();
        DataContextChanged += AlCambiarDataContext;
    }

    private void AlCambiarDataContext(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_vm is not null)
        {
            _vm.Mensajes.CollectionChanged -= AlCambiarMensajes;
            _vm.PropertyChanged -= AlCambiarPropiedad;
            _vm.AbrirUrlSolicitado -= AbrirUrl;
        }

        _vm = e.NewValue as AsistenteViewModel;

        if (_vm is not null)
        {
            _vm.Mensajes.CollectionChanged += AlCambiarMensajes;
            _vm.PropertyChanged += AlCambiarPropiedad;
            _vm.AbrirUrlSolicitado += AbrirUrl;
        }
    }

    private void AbrirUrl(string url)
    {
        try
        {
            // UseShellExecute: necesario para que el sistema abra la URL (WhatsApp).
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "El asistente no pudo abrir la URL de envío");
            MessageBox.Show(
                "No se pudo abrir WhatsApp en este equipo. El reporte quedó guardado en la " +
                "carpeta de registros; puedes enviarlo luego.",
                "Asistente", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private void AlCambiarMensajes(object? sender, NotifyCollectionChangedEventArgs e)
    {
        // Bajar al final para que siempre se vea lo último.
        Dispatcher.BeginInvoke(() => ScrollChat?.ScrollToEnd());
    }

    private void AlCambiarPropiedad(object? sender, PropertyChangedEventArgs e)
    {
        // Al abrir el panel, poner el cursor en la caja de texto.
        if (e.PropertyName == nameof(AsistenteViewModel.Abierto) && _vm?.Abierto == true)
            Dispatcher.BeginInvoke(() => CajaConsulta?.Focus());
    }
}
