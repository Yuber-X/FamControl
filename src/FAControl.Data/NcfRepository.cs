using MySqlConnector;
using FAControl.Common;
using FAControl.Models;

namespace FAControl.Data;

/// <summary>
/// Secuencia de comprobantes fiscales (012_ncf.sql). La reserva del siguiente
/// NCF es atómica (SELECT ... FOR UPDATE dentro de la transacción del préstamo):
/// dos préstamos simultáneos jamás reciben el mismo comprobante, y un rollback
/// no consume el número.
///
/// UNA SECUENCIA POR MODO (030). Cada estancia lleva su propio rango: un negocio
/// de varios rubros puede tener una autorización de la DGII por cada uno, o hasta
/// otro RNC. Compartir el rango entregaría comprobantes que la DGII espera de un
/// único libro de ventas. El modo llega por parámetro y no se lee de SesionActual
/// aquí: así los tests pueden probar dos estancias sin simular logins.
/// </summary>
public class NcfRepository
{
    private readonly ConexionFactory _factory;

    public NcfRepository(ConexionFactory factory) => _factory = factory;

    /// <summary>La secuencia activa DE ESE MODO, o null si esa estancia no configuró ninguna.</summary>
    public async Task<NcfSecuencia?> ObtenerActivaAsync(ModoApp modo, CancellationToken ct = default)
    {
        using var conexion = await _factory.AbrirAsync(ct);
        using var cmd = conexion.CreateCommand();
        cmd.CommandText = $"""
            SELECT id, prefijo, largo, proxima, fin_rango, vencimiento, activo
            FROM {DbNames.NcfSecuencia}
            WHERE modo = @modo AND activo = 1
            ORDER BY id
            LIMIT 1;
            """;
        cmd.Parameters.AddWithValue("@modo", modo.ClaveDb());
        using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
            return null;
        return Mapear(reader);
    }

    /// <summary>Crea o actualiza la secuencia de ese modo (upsert por modo + prefijo).</summary>
    public async Task GuardarAsync(ModoApp modo, NcfSecuencia secuencia, CancellationToken ct = default)
    {
        using var conexion = await _factory.AbrirAsync(ct);
        using var cmd = conexion.CreateCommand();
        cmd.CommandText = $"""
            INSERT INTO {DbNames.NcfSecuencia}
              (modo, prefijo, largo, proxima, fin_rango, vencimiento, activo)
            VALUES
              (@modo, @prefijo, @largo, @proxima, @fin, @vencimiento, @activo)
            ON DUPLICATE KEY UPDATE
              largo = @largo, proxima = @proxima, fin_rango = @fin,
              vencimiento = @vencimiento, activo = @activo, updated_at = UTC_TIMESTAMP();
            """;
        cmd.Parameters.AddWithValue("@modo", modo.ClaveDb());
        cmd.Parameters.AddWithValue("@prefijo", secuencia.Prefijo);
        cmd.Parameters.AddWithValue("@largo", secuencia.Largo);
        cmd.Parameters.AddWithValue("@proxima", secuencia.Proxima);
        cmd.Parameters.AddWithValue("@fin", (object?)secuencia.FinRango ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@vencimiento",
            (object?)secuencia.Vencimiento?.ToDateTime(TimeOnly.MinValue) ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@activo", secuencia.Activo);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>
    /// Desactiva las secuencias DE ESE MODO (esa estancia dejó de usar NCF
    /// local). Las de las demás no se tocan: apagar el comprobante del punto de
    /// venta no puede dejar sin numeración a los préstamos.
    /// </summary>
    public async Task DesactivarTodasAsync(ModoApp modo, CancellationToken ct = default)
    {
        using var conexion = await _factory.AbrirAsync(ct);
        using var cmd = conexion.CreateCommand();
        cmd.CommandText =
            $"UPDATE {DbNames.NcfSecuencia} SET activo = 0, updated_at = UTC_TIMESTAMP() WHERE modo = @modo;";
        cmd.Parameters.AddWithValue("@modo", modo.ClaveDb());
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>
    /// Adopta como PREDETERMINADO el comprobante que se acaba de usar a mano,
    /// para que la secuencia siga a partir de él (pedido del cliente
    /// 2026-09-03: "si se digita un NCF y la operación sale bien, ese mismo NCF
    /// se toma como el predeterminado y se agrega en Configuración para
    /// continuar la secuencia").
    ///
    /// Devuelve true si movió algo. No hace nada —y no falla— cuando:
    ///  * el texto no tiene forma de comprobante de la DGII, o
    ///  * es de la MISMA serie y su número ya quedó atrás.
    ///
    /// Ese segundo caso es deliberado y es la única parte donde no se sigue el
    /// pedido al pie de la letra: retroceder la secuencia dentro de la misma
    /// serie volvería a entregar números ya consumidos, que la DGII prohíbe
    /// reusar y que las claves únicas (uq_prestamo_ncf, uq_pago_ncf) rechazarían
    /// más tarde con un error de base de datos en la cara del cajero. Si la
    /// serie CAMBIA sí se adopta tal cual: un talonario nuevo trae su propia
    /// numeración y no pisa nada.
    ///
    /// El rango y el vencimiento se conservan si la serie es la misma; si es
    /// otra quedan sin tope hasta que el Admin cargue la autorización.
    /// </summary>
    public async Task<bool> AdoptarComoPredeterminadaAsync(ModoApp modo, string? ncfUsado,
        CancellationToken ct = default)
    {
        if (NcfSecuencia.Descomponer(ncfUsado) is not { } partes)
            return false;
        var (prefijo, numero, largo) = partes;
        var siguiente = numero + 1;

        using var conexion = await _factory.AbrirAsync(ct);
        using var transaccion = await conexion.BeginTransactionAsync(ct);
        try
        {
            NcfSecuencia? activa = null;
            using (var select = conexion.CreateCommand())
            {
                select.Transaction = transaccion;
                select.CommandText = $"""
                    SELECT id, prefijo, largo, proxima, fin_rango, vencimiento, activo
                    FROM {DbNames.NcfSecuencia}
                    WHERE modo = @modo AND activo = 1
                    ORDER BY id
                    LIMIT 1
                    FOR UPDATE;
                    """;
                select.Parameters.AddWithValue("@modo", modo.ClaveDb());
                using var reader = await select.ExecuteReaderAsync(ct);
                if (await reader.ReadAsync(ct))
                    activa = Mapear(reader);
            }

            if (activa is not null && activa.Prefijo == prefijo && siguiente <= activa.Proxima)
                return false;

            // Serie distinta: la anterior se apaga para que ObtenerActivaAsync no
            // siga devolviéndola (toma la PRIMERA activa por id, no la última).
            if (activa is null || activa.Prefijo != prefijo)
            {
                using var apagar = conexion.CreateCommand();
                apagar.Transaction = transaccion;
                apagar.CommandText = $"UPDATE {DbNames.NcfSecuencia} " +
                    "SET activo = 0, updated_at = UTC_TIMESTAMP() WHERE modo = @modo AND activo = 1;";
                apagar.Parameters.AddWithValue("@modo", modo.ClaveDb());
                await apagar.ExecuteNonQueryAsync(ct);
            }

            using (var guardar = conexion.CreateCommand())
            {
                guardar.Transaction = transaccion;
                // El rango y el vencimiento solo se conservan si la serie es la
                // misma; una serie nueva queda sin tope hasta que el Admin cargue
                // la autorización de la DGII en Configuración.
                guardar.CommandText = $"""
                    INSERT INTO {DbNames.NcfSecuencia}
                      (modo, prefijo, largo, proxima, fin_rango, vencimiento, activo)
                    VALUES
                      (@modo, @prefijo, @largo, @proxima, NULL, NULL, 1)
                    ON DUPLICATE KEY UPDATE
                      largo = @largo, proxima = @proxima, activo = 1,
                      updated_at = UTC_TIMESTAMP();
                    """;
                guardar.Parameters.AddWithValue("@modo", modo.ClaveDb());
                guardar.Parameters.AddWithValue("@prefijo", prefijo);
                guardar.Parameters.AddWithValue("@largo", largo);
                guardar.Parameters.AddWithValue("@proxima", siguiente);
                await guardar.ExecuteNonQueryAsync(ct);
            }

            await transaccion.CommitAsync(ct);
            return true;
        }
        catch
        {
            await transaccion.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    /// <summary>
    /// Reserva el siguiente NCF de la secuencia activa DENTRO de la transacción
    /// dada. Tira si no hay secuencia activa, está vencida o agotada.
    /// </summary>
    public async Task<string> ReservarSiguienteAsync(ModoApp modo, MySqlConnection conexion,
        MySqlTransaction transaccion, DateOnly hoy, CancellationToken ct = default)
    {
        NcfSecuencia secuencia;
        using (var select = conexion.CreateCommand())
        {
            select.Transaction = transaccion;
            select.CommandText = $"""
                SELECT id, prefijo, largo, proxima, fin_rango, vencimiento, activo
                FROM {DbNames.NcfSecuencia}
                WHERE modo = @modo AND activo = 1
                ORDER BY id
                LIMIT 1
                FOR UPDATE;
                """;
            select.Parameters.AddWithValue("@modo", modo.ClaveDb());
            using var reader = await select.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct))
                throw new InvalidOperationException(
                    $"{IdentidadModo.De(modo).Nombre} no tiene una secuencia de comprobantes fiscales " +
                    "configurada. Configurala en Configuración → Comprobante fiscal. " +
                    "Cada estancia lleva la suya: la de otra estancia no sirve aquí.");
            secuencia = Mapear(reader);
        }

        if (secuencia.EstaVencida(hoy))
            throw new InvalidOperationException(
                $"La secuencia de comprobantes {secuencia.Prefijo} venció el {secuencia.Vencimiento:dd/MM/yyyy}. " +
                "Solicita una nueva a la DGII y actualiza la configuración.");

        // La bolsa de liberados va ANTES de avanzar la secuencia (046): un
        // comprobante que se devolvio al eliminar un prestamo deja un hueco en
        // el rango autorizado, y la DGII espera el rango completo. Rellenarlo
        // es lo correcto; seguir de largo lo dejaria abierto para siempre.
        //
        // Va despues del control de vencimiento y ANTES del de agotado a
        // proposito: de un rango VENCIDO no se puede emitir nada, ni siquiera
        // un numero devuelto; pero un rango AGOTADO con un numero devuelto
        // adentro todavia puede emitir ese numero — es suyo y nunca se uso.
        var reusado = await TomarLiberadoAsync(modo, secuencia.Prefijo, conexion, transaccion, ct);
        if (reusado is not null)
            return reusado;

        if (secuencia.EstaAgotada)
            throw new InvalidOperationException(
                $"La secuencia de comprobantes {secuencia.Prefijo} se agotó (fin del rango autorizado). " +
                "Solicita una nueva a la DGII y actualiza la configuración.");

        var ncf = secuencia.Formatear(secuencia.Proxima);

        using (var update = conexion.CreateCommand())
        {
            update.Transaction = transaccion;
            update.CommandText = $"""
                UPDATE {DbNames.NcfSecuencia}
                SET proxima = proxima + 1, updated_at = UTC_TIMESTAMP()
                WHERE id = @id;
                """;
            update.Parameters.AddWithValue("@id", secuencia.Id);
            await update.ExecuteNonQueryAsync(ct);
        }

        return ncf;
    }

    /// <summary>
    /// Toma el comprobante liberado más bajo que quede disponible para ese modo
    /// y prefijo, y lo marca como usado. Devuelve null si la bolsa está vacía.
    ///
    /// Se llama DENTRO de la transacción de la venta y con FOR UPDATE: dos
    /// cajas cobrando a la vez no pueden llevarse el mismo número devuelto.
    ///
    /// La fila no se borra al usarla. Queda como rastro de que ese número se
    /// emitió dos veces y de cuándo, que es justo lo que habría que mostrarle
    /// a la DGII si alguna vez pregunta.
    /// </summary>
    private static async Task<string?> TomarLiberadoAsync(ModoApp modo, string prefijo,
        MySqlConnection conexion, MySqlTransaction transaccion, CancellationToken ct)
    {
        long id;
        string ncf;
        using (var select = conexion.CreateCommand())
        {
            select.Transaction = transaccion;
            select.CommandText = $"""
                SELECT id, ncf
                FROM {DbNames.NcfLiberado}
                WHERE modo = @modo AND prefijo = @prefijo AND usado_at IS NULL
                ORDER BY numero
                LIMIT 1
                FOR UPDATE;
                """;
            select.Parameters.AddWithValue("@modo", modo.ClaveDb());
            select.Parameters.AddWithValue("@prefijo", prefijo);
            using var reader = await select.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct))
                return null;
            id = reader.GetInt64("id");
            ncf = reader.GetString("ncf");
        }

        using (var update = conexion.CreateCommand())
        {
            update.Transaction = transaccion;
            update.CommandText = $"""
                UPDATE {DbNames.NcfLiberado}
                SET usado_at = UTC_TIMESTAMP()
                WHERE id = @id;
                """;
            update.Parameters.AddWithValue("@id", id);
            await update.ExecuteNonQueryAsync(ct);
        }

        return ncf;
    }

    /// <summary>
    /// Devuelve a la bolsa los comprobantes de un préstamo que se está
    /// eliminando: el del contrato y el de cada cobro (041). Deja el `ncf` de
    /// esas filas en NULL y devuelve la lista de lo liberado, en orden.
    ///
    /// LO DEL NULL NO ES OPCIONAL. `uq_prestamo_ncf` y `uq_pago_ncf` prohíben
    /// dos filas con el mismo comprobante; si el número se quedara escrito en
    /// el préstamo eliminado, la próxima venta que intentara reusarlo chocaría
    /// contra la clave única. El número no se pierde: queda en `ncf_liberado`
    /// y en la descripción de auditoría que escribe el servicio.
    ///
    /// Un NCF que no se puede descomponer (uno digitado a mano con una forma
    /// rara) se salta en silencio: no se sabe a qué rango devolverlo, y
    /// inventarlo sería peor que dejarlo quieto.
    /// </summary>
    public async Task<IReadOnlyList<string>> LiberarDePrestamoAsync(long prestamoId, ModoApp modo,
        long usuarioId, MySqlConnection conexion, MySqlTransaction transaccion,
        CancellationToken ct = default)
    {
        var encontrados = new List<(string Origen, long Id, string Ncf)>();
        using (var select = conexion.CreateCommand())
        {
            select.Transaction = transaccion;
            select.CommandText = $"""
                SELECT 'prestamo' AS origen, id AS fila_id, ncf
                FROM {DbNames.Prestamo}
                WHERE id = @prestamoId AND ncf IS NOT NULL
                UNION ALL
                SELECT 'pago' AS origen, p.id AS fila_id, p.ncf
                FROM {DbNames.Pago} p
                JOIN {DbNames.Cuota} c ON c.id = p.cuota_id
                WHERE c.prestamo_id = @prestamoId AND p.ncf IS NOT NULL
                ORDER BY origen, fila_id;
                """;
            select.Parameters.AddWithValue("@prestamoId", prestamoId);
            using var reader = await select.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                encontrados.Add((reader.GetString("origen"), reader.GetInt64("fila_id"), reader.GetString("ncf")));
        }

        var liberados = new List<string>();
        foreach (var (origen, filaId, ncf) in encontrados)
        {
            var partes = NcfSecuencia.Descomponer(ncf);
            // Sin forma reconocible no se sabe a que rango devolverlo. Se deja
            // quieto: el servicio informa lo que SI se libero, y lo que no
            // aparece en esa lista es lo que no se pudo.
            if (partes is null)
                continue;

            using (var insertar = conexion.CreateCommand())
            {
                insertar.Transaction = transaccion;
                // INSERT IGNORE por el UNIQUE de ncf: si ese número ya estuvo
                // en la bolsa alguna vez, se respeta la fila vieja.
                insertar.CommandText = $"""
                    INSERT IGNORE INTO {DbNames.NcfLiberado}
                        (modo, prefijo, numero, largo, ncf, origen_entidad, origen_id, liberado_por)
                    VALUES (@modo, @prefijo, @numero, @largo, @ncf, @origen, @origenId, @usuarioId);
                    """;
                insertar.Parameters.AddWithValue("@modo", modo.ClaveDb());
                insertar.Parameters.AddWithValue("@prefijo", partes.Value.Prefijo);
                insertar.Parameters.AddWithValue("@numero", partes.Value.Numero);
                insertar.Parameters.AddWithValue("@largo", partes.Value.Largo);
                insertar.Parameters.AddWithValue("@ncf", ncf);
                insertar.Parameters.AddWithValue("@origen", origen);
                insertar.Parameters.AddWithValue("@origenId", filaId);
                insertar.Parameters.AddWithValue("@usuarioId", usuarioId);
                await insertar.ExecuteNonQueryAsync(ct);
            }

            using (var limpiar = conexion.CreateCommand())
            {
                limpiar.Transaction = transaccion;
                var tabla = origen == "prestamo" ? DbNames.Prestamo : DbNames.Pago;
                limpiar.CommandText = $"UPDATE {tabla} SET ncf = NULL WHERE id = @id;";
                limpiar.Parameters.AddWithValue("@id", filaId);
                await limpiar.ExecuteNonQueryAsync(ct);
            }

            liberados.Add(ncf);
        }

        return liberados;
    }

    /// <summary>
    /// Devuelve a la bolsa el/los comprobante(s) de un cobro que se anula (052).
    /// Misma lógica que <see cref="LiberarDePrestamoAsync"/> pero acotada a los
    /// pagos de UN cobro: deja el `ncf` de esas filas en NULL (lo exige
    /// uq_pago_ncf para poder reusar el número) y lo guarda en ncf_liberado con
    /// su rastro. El número no se pierde: rellena el hueco del rango autorizado,
    /// que es lo que la DGII espera. Devuelve lo liberado, en orden.
    /// </summary>
    public async Task<IReadOnlyList<string>> LiberarDeCobroAsync(long cobroId, ModoApp modo,
        long usuarioId, MySqlConnection conexion, MySqlTransaction transaccion,
        CancellationToken ct = default)
    {
        var encontrados = new List<(long Id, string Ncf)>();
        using (var select = conexion.CreateCommand())
        {
            select.Transaction = transaccion;
            select.CommandText = $"""
                SELECT id, ncf
                FROM {DbNames.Pago}
                WHERE cobro_id = @cobroId AND ncf IS NOT NULL
                ORDER BY id;
                """;
            select.Parameters.AddWithValue("@cobroId", cobroId);
            using var reader = await select.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                encontrados.Add((reader.GetInt64("id"), reader.GetString("ncf")));
        }

        var liberados = new List<string>();
        foreach (var (filaId, ncf) in encontrados)
        {
            var partes = NcfSecuencia.Descomponer(ncf);
            // Sin forma reconocible no se sabe a qué rango devolverlo: se deja quieto.
            if (partes is null)
                continue;

            using (var insertar = conexion.CreateCommand())
            {
                insertar.Transaction = transaccion;
                insertar.CommandText = $"""
                    INSERT IGNORE INTO {DbNames.NcfLiberado}
                        (modo, prefijo, numero, largo, ncf, origen_entidad, origen_id, liberado_por)
                    VALUES (@modo, @prefijo, @numero, @largo, @ncf, 'pago', @origenId, @usuarioId);
                    """;
                insertar.Parameters.AddWithValue("@modo", modo.ClaveDb());
                insertar.Parameters.AddWithValue("@prefijo", partes.Value.Prefijo);
                insertar.Parameters.AddWithValue("@numero", partes.Value.Numero);
                insertar.Parameters.AddWithValue("@largo", partes.Value.Largo);
                insertar.Parameters.AddWithValue("@ncf", ncf);
                insertar.Parameters.AddWithValue("@origenId", filaId);
                insertar.Parameters.AddWithValue("@usuarioId", usuarioId);
                await insertar.ExecuteNonQueryAsync(ct);
            }

            using (var limpiar = conexion.CreateCommand())
            {
                limpiar.Transaction = transaccion;
                limpiar.CommandText = $"UPDATE {DbNames.Pago} SET ncf = NULL WHERE id = @id;";
                limpiar.Parameters.AddWithValue("@id", filaId);
                await limpiar.ExecuteNonQueryAsync(ct);
            }

            liberados.Add(ncf);
        }

        return liberados;
    }

    private static NcfSecuencia Mapear(MySqlDataReader reader) => new()
    {
        Id = reader.GetInt32("id"),
        Prefijo = reader.GetString("prefijo"),
        Largo = reader.GetInt32("largo"),
        Proxima = reader.GetInt64("proxima"),
        FinRango = reader.IsDBNull(reader.GetOrdinal("fin_rango")) ? null : reader.GetInt64("fin_rango"),
        Vencimiento = reader.IsDBNull(reader.GetOrdinal("vencimiento"))
            ? null
            : DateOnly.FromDateTime(reader.GetDateTime("vencimiento")),
        Activo = reader.GetBoolean("activo")
    };
}
