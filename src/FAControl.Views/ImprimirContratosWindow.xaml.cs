using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Documents;
using FAControl.Models;
using FAControl.Printing;
using FAControl.ViewModels;
using FAControl.ViewModels.Importacion;
using Serilog;

namespace FAControl.Views;

/// <summary>
/// Vista previa de los tres contratos con casillas para imprimir uno o varios,
/// de uno o varios préstamos (pedido del cliente 2026-09-14). Lo que se imprime
/// queda archivado en el expediente de su préstamo, igual que en ContratosWindow.
/// </summary>
public partial class ImprimirContratosWindow : Window
{
    private readonly IReadOnlyList<FilaPrestamo> _prestamos;
    private readonly IReadOnlyList<FilaTipo> _tipos;
    private readonly ExpedienteViewModel? _expediente;

    // Las hojas del visor dibujan las páginas de ESTE documento: tiene que
    // seguir vivo mientras se muestra.
    private FlowDocument? _documentoEnPantalla;

    public ImprimirContratosWindow(IReadOnlyList<ContratoParaImprimir> contratos, ExpedienteViewModel? expediente)
    {
        InitializeComponent();
        ChromeVentana.OcultarBotones(this);
        VentanaAjustable.Ajustar(this);
        _expediente = expediente;

        _prestamos = [.. contratos.Select((c, i) => new FilaPrestamo(c) { Marcado = true, Visto = i == 0 })];
        // Por defecto el pagaré y el notarial con cuotas: son los dos que se
        // firman; el notarial solo queda dentro del combinado.
        _tipos = [.. TiposDeContrato.Todos.Select(t => new FilaTipo(t)
        {
            Marcado = t != TipoContrato.Notarial,
            Visto = t == TipoContrato.Pagare
        })];

        ListaPrestamos.ItemsSource = _prestamos;
        ListaTipos.ItemsSource = _tipos;
        PanelPrestamos.Visibility = contratos.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        Title = contratos.Count == 1
            ? $"Imprimir contratos — préstamo {contratos[0].Codigo}"
            : $"Imprimir contratos — {contratos.Count} préstamos";

        Mostrar();
        ActualizarSeleccion();
    }

    private void Ver_Checked(object sender, RoutedEventArgs e)
    {
        if (IsLoaded)
            Mostrar();
    }

    private void Casilla_Click(object sender, RoutedEventArgs e) => ActualizarSeleccion();

    private void Mostrar()
    {
        var prestamo = _prestamos.FirstOrDefault(p => p.Visto) ?? _prestamos[0];
        var tipo = _tipos.FirstOrDefault(t => t.Visto) ?? _tipos[0];
        _documentoEnPantalla = ContratoDocumentFactory.Crear(tipo.Tipo, prestamo.Contrato.Contrato);
        Visor.Document = DocumentoImprimible.AVistaPrevia(_documentoEnPantalla);
    }

    private IEnumerable<(FilaPrestamo Prestamo, FilaTipo Tipo)> Seleccion() =>
        from p in _prestamos where p.Marcado
        from t in _tipos where t.Marcado
        select (p, t);

    private void ActualizarSeleccion()
    {
        var cantidad = Seleccion().Count();
        TextoSeleccion.Text = cantidad switch
        {
            0 => "Marca al menos un contrato para imprimir",
            1 => "Se imprime 1 documento",
            _ => $"Se imprimen {cantidad} documentos"
        };
        BotonImprimir.IsEnabled = cantidad > 0;
        BotonImprimir.Content = cantidad > 1 ? $"Imprimir ({cantidad})" : "Imprimir";
    }

    private void BotonImprimir_Click(object sender, RoutedEventArgs e)
    {
        var seleccion = Seleccion().ToList();
        if (seleccion.Count == 0)
            return;

        try
        {
            var documentos = seleccion
                .Select(s => (ContratoDocumentFactory.Crear(s.Tipo.Tipo, s.Prestamo.Contrato.Contrato),
                              ContratoDocumentFactory.Descripcion(s.Tipo.Tipo, s.Prestamo.Contrato.Codigo)))
                .ToList();

            if (!ImpresoraRecibos.ImprimirDocumentos(documentos))
                return;   // canceló el diálogo de la impresora: no se archiva nada

            foreach (var (prestamo, tipo) in seleccion)
                _ = ImpresionDeContratos.ArchivarAsync(tipo.Tipo, prestamo.Contrato.Contrato,
                    prestamo.Contrato.Dueno, _expediente);

            Close();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Error imprimiendo contratos desde la importación");
            MessageBox.Show(this, $"No se pudo imprimir.\n\n{ex.Message}", "Imprimir",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void BotonAcercar_Click(object sender, RoutedEventArgs e) => AjustarZoom(+20);
    private void BotonAlejar_Click(object sender, RoutedEventArgs e) => AjustarZoom(-20);

    private void AjustarZoom(double delta)
    {
        var nuevo = Math.Clamp(Visor.Zoom + delta, 50, 300);
        Visor.Zoom = nuevo;
        EtiquetaZoom.Text = $"{nuevo:0}%";
    }

    private void BotonCerrar_Click(object sender, RoutedEventArgs e) => Close();

    // ------------------------------------------------------------------

    private abstract class Fila : INotifyPropertyChanged
    {
        private bool _marcado;
        private bool _visto;

        public bool Marcado { get => _marcado; set => Cambiar(ref _marcado, value); }
        public bool Visto { get => _visto; set => Cambiar(ref _visto, value); }

        public event PropertyChangedEventHandler? PropertyChanged;

        private void Cambiar(ref bool campo, bool valor, [CallerMemberName] string? nombre = null)
        {
            if (campo == valor)
                return;
            campo = valor;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nombre));
        }
    }

    private sealed class FilaPrestamo(ContratoParaImprimir contrato) : Fila
    {
        public ContratoParaImprimir Contrato { get; } = contrato;
        public string Titulo => $"{Contrato.Codigo} — RD$ {Contrato.Contrato.Deuda.MontoPrestado.ToString("N2", Textos.CulturaRd)}";
    }

    private sealed class FilaTipo(TipoContrato tipo) : Fila
    {
        public TipoContrato Tipo { get; } = tipo;
        public string Nombre => TiposDeContrato.Nombre(Tipo);
        public string Descripcion => TiposDeContrato.Descripcion(Tipo);
    }
}
