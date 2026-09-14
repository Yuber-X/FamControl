using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using FAControl.ViewModels.Importacion;

namespace FAControl.Views;

/// <summary>
/// Un campo de la pantalla Importar préstamos: título, la entrada (el
/// contenido), y lo que el validador tenga que decir de ese campo.
///
/// Los dos íconos que pidió el cliente (2026-09-14):
///  - ⚠ amarillo: el dato está, pero hay que mirarlo (no cuadra, se leyó dudoso,
///    salió de una foto). Trae el botón Confirmar.
///  - ⓘ gris: falta el dato. No se confirma: se llena.
///
/// El mensaje va ESCRITO debajo del campo, no solo en un tooltip: un aviso que
/// hay que descubrir pasando el mouse es un aviso que nadie lee.
///
/// La plantilla vive en el ResourceDictionary de ImportarPrestamosView.
/// </summary>
public sealed class CampoImportacion : ContentControl
{
    public static readonly DependencyProperty TituloProperty = DependencyProperty.Register(
        nameof(Titulo), typeof(string), typeof(CampoImportacion), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty ObligatorioProperty = DependencyProperty.Register(
        nameof(Obligatorio), typeof(bool), typeof(CampoImportacion), new PropertyMetadata(false));

    public static readonly DependencyProperty EstadoProperty = DependencyProperty.Register(
        nameof(Estado), typeof(EstadoCampo), typeof(CampoImportacion), new PropertyMetadata(EstadoCampo.Limpio));

    public static readonly DependencyProperty ComandoConfirmarProperty = DependencyProperty.Register(
        nameof(ComandoConfirmar), typeof(ICommand), typeof(CampoImportacion));

    public static readonly DependencyProperty CampoProperty = DependencyProperty.Register(
        nameof(Campo), typeof(string), typeof(CampoImportacion), new PropertyMetadata(string.Empty));

    public string Titulo
    {
        get => (string)GetValue(TituloProperty);
        set => SetValue(TituloProperty, value);
    }

    /// <summary>Agrega el asterisco al título.</summary>
    public bool Obligatorio
    {
        get => (bool)GetValue(ObligatorioProperty);
        set => SetValue(ObligatorioProperty, value);
    }

    public EstadoCampo Estado
    {
        get => (EstadoCampo)GetValue(EstadoProperty);
        set => SetValue(EstadoProperty, value);
    }

    /// <summary>El comando que confirma el campo; recibe <see cref="Campo"/>.</summary>
    public ICommand? ComandoConfirmar
    {
        get => (ICommand?)GetValue(ComandoConfirmarProperty);
        set => SetValue(ComandoConfirmarProperty, value);
    }

    /// <summary>Uno de CamposImportacion.</summary>
    public string Campo
    {
        get => (string)GetValue(CampoProperty);
        set => SetValue(CampoProperty, value);
    }
}
