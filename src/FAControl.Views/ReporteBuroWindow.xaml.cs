using System.Windows;
using FAControl.ViewModels;
using Microsoft.Win32;

namespace FAControl.Views;

/// <summary>
/// Ventana del reporte al buró de crédito (Equifax), pedido del 2026-10-23.
///
/// El code-behind solo hace cosas de UI: pedir dónde guardar el archivo. El
/// cálculo y la escritura viven en ReporteBuroViewModel y en los servicios.
/// </summary>
public partial class ReporteBuroWindow : Window
{
    private readonly ReporteBuroViewModel _vm;

    public ReporteBuroWindow(ReporteBuroViewModel vm)
    {
        InitializeComponent();
        VentanaAjustable.Ajustar(this);
        _vm = vm;
        DataContext = vm;
        _vm.RutaSolicitada += PedirRuta;
        Closed += (_, _) => _vm.RutaSolicitada -= PedirRuta;
    }

    private string? PedirRuta(string nombreSugerido)
    {
        var dialogo = new SaveFileDialog
        {
            Title = "¿Dónde guardo el reporte para Equifax?",
            FileName = nombreSugerido,
            Filter = "Libro de Excel (*.xlsx)|*.xlsx"
        };
        return dialogo.ShowDialog(this) == true ? dialogo.FileName : null;
    }

    /// <summary>Abre la ventana como modal, colgada de quien la pidió.</summary>
    public void MostrarDesde(DependencyObject origen)
    {
        Owner = GetWindow(origen);
        ShowDialog();
    }
}
