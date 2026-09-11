using FAControl.Common;
using FAControl.Data;
using FAControl.Models;
using Serilog;

namespace FAControl.Services;

/// <summary>
/// La papelera de PrestControl (046).
///
/// LA REGLA DE LOS 15 DÍAS. Lo que se elimina no desaparece: queda acá con un
/// contador. Pasados <see cref="DiasEnPapelera"/> días se borra de verdad, sin
/// preguntar. Es la red que convierte un botón peligroso en uno reversible —
/// quien borró un préstamo por error tiene dos semanas para darse cuenta.
///
/// QUIÉN PUEDE QUÉ (047). Tres permisos, no uno:
///
///   · <c>reciclaje</c> — mirar la papelera. Es auditoría.
///   · <c>reciclaje_restaurar</c> — deshacer un borrado.
///   · <c>reciclaje_eliminar</c> — borrar para siempre. No tiene vuelta atrás.
///
/// El cliente los pidió separados, y con razón: el que revisa qué se borró no
/// es necesariamente el que puede rematarlo.
///
/// LA PURGA NO CORRE EN EL ARRANQUE. Corre en el primer inicializar del shell,
/// ya con sesión abierta, porque cada baja se audita y la auditoría exige un
/// usuario. Antes del login no hay a quién anotarle la operación.
/// </summary>
public class ReciclajeService
{
    /// <summary>
    /// Días de gracia antes del borrado permanente (pedido del cliente
    /// 2026-09-10: "los archivos eliminados duraran 15 dias").
    /// </summary>
    public const int DiasEnPapelera = 15;

    private readonly ConexionFactory _factory;
    private readonly ReciclajeRepository _reciclaje;
    private readonly AuditoriaService _auditoria;
    private readonly string _raizExpedientes;

    public ReciclajeService(ConexionFactory factory, ReciclajeRepository reciclaje,
        AuditoriaService auditoria, AjustesLocales ajustes)
    {
        _factory = factory;
        _reciclaje = reciclaje;
        _auditoria = auditoria;
        _raizExpedientes = ExpedienteService.CarpetaRaiz(ajustes);
    }

    // ============================================================
    // Lectura
    // ============================================================

    public async Task<IReadOnlyList<ItemReciclaje>> ObtenerAsync(TipoReciclaje tipo,
        CancellationToken ct = default)
    {
        ExigirVer();
        return tipo switch
        {
            TipoReciclaje.Prestamo => await _reciclaje.ObtenerPrestamosAsync(ct),
            TipoReciclaje.Cliente => await _reciclaje.ObtenerClientesAsync(ct),
            _ => await _reciclaje.ObtenerContratosAsync(ct)
        };
    }

    // ============================================================
    // Restaurar
    // ============================================================

    /// <summary>
    /// Devuelve el registro a la vida. Para un préstamo intenta además
    /// recuperar los comprobantes que se hubieran liberado; devuelve el aviso
    /// que hay que mostrarle al usuario, o null si no hubo nada que decir.
    /// </summary>
    public async Task<string?> RestaurarAsync(ItemReciclaje item, CancellationToken ct = default)
    {
        ExigirPermiso(Permisos.ReciclajeRestaurar, "restaurar lo que está en la papelera");

        using var conexion = await _factory.AbrirAsync(ct);
        using var transaccion = await conexion.BeginTransactionAsync(ct);
        try
        {
            string? aviso = null;
            var detalleNcf = string.Empty;

            if (item.Tipo == TipoReciclaje.Prestamo)
            {
                var (recuperados, perdidos) = await _reciclaje.RecuperarNcfDePrestamoAsync(
                    item.Id, conexion, transaccion, ct);

                if (recuperados.Count > 0)
                    detalleNcf += $" Comprobantes devueltos: {string.Join(", ", recuperados)}.";
                if (perdidos.Count > 0)
                {
                    detalleNcf += $" NO se pudieron devolver (ya se emitieron de nuevo): {string.Join(", ", perdidos)}.";
                    aviso = $"El préstamo {item.Codigo} se restauró, pero quedó SIN comprobante fiscal: " +
                            $"{string.Join(", ", perdidos)} ya se {(perdidos.Count == 1 ? "emitió" : "emitieron")} " +
                            "en otro documento mientras estaba eliminado. Asígnale uno nuevo desde el préstamo.";
                }
            }

            await _reciclaje.RestaurarAsync(item.Tipo, item.Id, conexion, transaccion, ct);
            await _auditoria.RegistrarEnTransaccionAsync(AccionAuditoria.Modificar, EntidadDe(item.Tipo), item.Id,
                $"{EtiquetaDe(item.Tipo)} {item.Codigo} ({item.Descripcion}) restaurado desde Reciclaje " +
                $"por {SesionActual.Username}.{detalleNcf}",
                conexion, transaccion, ct);

            await transaccion.CommitAsync(ct);
            Log.Information("Restaurado desde Reciclaje: {Tipo} {Codigo} por {Usuario}",
                item.Tipo, item.Codigo, SesionActual.Username);
            return aviso;
        }
        catch
        {
            await transaccion.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    // ============================================================
    // Borrado permanente
    // ============================================================

    /// <summary>
    /// Borra para siempre. Es irreversible y no hay respaldo: lo único que
    /// queda es la línea de Historial que se escribe acá mismo, con el código,
    /// el nombre y quién lo hizo.
    /// </summary>
    public async Task EliminarDefinitivoAsync(ItemReciclaje item, CancellationToken ct = default)
    {
        ExigirPermiso(Permisos.ReciclajeEliminar, "borrar definitivamente");

        if (item.Tipo == TipoReciclaje.Cliente)
        {
            var prestamos = await _reciclaje.ContarPrestamosDelClienteAsync(item.Id, ct);
            if (prestamos > 0)
                throw new InvalidOperationException(
                    $"No se puede borrar definitivamente a {item.Descripcion}: todavía tiene " +
                    $"{prestamos} préstamo(s) en el sistema, eliminados incluidos. " +
                    "Borra primero esos préstamos desde la gaveta de Préstamos.");
        }

        using var conexion = await _factory.AbrirAsync(ct);
        using var transaccion = await conexion.BeginTransactionAsync(ct);
        var archivos = new List<string>();
        try
        {
            switch (item.Tipo)
            {
                case TipoReciclaje.Prestamo:
                    archivos.AddRange(await _reciclaje.EliminarPrestamoDefinitivoAsync(
                        item.Id, conexion, transaccion, ct));
                    break;
                case TipoReciclaje.Cliente:
                    await _reciclaje.EliminarClienteDefinitivoAsync(item.Id, conexion, transaccion, ct);
                    break;
                default:
                    var ruta = await _reciclaje.EliminarContratoDefinitivoAsync(item.Id, conexion, transaccion, ct);
                    if (ruta is not null) archivos.Add(ruta);
                    break;
            }

            // La auditoria se escribe con el nombre COMPLETO porque despues de
            // este commit no queda fila de donde sacarlo.
            await _auditoria.RegistrarEnTransaccionAsync(AccionAuditoria.Eliminar, EntidadDe(item.Tipo), item.Id,
                $"{EtiquetaDe(item.Tipo)} {item.Codigo} ({item.Descripcion}) BORRADO DEFINITIVAMENTE " +
                $"por {SesionActual.Username}. Esta operación no se puede deshacer.",
                conexion, transaccion, ct);

            await transaccion.CommitAsync(ct);
        }
        catch
        {
            await transaccion.RollbackAsync(CancellationToken.None);
            throw;
        }

        // Los archivos se borran DESPUES del commit y sin tumbar la operacion
        // si fallan: la base ya no los referencia, y un PDF que quedo en el
        // disco es basura, no una inconsistencia.
        BorrarArchivos(archivos);

        Log.Information("Borrado definitivo: {Tipo} {Codigo} por {Usuario}. Archivos: {Cantidad}",
            item.Tipo, item.Codigo, SesionActual.Username, archivos.Count);
    }

    // ============================================================
    // Purga automatica
    // ============================================================

    /// <summary>
    /// Borra lo que ya pasó los <see cref="DiasEnPapelera"/> días. Se llama una
    /// vez por sesión, al abrir el shell.
    ///
    /// NO EXIGE PERMISO: no la pide un usuario, la pide el calendario. Igual
    /// cada baja queda auditada a nombre de quien tenía la sesión abierta, que
    /// es lo más honesto que se puede decir de una tarea automática.
    ///
    /// Nunca propaga: que la papelera no se pueda vaciar no es motivo para
    /// dejar al cliente sin abrir el programa.
    /// </summary>
    public async Task<int> PurgarVencidosAsync(CancellationToken ct = default)
    {
        var borrados = 0;
        try
        {
            var corte = DateTime.UtcNow.AddDays(-DiasEnPapelera);

            // Los prestamos van PRIMERO: un cliente vencido puede estar
            // esperando a que caduque su ultimo prestamo para poder irse.
            foreach (var tipo in new[] { TipoReciclaje.Prestamo, TipoReciclaje.Contrato, TipoReciclaje.Cliente })
            {
                var items = tipo switch
                {
                    TipoReciclaje.Prestamo => await _reciclaje.ObtenerPrestamosAsync(ct),
                    TipoReciclaje.Cliente => await _reciclaje.ObtenerClientesAsync(ct),
                    _ => await _reciclaje.ObtenerContratosAsync(ct)
                };

                foreach (var item in items.Where(i => i.EliminadoAtUtc < corte))
                {
                    try
                    {
                        // Solo cuenta si de verdad se borró: un cliente que
                        // todavía arrastra préstamos se salta, y sumarlo daría
                        // un registro de auditoría que no ocurrió.
                        if (await EliminarSinPermisoAsync(item, ct))
                            borrados++;
                    }
                    catch (Exception ex)
                    {
                        // Uno que no se puede borrar (un cliente que todavia
                        // arrastra prestamos) no puede frenar a los demas.
                        Log.Warning(ex, "Reciclaje: no se pudo purgar {Tipo} {Codigo}", item.Tipo, item.Codigo);
                    }
                }
            }

            if (borrados > 0)
                Log.Information("Reciclaje: {Cantidad} registro(s) borrados por cumplir {Dias} días",
                    borrados, DiasEnPapelera);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Reciclaje: falló la purga automática");
        }
        return borrados;
    }

    /// <summary>
    /// El mismo borrado definitivo, sin el control de permiso. Solo lo usa la
    /// purga; no se expone. Devuelve false cuando el registro se saltó.
    /// </summary>
    private async Task<bool> EliminarSinPermisoAsync(ItemReciclaje item, CancellationToken ct)
    {
        // Un cliente con préstamos todavía en la base no se puede ir: la clave
        // foránea lo impide y dejaría préstamos sin dueño. Se queda esperando a
        // que caduquen ellos primero, que por eso los préstamos van antes.
        if (item.Tipo == TipoReciclaje.Cliente &&
            await _reciclaje.ContarPrestamosDelClienteAsync(item.Id, ct) > 0)
            return false;

        using var conexion = await _factory.AbrirAsync(ct);
        using var transaccion = await conexion.BeginTransactionAsync(ct);
        var archivos = new List<string>();
        try
        {
            switch (item.Tipo)
            {
                case TipoReciclaje.Prestamo:
                    archivos.AddRange(await _reciclaje.EliminarPrestamoDefinitivoAsync(
                        item.Id, conexion, transaccion, ct));
                    break;
                case TipoReciclaje.Cliente:
                    await _reciclaje.EliminarClienteDefinitivoAsync(item.Id, conexion, transaccion, ct);
                    break;
                default:
                    var ruta = await _reciclaje.EliminarContratoDefinitivoAsync(item.Id, conexion, transaccion, ct);
                    if (ruta is not null) archivos.Add(ruta);
                    break;
            }

            await _auditoria.RegistrarEnTransaccionAsync(AccionAuditoria.Eliminar, EntidadDe(item.Tipo), item.Id,
                $"{EtiquetaDe(item.Tipo)} {item.Codigo} ({item.Descripcion}) borrado automáticamente " +
                $"por cumplir {DiasEnPapelera} días en Reciclaje.",
                conexion, transaccion, ct);

            await transaccion.CommitAsync(ct);
        }
        catch
        {
            await transaccion.RollbackAsync(CancellationToken.None);
            throw;
        }

        BorrarArchivos(archivos);
        return true;
    }

    // ============================================================
    // Apoyo
    // ============================================================

    private void BorrarArchivos(IEnumerable<string> rutasRelativas)
    {
        foreach (var relativa in rutasRelativas)
        {
            try
            {
                var absoluta = Path.Combine(_raizExpedientes,
                    relativa.Replace('/', Path.DirectorySeparatorChar));
                if (File.Exists(absoluta))
                    File.Delete(absoluta);
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Reciclaje: no se pudo borrar el archivo {Ruta}", relativa);
            }
        }
    }

    private static void ExigirVer() =>
        ExigirPermiso(Permisos.Reciclaje, "ver Reciclaje");

    private static void ExigirPermiso(string codigo, string queHacer)
    {
        if (!SesionActual.EsAdmin && !SesionActual.TienePermiso(codigo))
            throw new UnauthorizedAccessException(
                $"No tienes permiso para {queHacer}. Pídeselo al administrador.");
    }

    private static string EntidadDe(TipoReciclaje tipo) => tipo switch
    {
        TipoReciclaje.Prestamo => DbNames.Prestamo,
        TipoReciclaje.Cliente => DbNames.Cliente,
        _ => DbNames.Documento
    };

    private static string EtiquetaDe(TipoReciclaje tipo) => tipo switch
    {
        TipoReciclaje.Prestamo => "Préstamo",
        TipoReciclaje.Cliente => "Cliente",
        _ => "Contrato"
    };
}
