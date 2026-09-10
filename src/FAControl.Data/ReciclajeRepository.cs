using MySqlConnector;
using FAControl.Common;
using FAControl.Models;

namespace FAControl.Data;

/// <summary>
/// La papelera (046): préstamos, clientes y contratos eliminados.
///
/// Las tres gavetas leen de tablas distintas pero devuelven la misma forma,
/// porque la pantalla es UNA sola rejilla que cambia de fuente, no tres
/// rejillas que se comportan distinto.
///
/// LAS BAJAS DEFINITIVAS SON DELETE DE VERDAD. Es lo que pidió el cliente y es
/// lo que distingue esta pantalla de un simple filtro: pasados los días de
/// gracia, el registro se va. Lo que NO se va nunca es la auditoría — sus filas
/// no tienen clave foránea contra estas tablas justamente para que Historial
/// sobreviva al borrado.
/// </summary>
public class ReciclajeRepository
{
    private readonly ConexionFactory _factory;

    public ReciclajeRepository(ConexionFactory factory) => _factory = factory;

    // ============================================================
    // Lecturas
    // ============================================================

    /// <summary>
    /// Préstamos eliminados. Trae quién lo borró y por qué: es lo único que
    /// permite decidir si conviene restaurarlo o dejarlo caducar.
    /// </summary>
    public async Task<IReadOnlyList<ItemReciclaje>> ObtenerPrestamosAsync(CancellationToken ct = default)
    {
        using var conexion = await _factory.AbrirAsync(ct);
        using var cmd = conexion.CreateCommand();
        cmd.CommandText = $"""
            SELECT p.id, p.codigo, p.monto_capital, p.deleted_at, p.deleted_motivo,
                   TRIM(CONCAT(c.nombre, ' ', COALESCE(c.apellido, ''))) AS cliente,
                   u.username AS eliminado_por
            FROM {DbNames.Prestamo} p
            JOIN {DbNames.Cliente} c ON c.id = p.cliente_id
            LEFT JOIN {DbNames.Usuario} u ON u.id = p.deleted_by
            WHERE p.deleted_at IS NOT NULL
            ORDER BY p.deleted_at DESC;
            """;

        var items = new List<ItemReciclaje>();
        using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            items.Add(new ItemReciclaje(
                TipoReciclaje.Prestamo,
                reader.GetInt64("id"),
                reader.GetString("codigo"),
                reader.GetString("cliente"),
                reader.GetDecimal("monto_capital"),
                reader.IsDBNull(reader.GetOrdinal("deleted_motivo")) ? null : reader.GetString("deleted_motivo"),
                reader.IsDBNull(reader.GetOrdinal("eliminado_por")) ? null : reader.GetString("eliminado_por"),
                DateTime.SpecifyKind(reader.GetDateTime("deleted_at"), DateTimeKind.Utc)));
        return items;
    }

    /// <summary>
    /// Clientes eliminados. La tabla cliente no guarda quién ni por qué lo
    /// borró (su borrado lógico es anterior a 046), así que esas dos columnas
    /// van vacías: el dato está en Historial.
    /// </summary>
    public async Task<IReadOnlyList<ItemReciclaje>> ObtenerClientesAsync(CancellationToken ct = default)
    {
        using var conexion = await _factory.AbrirAsync(ct);
        using var cmd = conexion.CreateCommand();
        cmd.CommandText = $"""
            SELECT id, cedula, deleted_at,
                   TRIM(CONCAT(nombre, ' ', COALESCE(apellido, ''))) AS completo
            FROM {DbNames.Cliente}
            WHERE deleted_at IS NOT NULL
            ORDER BY deleted_at DESC;
            """;

        var items = new List<ItemReciclaje>();
        using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            items.Add(new ItemReciclaje(
                TipoReciclaje.Cliente,
                reader.GetInt64("id"),
                reader.IsDBNull(reader.GetOrdinal("cedula")) ? "—" : reader.GetString("cedula"),
                reader.GetString("completo"),
                null, null, null,
                DateTime.SpecifyKind(reader.GetDateTime("deleted_at"), DateTimeKind.Utc)));
        return items;
    }

    /// <summary>
    /// Contratos y papeles eliminados del expediente. El "código" de la fila es
    /// el préstamo del que colgaba, que es como el usuario los reconoce.
    /// </summary>
    public async Task<IReadOnlyList<ItemReciclaje>> ObtenerContratosAsync(CancellationToken ct = default)
    {
        using var conexion = await _factory.AbrirAsync(ct);
        using var cmd = conexion.CreateCommand();
        cmd.CommandText = $"""
            SELECT d.id, d.nombre, d.tipo, d.deleted_at,
                   COALESCE(p.codigo, '—') AS prestamo
            FROM {DbNames.Documento} d
            LEFT JOIN {DbNames.Prestamo} p ON p.id = d.prestamo_id
            WHERE d.deleted_at IS NOT NULL
            ORDER BY d.deleted_at DESC;
            """;

        var items = new List<ItemReciclaje>();
        using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            items.Add(new ItemReciclaje(
                TipoReciclaje.Contrato,
                reader.GetInt64("id"),
                reader.GetString("prestamo"),
                reader.GetString("nombre"),
                null,
                reader.GetString("tipo"),
                null,
                DateTime.SpecifyKind(reader.GetDateTime("deleted_at"), DateTimeKind.Utc)));
        return items;
    }

    // ============================================================
    // Restaurar
    // ============================================================

    /// <summary>
    /// Devuelve el registro a la vida. En el préstamo también se limpian quién
    /// y por qué lo borró: si mañana lo vuelven a eliminar, lo que tiene que
    /// quedar escrito es el motivo NUEVO, no el viejo.
    /// </summary>
    public async Task RestaurarAsync(TipoReciclaje tipo, long id, MySqlConnection conexion,
        MySqlTransaction transaccion, CancellationToken ct = default)
    {
        var (tabla, extra) = tipo switch
        {
            TipoReciclaje.Prestamo => (DbNames.Prestamo, ", deleted_by = NULL, deleted_motivo = NULL"),
            TipoReciclaje.Cliente => (DbNames.Cliente, ""),
            _ => (DbNames.Documento, "")
        };

        using var cmd = conexion.CreateCommand();
        cmd.Transaction = transaccion;
        cmd.CommandText = $"UPDATE {tabla} SET deleted_at = NULL{extra} WHERE id = @id;";
        cmd.Parameters.AddWithValue("@id", id);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>
    /// Al restaurar un préstamo, intenta devolverle los comprobantes que se
    /// liberaron cuando se eliminó.
    ///
    /// PUEDE FALLAR, Y ESTÁ BIEN QUE FALLE. Si mientras el préstamo estaba en
    /// la papelera alguien facturó y le tocó uno de esos números, ese
    /// comprobante YA se emitió con otro documento y no se puede devolver: dos
    /// papeles con el mismo NCF es justo lo que la DGII sanciona. Esos van a
    /// <c>Perdidos</c> y el préstamo se restaura sin comprobante, que es la
    /// única salida honesta.
    ///
    /// Los que siguen sin usar se devuelven a su fila y salen de la bolsa.
    /// </summary>
    public async Task<(IReadOnlyList<string> Recuperados, IReadOnlyList<string> Perdidos)>
        RecuperarNcfDePrestamoAsync(long prestamoId, MySqlConnection conexion,
            MySqlTransaction transaccion, CancellationToken ct = default)
    {
        var filas = new List<(long PoolId, string Ncf, string Origen, long OrigenId, bool Usado)>();
        using (var leer = conexion.CreateCommand())
        {
            leer.Transaction = transaccion;
            leer.CommandText = $"""
                SELECT l.id, l.ncf, l.origen_entidad, l.origen_id, l.usado_at
                FROM {DbNames.NcfLiberado} l
                WHERE (l.origen_entidad = 'prestamo' AND l.origen_id = @prestamoId)
                   OR (l.origen_entidad = 'pago' AND l.origen_id IN (
                        SELECT g.id FROM {DbNames.Pago} g
                        JOIN {DbNames.Cuota} c ON c.id = g.cuota_id
                        WHERE c.prestamo_id = @prestamoId))
                ORDER BY l.numero;
                """;
            leer.Parameters.AddWithValue("@prestamoId", prestamoId);
            using var reader = await leer.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                filas.Add((
                    reader.GetInt64("id"),
                    reader.GetString("ncf"),
                    reader.GetString("origen_entidad"),
                    reader.GetInt64("origen_id"),
                    !reader.IsDBNull(reader.GetOrdinal("usado_at"))));
        }

        var recuperados = new List<string>();
        var perdidos = new List<string>();

        foreach (var fila in filas)
        {
            if (fila.Usado)
            {
                perdidos.Add(fila.Ncf);
                continue;
            }

            var tabla = fila.Origen == "prestamo" ? DbNames.Prestamo : DbNames.Pago;
            using (var devolver = conexion.CreateCommand())
            {
                devolver.Transaction = transaccion;
                devolver.CommandText = $"UPDATE {tabla} SET ncf = @ncf WHERE id = @id;";
                devolver.Parameters.AddWithValue("@ncf", fila.Ncf);
                devolver.Parameters.AddWithValue("@id", fila.OrigenId);
                await devolver.ExecuteNonQueryAsync(ct);
            }

            using (var sacar = conexion.CreateCommand())
            {
                sacar.Transaction = transaccion;
                sacar.CommandText = $"DELETE FROM {DbNames.NcfLiberado} WHERE id = @id;";
                sacar.Parameters.AddWithValue("@id", fila.PoolId);
                await sacar.ExecuteNonQueryAsync(ct);
            }

            recuperados.Add(fila.Ncf);
        }

        return (recuperados, perdidos);
    }

    // ============================================================
    // Borrado permanente
    // ============================================================

    /// <summary>
    /// Borra el préstamo de verdad, con todo lo que cuelga de él y en el orden
    /// que exigen las claves foráneas: pagos, cuotas, acta, documentos y al
    /// final el préstamo. Devuelve las rutas relativas de los archivos que
    /// quedaron huérfanos, para que el Service los borre del disco.
    ///
    /// Las filas de ncf_liberado NO se tocan: son el registro de que ese
    /// comprobante volvió a la bolsa, y ese hecho sigue siendo cierto aunque el
    /// préstamo ya no exista.
    /// </summary>
    public async Task<IReadOnlyList<string>> EliminarPrestamoDefinitivoAsync(long id,
        MySqlConnection conexion, MySqlTransaction transaccion, CancellationToken ct = default)
    {
        var rutas = new List<string>();
        using (var leer = conexion.CreateCommand())
        {
            leer.Transaction = transaccion;
            leer.CommandText = $"SELECT ruta_relativa FROM {DbNames.Documento} WHERE prestamo_id = @id;";
            leer.Parameters.AddWithValue("@id", id);
            using var reader = await leer.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                rutas.Add(reader.GetString("ruta_relativa"));
        }

        string[] sentencias =
        [
            $"DELETE g FROM {DbNames.Pago} g JOIN {DbNames.Cuota} c ON c.id = g.cuota_id WHERE c.prestamo_id = @id;",
            $"DELETE FROM {DbNames.Cuota} WHERE prestamo_id = @id;",
            $"DELETE FROM {DbNames.PrestamoActa} WHERE prestamo_id = @id;",
            $"DELETE FROM {DbNames.Documento} WHERE prestamo_id = @id;",
            $"DELETE FROM {DbNames.Prestamo} WHERE id = @id;"
        ];

        foreach (var sentencia in sentencias)
        {
            using var cmd = conexion.CreateCommand();
            cmd.Transaction = transaccion;
            cmd.CommandText = sentencia;
            cmd.Parameters.AddWithValue("@id", id);
            await cmd.ExecuteNonQueryAsync(ct);
        }

        return rutas;
    }

    /// <summary>
    /// Cuántos préstamos cuelgan del cliente, ELIMINADOS INCLUIDOS. Con uno
    /// solo el cliente no se puede borrar de verdad: la clave foránea es
    /// RESTRICT y, más importante, borrarlo dejaría préstamos sin dueño.
    /// </summary>
    public async Task<int> ContarPrestamosDelClienteAsync(long clienteId, CancellationToken ct = default)
    {
        using var conexion = await _factory.AbrirAsync(ct);
        using var cmd = conexion.CreateCommand();
        cmd.CommandText = $"SELECT COUNT(*) FROM {DbNames.Prestamo} WHERE cliente_id = @id;";
        cmd.Parameters.AddWithValue("@id", clienteId);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
    }

    public async Task EliminarClienteDefinitivoAsync(long id, MySqlConnection conexion,
        MySqlTransaction transaccion, CancellationToken ct = default)
    {
        using var cmd = conexion.CreateCommand();
        cmd.Transaction = transaccion;
        cmd.CommandText = $"DELETE FROM {DbNames.Cliente} WHERE id = @id;";
        cmd.Parameters.AddWithValue("@id", id);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>Borra el papel y devuelve su ruta relativa para limpiar el disco.</summary>
    public async Task<string?> EliminarContratoDefinitivoAsync(long id, MySqlConnection conexion,
        MySqlTransaction transaccion, CancellationToken ct = default)
    {
        string? ruta;
        using (var leer = conexion.CreateCommand())
        {
            leer.Transaction = transaccion;
            leer.CommandText = $"SELECT ruta_relativa FROM {DbNames.Documento} WHERE id = @id;";
            leer.Parameters.AddWithValue("@id", id);
            ruta = await leer.ExecuteScalarAsync(ct) as string;
        }

        using var cmd = conexion.CreateCommand();
        cmd.Transaction = transaccion;
        cmd.CommandText = $"DELETE FROM {DbNames.Documento} WHERE id = @id;";
        cmd.Parameters.AddWithValue("@id", id);
        await cmd.ExecuteNonQueryAsync(ct);
        return ruta;
    }

}
