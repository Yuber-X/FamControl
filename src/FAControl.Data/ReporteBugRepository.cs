using MySqlConnector;
using FAControl.Common;
using FAControl.Models;

namespace FAControl.Data;

/// <summary>
/// Acceso a la tabla reporte_bug (053): historial acumulado de reportes al
/// técnico. Solo se inserta y se lee; nunca se edita ni se borra una fila.
/// </summary>
public class ReporteBugRepository
{
    private readonly ConexionFactory _factory;

    public ReporteBugRepository(ConexionFactory factory) => _factory = factory;

    /// <summary>Inserta un reporte y devuelve su id.</summary>
    public async Task<long> InsertarAsync(ReporteBug reporte, CancellationToken ct = default)
    {
        await using var conexion = await _factory.AbrirAsync(ct);
        using var cmd = conexion.CreateCommand();
        cmd.CommandText = $"""
            INSERT INTO {DbNames.ReporteBug}
              (fecha_utc, usuario_id, usuario_nombre, rol, origen, pantalla, seccion,
               descripcion, app_version, metadatos, enviado)
            VALUES
              (@fecha, @usuarioId, @usuarioNombre, @rol, @origen, @pantalla, @seccion,
               @descripcion, @appVersion, @metadatos, @enviado);
            SELECT LAST_INSERT_ID();
            """;
        cmd.Parameters.AddWithValue("@fecha", reporte.FechaUtc);
        cmd.Parameters.AddWithValue("@usuarioId", (object?)reporte.UsuarioId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@usuarioNombre", (object?)reporte.UsuarioNombre ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@rol", (object?)reporte.Rol ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@origen", OrigenADb(reporte.Origen));
        cmd.Parameters.AddWithValue("@pantalla", (object?)reporte.Pantalla ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@seccion", (object?)reporte.Seccion ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@descripcion", reporte.Descripcion);
        cmd.Parameters.AddWithValue("@appVersion", (object?)reporte.AppVersion ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@metadatos", (object?)reporte.Metadatos ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@enviado", reporte.Enviado ? 1 : 0);
        return Convert.ToInt64(await cmd.ExecuteScalarAsync(ct));
    }

    /// <summary>Marca un reporte como ya enviado por correo.</summary>
    public async Task MarcarEnviadoAsync(long id, CancellationToken ct = default)
    {
        await using var conexion = await _factory.AbrirAsync(ct);
        using var cmd = conexion.CreateCommand();
        cmd.CommandText = $"UPDATE {DbNames.ReporteBug} SET enviado = 1 WHERE id = @id;";
        cmd.Parameters.AddWithValue("@id", id);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>El historial completo, lo más reciente primero.</summary>
    public async Task<IReadOnlyList<ReporteBug>> ObtenerTodosAsync(int limite = 500,
        CancellationToken ct = default)
    {
        var lista = new List<ReporteBug>();
        await using var conexion = await _factory.AbrirAsync(ct);
        using var cmd = conexion.CreateCommand();
        cmd.CommandText = $"""
            SELECT id, fecha_utc, usuario_id, usuario_nombre, rol, origen, pantalla,
                   seccion, descripcion, app_version, metadatos, enviado
            FROM {DbNames.ReporteBug}
            ORDER BY id DESC
            LIMIT @limite;
            """;
        cmd.Parameters.AddWithValue("@limite", limite);
        await using var lector = await cmd.ExecuteReaderAsync(ct);
        while (await lector.ReadAsync(ct))
            lista.Add(Mapear(lector));
        return lista;
    }

    private static ReporteBug Mapear(MySqlDataReader r) => new()
    {
        Id = r.GetInt64(0),
        FechaUtc = r.GetDateTime(1),
        UsuarioId = r.IsDBNull(2) ? null : r.GetInt64(2),
        UsuarioNombre = r.IsDBNull(3) ? null : r.GetString(3),
        Rol = r.IsDBNull(4) ? null : r.GetString(4),
        Origen = OrigenDeDb(r.GetString(5)),
        Pantalla = r.IsDBNull(6) ? null : r.GetString(6),
        Seccion = r.IsDBNull(7) ? null : r.GetString(7),
        Descripcion = r.GetString(8),
        AppVersion = r.IsDBNull(9) ? null : r.GetString(9),
        Metadatos = r.IsDBNull(10) ? null : r.GetString(10),
        Enviado = r.GetInt32(11) == 1
    };

    private static string OrigenADb(OrigenReporte o) =>
        o == OrigenReporte.Programador ? "programador" : "cliente";

    private static OrigenReporte OrigenDeDb(string v) =>
        v == "programador" ? OrigenReporte.Programador : OrigenReporte.Cliente;
}
