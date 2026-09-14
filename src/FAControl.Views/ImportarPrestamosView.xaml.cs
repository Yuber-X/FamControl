using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using FAControl.Models;
using FAControl.Printing;
using FAControl.Services.Importacion;
using FAControl.ViewModels.Importacion;

namespace FAControl.Views;

/// <summary>
/// Importar préstamos. El code-behind solo hace lo que es de la ventana: elegir
/// el archivo, elegir dónde guardar la plantilla y abrir la vista previa de los
/// contratos. Todo lo demás es binding contra <see cref="ImportarPrestamosViewModel"/>.
/// </summary>
public partial class ImportarPrestamosView : UserControl
{
    private ImportarPrestamosViewModel? _vm;

    public ImportarPrestamosView() => InitializeComponent();

    private void Vista_DataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_vm is not null)
            _vm.ContratosSolicitados -= MostrarContratos;
        _vm = e.NewValue as ImportarPrestamosViewModel;
        if (_vm is not null)
            _vm.ContratosSolicitados += MostrarContratos;
    }

    private async void Importar_Click(object sender, RoutedEventArgs e)
    {
        if (_vm is null || sender is not Button { Tag: FormatoImportacion formato })
            return;

        var extensiones = ExtractorTexto.Extensiones(formato);
        var patron = string.Join(";", extensiones.Select(x => "*" + x));
        var dialogo = new OpenFileDialog
        {
            Title = $"Importar préstamos desde {Nombre(formato)}",
            Filter = $"{Nombre(formato)} ({patron})|{patron}",
            CheckFileExists = true
        };
        if (dialogo.ShowDialog(Window.GetWindow(this)) != true)
            return;

        await _vm.ImportarAsync(dialogo.FileName, formato);
    }

    private static string Nombre(FormatoImportacion formato) => formato switch
    {
        FormatoImportacion.Pdf => "PDF",
        FormatoImportacion.Word => "Word",
        FormatoImportacion.Excel => "Excel",
        _ => "Foto"
    };

    private void DescargarPlantilla_Click(object sender, RoutedEventArgs e)
    {
        if (_vm is null)
            return;
        var dialogo = new SaveFileDialog
        {
            Title = "Guardar la plantilla de Excel",
            Filter = "Libro de Excel (*.xlsx)|*.xlsx",
            FileName = "Plantilla_ImportarPrestamos_FAControl.xlsx",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
        };
        if (dialogo.ShowDialog(Window.GetWindow(this)) != true)
            return;
        _vm.GuardarPlantilla(dialogo.FileName);
    }

    /// <summary>
    /// Registrado: el contrato real con su expediente (lo impreso queda archivado).
    /// Borrador: sin expediente, porque el préstamo todavía no existe.
    /// </summary>
    private void MostrarContratos(PagareNotarialImpreso contrato, DuenoExpediente? dueno)
    {
        new ContratosWindow(contrato, TipoContrato.Pagare, dueno, dueno is null ? null : _vm?.Expediente)
            .MostrarDesde(this);
    }
}
