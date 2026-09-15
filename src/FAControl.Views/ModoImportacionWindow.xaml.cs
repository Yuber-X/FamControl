using System.Windows;
using FAControl.ViewModels.Importacion;

namespace FAControl.Views;

/// <summary>
/// Pregunta qué hacer con un archivo cuando ya hay otro cargado: completar el
/// cliente en pantalla, sumar clientes o empezar de nuevo.
/// </summary>
public partial class ModoImportacionWindow : Window
{
    public ModoImportacion Modo { get; private set; }
    public bool Reemplazar { get; private set; }

    public ModoImportacionWindow(string documentoActual, string? clienteActual)
    {
        InitializeComponent();
        TextoArchivo.Text = $"En pantalla: {documentoActual}. ¿Qué hacer con el archivo nuevo?";

        if (clienteActual is null)
        {
            TituloCompletar.Text = "Completar el cliente en pantalla (ya se registró u omitió)";
            OpcionCompletar.IsEnabled = false;
            OpcionAgregar.IsChecked = true;
        }
        else
        {
            TituloCompletar.Text = $"Completar a {clienteActual}";
            OpcionCompletar.IsChecked = true;
        }
    }

    private void Opcion_Checked(object sender, RoutedEventArgs e)
    {
        if (CasillaReemplazar is null)
            return;
        // Empezar de nuevo no tiene nada que reemplazar
        var aplica = OpcionNuevo.IsChecked != true;
        CasillaReemplazar.IsEnabled = aplica;
        TextoReemplazar.Opacity = aplica ? 1 : 0.5;
    }

    private void Continuar_Click(object sender, RoutedEventArgs e)
    {
        Modo = OpcionCompletar.IsChecked == true ? ModoImportacion.CompletarActual
             : OpcionAgregar.IsChecked == true ? ModoImportacion.AgregarClientes
             : ModoImportacion.Nuevo;
        Reemplazar = Modo != ModoImportacion.Nuevo && CasillaReemplazar.IsChecked == true;
        DialogResult = true;
    }
}
