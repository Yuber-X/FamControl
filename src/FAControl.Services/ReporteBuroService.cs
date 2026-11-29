using FAControl.Common;
using FAControl.Data;
using FAControl.Models;
using Serilog;

namespace FAControl.Services;

/// <summary>
/// El reporte de la cartera al buró de crédito (Equifax), pedido del
/// 2026-10-23.
///
/// Son dos pasos a propósito, y no un botón que exporta y ya:
///   1. <see cref="PrepararAsync"/> arma el reporte y dice qué falta.
///   2. <see cref="Escribir"/> recién ahí produce el archivo.
///
/// En el medio tiene que mirar una persona. Lo que se manda al buró le marca
/// el historial crediticio a gente real durante años: un "castigado" de más,
/// o una cédula equivocada, no se arregla pidiendo disculpas.
/// </summary>
public class ReporteBuroService
{
    private readonly BuroRepository _repositorio;

    public ReporteBuroService(BuroRepository repositorio) => _repositorio = repositorio;

    /// <summary>
    /// Arma el reporte a la fecha de corte (hoy si no se indica otra) y
    /// devuelve también el detalle de lo que no se pudo completar.
    /// No escribe nada en disco.
    /// </summary>
    public async Task<ReporteBuro> PrepararAsync(DateOnly? corte = null, CancellationToken ct = default)
    {
        var fecha = corte ?? FechaNegocio.Hoy;
        var cartera = await _repositorio.ObtenerCarteraAsync(ct);
        var reporte = CalculadorBuro.Armar(cartera, fecha);

        Log.Information(
            "Reporte al buró preparado al {Corte}: {Filas} cuentas, {Faltantes} datos faltantes " +
            "({Clientes} clientes), bloqueantes: {Bloqueantes}",
            fecha, reporte.TotalFilas, reporte.Faltantes.Count,
            reporte.ClientesConFaltantes, reporte.HayBloqueantes);

        return reporte;
    }

    /// <summary>
    /// Escribe el .xlsx en la ruta indicada, sobre la plantilla de Equifax.
    /// </summary>
    /// <param name="permitirIncompleto">
    /// Con datos bloqueantes faltando, el archivo no sale salvo que quien lo
    /// pide lo confirme expresamente. No es un capricho: el buró rechaza el
    /// registro sin cédula o sin tipo de préstamo, y un archivo a medias
    /// obliga a rehacer el envío entero.
    /// </param>
    public static int Escribir(ReporteBuro reporte, string rutaDestino, bool permitirIncompleto = false)
    {
        if (reporte.HayBloqueantes && !permitirIncompleto)
        {
            var cuantos = reporte.Faltantes.Count(f => f.Bloqueante);
            throw new InvalidOperationException(
                $"Faltan {cuantos} datos obligatorios para el buró. Completalos en las fichas " +
                "o confirmá que querés el archivo igual.");
        }

        var filas = ExportadorBuro.Escribir(reporte, rutaDestino);
        Log.Information("Reporte al buró escrito en {Ruta}: {Filas} cuentas", rutaDestino, filas);
        return filas;
    }

    /// <summary>
    /// El nombre sugerido del archivo. Lleva la fecha de corte porque el buró
    /// recibe un envío por período y conviene no pisar el anterior.
    /// </summary>
    public static string NombreSugerido(DateOnly corte) =>
        $"Reporte_Buro_Equifax_{corte:yyyy-MM-dd}.xlsx";

    /// <summary>
    /// Los faltantes agrupados por cliente, que es como se arreglan: una
    /// persona abre la ficha y completa todo de una, en vez de ir campo por
    /// campo.
    /// </summary>
    public static IReadOnlyList<ResumenFaltantes> AgruparFaltantes(ReporteBuro reporte) =>
        [.. reporte.Faltantes
            .GroupBy(f => (f.ClienteId, f.NombreCliente))
            .Select(g => new ResumenFaltantes(
                g.Key.ClienteId,
                g.Key.NombreCliente,
                [.. g.Select(f => f.Campo).Distinct().Order()],
                g.Any(f => f.Bloqueante)))
            .OrderByDescending(r => r.Bloqueante)
            .ThenBy(r => r.NombreCliente)];
}

/// <summary>Lo que le falta a un cliente, junto, para completarlo de una vez.</summary>
public record ResumenFaltantes(
    long ClienteId,
    string NombreCliente,
    IReadOnlyList<string> Campos,
    bool Bloqueante)
{
    public string CamposTexto => string.Join(", ", Campos);
}
