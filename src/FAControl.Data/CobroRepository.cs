using MySqlConnector;
using FAControl.Common;
using FAControl.Models;

namespace FAControl.Data;

/// <summary>
/// Acceso a la tabla cobro (052): agrupa los pagos de una operación y guarda el
/// snapshot del estado previo para poder anularla de forma exacta. Un cobro no
/// se borra: se marca 'anulado' y queda como constancia (igual que una factura).
/// </summary>
public class CobroRepository
{
    private readonly ConexionFactory _factory;

    public CobroRepository(ConexionFactory factory) => _factory = factory;

    /// <summary>Inserta el cobro dentro de la transacción del pago y devuelve su id.</summary>
    public async Task<long> InsertarAsync(Cobro cobro, MySqlConnection conexion,
        MySqlTransaction transaccion, CancellationToken ct = default)
    {
        using var cmd = conexion.CreateCommand();
        cmd.Transaction = transaccion;
        cmd.CommandText = $"""
            INSERT INTO {DbNames.Cobro}
              (prestamo_id, fecha_pago, metodo_pago, monto_total, ncf, estado, snapshot, notas, created_by)
            VALUES
              (@prestamoId, @fechaPago, @metodoPago, @montoTotal, @ncf, 'activo', @snapshot, @notas, @createdBy);
            SELECT LAST_INSERT_ID();
            """;
        cmd.Parameters.AddWithValue("@prestamoId", cobro.PrestamoId);
        cmd.Parameters.AddWithValue("@fechaPago", cobro.FechaPagoUtc);
        cmd.Parameters.AddWithValue("@metodoPago", EnumMap.ADb(cobro.MetodoPago));
        cmd.Parameters.AddWithValue("@montoTotal", cobro.MontoTotal);
        cmd.Parameters.AddWithValue("@ncf", (object?)cobro.Ncf ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@snapshot", cobro.SnapshotJson);
        cmd.Parameters.AddWithValue("@notas", (object?)cobro.Notas ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@createdBy",
            SesionActual.HaySesionActiva ? SesionActual.Id : DBNull.Value);
        return Convert.ToInt64(await cmd.ExecuteScalarAsync(ct));
    }

    /// <summary>
    /// Trae el cobro y lo BLOQUEA (FOR UPDATE) dentro de la transacción de la
    /// anulación: dos anulaciones a la vez no pueden revertir el mismo cobro dos
    /// veces. Devuelve null si no existe.
    /// </summary>
    public async Task<Cobro?> ObtenerParaAnularAsync(long id, MySqlConnection conexion,
        MySqlTransaction transaccion, CancellationToken ct = default)
    {
        using var cmd = conexion.CreateCommand();
        cmd.Transaction = transaccion;
        cmd.CommandText = $"""
            SELECT id, prestamo_id, fecha_pago, metodo_pago, monto_total, ncf, estado,
                   snapshot, notas, created_by, created_at, anulado_at, anulado_por, anulado_motivo
            FROM {DbNames.Cobro}
            WHERE id = @id
            FOR UPDATE;
            """;
        cmd.Parameters.AddWithValue("@id", id);
        using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
            return null;
        return Mapear(reader);
    }

    /// <summary>Marca el cobro como anulado (no se borra: queda como constancia).</summary>
    public async Task MarcarAnuladoAsync(long id, long anuladoPor, string motivo,
        MySqlConnection conexion, MySqlTransaction transaccion, CancellationToken ct = default)
    {
        using var cmd = conexion.CreateCommand();
        cmd.Transaction = transaccion;
        cmd.CommandText = $"""
            UPDATE {DbNames.Cobro}
            SET estado = 'anulado', anulado_at = UTC_TIMESTAMP(),
                anulado_por = @anuladoPor, anulado_motivo = @motivo
            WHERE id = @id;
            """;
        cmd.Parameters.AddWithValue("@anuladoPor", anuladoPor);
        cmd.Parameters.AddWithValue("@motivo", motivo);
        cmd.Parameters.AddWithValue("@id", id);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static Cobro Mapear(MySqlDataReader reader) => new()
    {
        Id = reader.GetInt64("id"),
        PrestamoId = reader.GetInt64("prestamo_id"),
        FechaPagoUtc = DateTime.SpecifyKind(reader.GetDateTime("fecha_pago"), DateTimeKind.Utc),
        MetodoPago = EnumMap.MetodoPagoDeDb(reader.GetString("metodo_pago")),
        MontoTotal = reader.GetDecimal("monto_total"),
        Ncf = reader.IsDBNull(reader.GetOrdinal("ncf")) ? null : reader.GetString("ncf"),
        Estado = EnumMap.EstadoCobroDeDb(reader.GetString("estado")),
        SnapshotJson = reader.GetString("snapshot"),
        Notas = reader.IsDBNull(reader.GetOrdinal("notas")) ? null : reader.GetString("notas"),
        CreatedBy = reader.IsDBNull(reader.GetOrdinal("created_by")) ? null : reader.GetInt64("created_by"),
        CreatedAtUtc = DateTime.SpecifyKind(reader.GetDateTime("created_at"), DateTimeKind.Utc),
        AnuladoAtUtc = reader.IsDBNull(reader.GetOrdinal("anulado_at"))
            ? null : DateTime.SpecifyKind(reader.GetDateTime("anulado_at"), DateTimeKind.Utc),
        AnuladoPor = reader.IsDBNull(reader.GetOrdinal("anulado_por")) ? null : reader.GetInt64("anulado_por"),
        AnuladoMotivo = reader.IsDBNull(reader.GetOrdinal("anulado_motivo")) ? null : reader.GetString("anulado_motivo")
    };
}
