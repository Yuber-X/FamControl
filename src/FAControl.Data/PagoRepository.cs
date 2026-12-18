using MySqlConnector;
using FAControl.Common;
using FAControl.Models;

namespace FAControl.Data;

/// <summary>
/// Acceso a la tabla pago. Un pago registrado NUNCA se modifica ni se borra:
/// los errores se corrigen con un pago compensatorio negativo (regla contable).
/// Por eso aquí solo hay INSERT (transaccional) y SELECT.
/// </summary>
public class PagoRepository
{
    private readonly ConexionFactory _factory;

    public PagoRepository(ConexionFactory factory) => _factory = factory;

    /// <summary>Inserta un abono dentro de la transacción del cobro.</summary>
    public async Task<long> InsertarAsync(Pago pago, MySqlConnection conexion,
        MySqlTransaction transaccion, CancellationToken ct = default)
    {
        using var cmd = conexion.CreateCommand();
        cmd.Transaction = transaccion;
        cmd.CommandText = $"""
            INSERT INTO {DbNames.Pago}
              (cuota_id, cobro_id, numero_recibo, fecha_pago, monto_pagado, monto_interes, monto_capital, metodo_pago, ncf, notas, created_by)
            VALUES
              (@cuotaId, @cobroId, @numeroRecibo, @fechaPago, @montoPagado, @montoInteres, @montoCapital, @metodoPago, @ncf, @notas, @createdBy);
            SELECT LAST_INSERT_ID();
            """;
        cmd.Parameters.AddWithValue("@cuotaId", pago.CuotaId);
        cmd.Parameters.AddWithValue("@cobroId", (object?)pago.CobroId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@numeroRecibo", pago.NumeroRecibo);
        cmd.Parameters.AddWithValue("@fechaPago", pago.FechaPagoUtc);
        cmd.Parameters.AddWithValue("@montoPagado", pago.MontoPagado);
        cmd.Parameters.AddWithValue("@montoInteres", pago.MontoInteres);
        cmd.Parameters.AddWithValue("@montoCapital", pago.MontoCapital);
        cmd.Parameters.AddWithValue("@metodoPago", EnumMap.ADb(pago.MetodoPago));
        // Solo la fila principal del cobro lleva comprobante; el resto va NULL
        // (uq_pago_ncf rechazaria el duplicado, y ademas seria falso: un cobro
        // es UN documento fiscal aunque toque varias cuotas).
        cmd.Parameters.AddWithValue("@ncf", (object?)pago.Ncf ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@notas", (object?)pago.Notas ?? DBNull.Value);
        // Quién cobró: la sesión activa. NULL si (por alguna razón) no hay sesión.
        cmd.Parameters.AddWithValue("@createdBy",
            SesionActual.HaySesionActiva ? SesionActual.Id : DBNull.Value);
        return Convert.ToInt64(await cmd.ExecuteScalarAsync(ct));
    }

    /// <summary>
    /// Borrado suave (deleted_at) de todas las filas de pago de un cobro que se
    /// está anulando (052). No se tocan los montos ni el recibo: el pago queda
    /// como constancia histórica, solo deja de contar para saldos y listados.
    /// </summary>
    public async Task MarcarEliminadosDeCobroAsync(long cobroId, MySqlConnection conexion,
        MySqlTransaction transaccion, CancellationToken ct = default)
    {
        using var cmd = conexion.CreateCommand();
        cmd.Transaction = transaccion;
        cmd.CommandText = $"""
            UPDATE {DbNames.Pago}
            SET deleted_at = UTC_TIMESTAMP(), updated_at = UTC_TIMESTAMP()
            WHERE cobro_id = @cobroId AND deleted_at IS NULL;
            """;
        cmd.Parameters.AddWithValue("@cobroId", cobroId);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>Historial de pagos recientes para la pantalla de Cobros.</summary>
    public async Task<IReadOnlyList<PagoResumen>> ObtenerRecientesAsync(int limite = 20, CancellationToken ct = default)
    {
        using var conexion = await _factory.AbrirAsync(ct);
        using var cmd = conexion.CreateCommand();
        cmd.CommandText = $"""
            SELECT g.id, g.cobro_id, g.numero_recibo, g.fecha_pago, g.monto_pagado, g.metodo_pago,
                   q.numero_cuota, p.codigo AS prestamo_codigo,
                   CONCAT(c.nombre, ' ', c.apellido) AS cliente_nombre
            FROM {DbNames.Pago} g
            JOIN {DbNames.Cuota} q ON q.id = g.cuota_id
            JOIN {DbNames.Prestamo} p ON p.id = q.prestamo_id AND p.deleted_at IS NULL
            JOIN {DbNames.Cliente} c ON c.id = p.cliente_id
            WHERE g.deleted_at IS NULL
            ORDER BY g.id DESC
            LIMIT @limite;
            """;
        cmd.Parameters.AddWithValue("@limite", limite);

        var pagos = new List<PagoResumen>();
        using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            pagos.Add(new PagoResumen(
                reader.GetInt64("id"),
                reader.GetString("numero_recibo"),
                DateTime.SpecifyKind(reader.GetDateTime("fecha_pago"), DateTimeKind.Utc),
                reader.GetString("cliente_nombre"),
                reader.GetString("prestamo_codigo"),
                reader.GetInt32("numero_cuota"),
                reader.GetDecimal("monto_pagado"),
                EnumMap.MetodoPagoDeDb(reader.GetString("metodo_pago")),
                reader.IsDBNull(reader.GetOrdinal("cobro_id")) ? null : reader.GetInt64("cobro_id")));
        }
        return pagos;
    }
}
