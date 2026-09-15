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

        // Con algo ya cargado, primero se elige qué hacer con el archivo nuevo
        var modo = ModoImportacion.Nuevo;
        var reemplazar = false;
        if (_vm.HayPendientes)
        {
            var ventana = new ModoImportacionWindow(_vm.NombreArchivo,
                _vm.PuedeCompletarActual ? _vm.ClienteActualTexto : null);
            if (ventana.MostrarDesde(this) != true)
                return;
            modo = ventana.Modo;
            reemplazar = ventana.Reemplazar;
        }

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

        await _vm.ImportarAsync(dialogo.FileName, formato, modo, reemplazar);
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
    /// La vista previa de los tres contratos con casillas (2026-09-14). Lo que
    /// se imprime queda en el expediente de cada préstamo.
    /// </summary>
    private void MostrarContratos(IReadOnlyList<ContratoParaImprimir> contratos)
    {
        new ImprimirContratosWindow(contratos, _vm?.Expediente).MostrarDesde(this);
    }
}
