using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FAControl.Common;
using FAControl.Models;
using FAControl.Services;
using Serilog;

namespace FAControl.ViewModels;

/// <summary>
/// Una fila de la papelera, ya formateada para la rejilla.
///
/// Los días restantes se reciben calculados en vez de calcularse acá: la fila
/// no debe saber qué hora es. Así la prueba puede fijar el reloj.
/// </summary>
public record ReciclajeFila(ItemReciclaje Item, int DiasRestantes)
{
    public string CodigoTexto => Item.Codigo;
    public string DescripcionTexto => Item.Descripcion;

    /// <summary>Vacío cuando no aplica: un cliente no tiene monto.</summary>
    public string MontoTexto => Item.Monto is { } monto
        ? monto.ToString("N2", Textos.CulturaRd)
        : "—";

    public string MotivoTexto => string.IsNullOrWhiteSpace(Item.Motivo) ? "—" : Item.Motivo!;
    public string EliminadoPorTexto => string.IsNullOrWhiteSpace(Item.EliminadoPor) ? "—" : Item.EliminadoPor!;

    public string FechaTexto =>
        FechaNegocio.AUtcLocal(Item.EliminadoAtUtc).ToString(Textos.FormatoFechaHora, Textos.CulturaRd);

    /// <summary>
    /// Lo que le queda antes del borrado permanente. En cero se dice "hoy" y no
    /// "0": un cero en esa columna se lee como "no vence", que es lo contrario.
    /// </summary>
    public string DiasTexto => DiasRestantes <= 0 ? "hoy" : DiasRestantes.ToString();

    /// <summary>Se resalta la última semana, que es cuando ya hay que decidir.</summary>
    public bool Urgente => DiasRestantes <= 7;
}

/// <summary>
/// Reciclaje (046): la papelera de PrestControl.
///
/// TRES GAVETAS, UNA REJILLA. Préstamos, Clientes y Contratos comparten la
/// misma tabla en pantalla porque comparten las mismas tres acciones. Tener
/// tres rejillas distintas obligaría a mantener tres veces lo mismo y a que el
/// usuario aprenda tres pantallas para una sola idea.
///
/// LO QUE SE BORRA ACÁ NO VUELVE. Por eso "Eliminar" pide confirmación
/// escribiendo, y el texto dice sin rodeos que no hay marcha atrás.
/// </summary>
public partial class ReciclajeViewModel : ObservableObject
{
    private readonly ReciclajeService _reciclaje;
    private readonly IDialogService _dialogos;

    public ReciclajeViewModel(ReciclajeService reciclaje, IDialogService dialogos)
    {
        _reciclaje = reciclaje;
        _dialogos = dialogos;
    }

    public ObservableCollection<ReciclajeFila> Filas { get; } = [];

    [ObservableProperty]
    private TipoReciclaje _gaveta = TipoReciclaje.Prestamo;

    [ObservableProperty]
    private ReciclajeFila? _seleccionada;

    [ObservableProperty]
    private bool _cargando;

    /// <summary>Leyenda del pie: cuántos hay y cuánto duran.</summary>
    [ObservableProperty]
    private string _leyenda = string.Empty;

    public bool HayFilas => Filas.Count > 0;
    public bool NoHayFilas => Filas.Count == 0;

    /// <summary>
    /// Deshacer un borrado (047). Con solo <c>reciclaje</c> la pantalla se ve
    /// pero este botón no aparece.
    /// </summary>
    public bool PuedeRestaurar =>
        SesionActual.EsAdmin || SesionActual.TienePermiso(Permisos.ReciclajeRestaurar);

    /// <summary>
    /// Borrar para siempre (047). Va aparte de <see cref="PuedeRestaurar"/>
    /// porque son poderes distintos: se puede querer que alguien deshaga
    /// borrados sin poder rematarlos.
    /// </summary>
    public bool PuedeEliminarDefinitivo =>
        SesionActual.EsAdmin || SesionActual.TienePermiso(Permisos.ReciclajeEliminar);

    public bool EsGavetaPrestamos => Gaveta == TipoReciclaje.Prestamo;
    public bool EsGavetaClientes => Gaveta == TipoReciclaje.Cliente;
    public bool EsGavetaContratos => Gaveta == TipoReciclaje.Contrato;

    /// <summary>Título de la segunda columna: cambia con la gaveta.</summary>
    public string TituloDescripcion => Gaveta switch
    {
        TipoReciclaje.Prestamo => "Cliente",
        TipoReciclaje.Cliente => "Nombre",
        _ => "Archivo"
    };

    /// <summary>Título de la primera: el préstamo, la cédula o el expediente.</summary>
    public string TituloCodigo => Gaveta switch
    {
        TipoReciclaje.Prestamo => "Préstamo",
        TipoReciclaje.Cliente => "Cédula",
        _ => "Préstamo"
    };

    public async Task CargarAsync(CancellationToken ct = default)
    {
        Cargando = true;
        try
        {
            var items = await _reciclaje.ObtenerAsync(Gaveta, ct);
            var ahora = DateTime.UtcNow;

            Filas.Clear();
            foreach (var item in items)
                Filas.Add(new ReciclajeFila(item, item.DiasRestantes(ReciclajeService.DiasEnPapelera, ahora)));

            Seleccionada = null;
            Leyenda = Filas.Count == 0
                ? "No hay nada eliminado en esta gaveta."
                : $"{Filas.Count} registro(s). Se borran solos a los {ReciclajeService.DiasEnPapelera} días de eliminados.";
        }
        catch (UnauthorizedAccessException ex)
        {
            Filas.Clear();
            Leyenda = ex.Message;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Reciclaje: falló la carga de {Gaveta}", Gaveta);
            Filas.Clear();
            Leyenda = "No se pudo leer la papelera. Revisa la conexión con la base de datos.";
        }
        finally
        {
            Cargando = false;
            Avisar();
        }
    }

    [RelayCommand]
    private async Task CambiarGavetaAsync(TipoReciclaje destino)
    {
        Gaveta = destino;
        await CargarAsync();
    }

    [RelayCommand]
    private void VerDetalle()
    {
        if (Seleccionada is not { } fila) return;

        var lineas = new List<string>
        {
            $"{TituloCodigo}: {fila.CodigoTexto}",
            $"{TituloDescripcion}: {fila.DescripcionTexto}"
        };
        if (fila.Item.Monto is not null)
            lineas.Add($"Monto: RD$ {fila.MontoTexto}");
        lineas.Add($"Eliminado: {fila.FechaTexto}");
        if (fila.Item.EliminadoPor is not null)
            lineas.Add($"Eliminado por: {fila.EliminadoPorTexto}");
        if (fila.Item.Motivo is not null)
            lineas.Add($"Motivo: {fila.MotivoTexto}");
        lineas.Add(fila.DiasRestantes <= 0
            ? "Se borra definitivamente hoy."
            : $"Se borra definitivamente en {fila.DiasRestantes} día(s).");

        _dialogos.Informar("Detalle del registro eliminado", string.Join(Environment.NewLine, lineas));
    }

    [RelayCommand]
    private async Task RestaurarAsync()
    {
        if (Seleccionada is not { } fila) return;

        if (!_dialogos.Confirmar("Restaurar",
                $"¿Devolver {fila.CodigoTexto} ({fila.DescripcionTexto}) al sistema?" +
                Environment.NewLine + Environment.NewLine +
                "Volverá a aparecer en los listados, en el Panel y en los reportes."))
            return;

        try
        {
            var aviso = await _reciclaje.RestaurarAsync(fila.Item);
            await CargarAsync();

            // El aviso solo llega cuando algo no se pudo devolver del todo
            // (el NCF que ya se emitió de nuevo). Callarlo dejaría al usuario
            // creyendo que el préstamo quedó igual que antes.
            if (aviso is not null)
                _dialogos.Informar("Restaurado, con una salvedad", aviso);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Reciclaje: falló restaurar {Tipo} {Codigo}", fila.Item.Tipo, fila.CodigoTexto);
            _dialogos.MostrarError("No se pudo restaurar", ex.Message);
        }
    }

    [RelayCommand]
    private async Task EliminarDefinitivoAsync()
    {
        if (Seleccionada is not { } fila) return;

        if (!_dialogos.Confirmar("Eliminar para siempre",
                $"Vas a borrar {fila.CodigoTexto} ({fila.DescripcionTexto}) DEFINITIVAMENTE." +
                Environment.NewLine + Environment.NewLine +
                "Esto no se puede deshacer y no queda respaldo. Lo único que sobrevive es " +
                "la línea de Historial." + Environment.NewLine + Environment.NewLine +
                "¿Seguro?"))
            return;

        try
        {
            await _reciclaje.EliminarDefinitivoAsync(fila.Item);
            await CargarAsync();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Reciclaje: falló el borrado definitivo de {Tipo} {Codigo}",
                fila.Item.Tipo, fila.CodigoTexto);
            _dialogos.MostrarError("No se pudo eliminar", ex.Message);
        }
    }

    partial void OnGavetaChanged(TipoReciclaje value) => Avisar();

    partial void OnSeleccionadaChanged(ReciclajeFila? value) => OnPropertyChanged(nameof(HaySeleccion));

    public bool HaySeleccion => Seleccionada is not null;

    private void Avisar()
    {
        OnPropertyChanged(nameof(HayFilas));
        OnPropertyChanged(nameof(NoHayFilas));
        OnPropertyChanged(nameof(EsGavetaPrestamos));
        OnPropertyChanged(nameof(EsGavetaClientes));
        OnPropertyChanged(nameof(EsGavetaContratos));
        OnPropertyChanged(nameof(TituloCodigo));
        OnPropertyChanged(nameof(TituloDescripcion));
        OnPropertyChanged(nameof(PuedeRestaurar));
        OnPropertyChanged(nameof(PuedeEliminarDefinitivo));
        OnPropertyChanged(nameof(HaySeleccion));
    }
}
