using MySqlConnector;
using FAControl.Common;
using FAControl.Models;

namespace FAControl.Data;

/// <summary>
/// Lee la cartera de crédito tal como la necesita el reporte al buró.
///
/// Son dos consultas y no una por préstamo: con la cartera entera a reportar,
/// pedir las cuotas de a un préstamo serían cientos de viajes a MySQL. Se
/// traen los préstamos por un lado, todas sus cuotas por el otro, y se arman
/// en memoria.
///
/// El cálculo de estatus y atrasos NO vive acá: está en
/// <c>CalculadorBuro</c>, sin base de datos, para poder probarlo.
/// </summary>
public class BuroRepository
{
    private readonly ConexionFactory _factory;

    public BuroRepository(ConexionFactory factory) => _factory = factory;

    /// <summary>
    /// Los préstamos a reportar: los de la cartera de crédito (PrestControl y
    /// AutoControl), sin los eliminados. DealControl queda afuera porque sus
    /// ventas de vehículos no son el "PRODUCTO PRESTAMO" de la estructura.
    /// </summary>
    public async Task<IReadOnlyList<PrestamoParaBuro>> ObtenerCarteraAsync(CancellationToken ct = default)
    {
        using var conexion = await _factory.AbrirAsync(ct);

        var prestamos = await LeerPrestamosAsync(conexion, ct);
        if (prestamos.Count == 0)
            return [];

        var cuotas = await LeerCuotasAsync(conexion, prestamos.Keys, ct);

        return [.. prestamos.Select(par => par.Value with
        {
            Cuotas = cuotas.TryGetValue(par.Key, out var lista) ? lista : []
        })];
    }

    /// <summary>
    /// Clasifica un préstamo para el buró. Se hace desde la pantalla del
    /// reporte y no solo desde el formulario de préstamo porque la cartera
    /// vieja llegó sin clasificar: ponerle el tipo a doscientos préstamos
    /// abriendo doscientas fichas no lo hace nadie.
    /// </summary>
    public async Task ActualizarClasificacionAsync(long prestamoId, TipoPrestamoBuro? tipo,
        bool reestructurado, CancellationToken ct = default)
    {
        using var conexion = await _factory.AbrirAsync(ct);
        using var cmd = conexion.CreateCommand();
        cmd.CommandText = $"""
            UPDATE {DbNames.Prestamo}
            SET tipo_buro = @tipo, reestructurado = @reestructurado, updated_at = UTC_TIMESTAMP()
            WHERE id = @id AND deleted_at IS NULL;
            """;
        cmd.Parameters.AddWithValue("@tipo", (object?)SiglaTipo(tipo) ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@reestructurado", reestructurado);
        cmd.Parameters.AddWithValue("@id", prestamoId);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static string? SiglaTipo(TipoPrestamoBuro? tipo) => tipo switch
    {
        TipoPrestamoBuro.Consumo => "CON",
        TipoPrestamoBuro.Vivienda => "VIV",
        TipoPrestamoBuro.Comercial => "COM",
        TipoPrestamoBuro.Microcredito => "MIC",
        TipoPrestamoBuro.FinanciamientoVehiculo => "FIV",
        _ => null
    };

    private async Task<Dictionary<long, PrestamoParaBuro>> LeerPrestamosAsync(
        MySqlConnection conexion, CancellationToken ct)
    {
        using var cmd = conexion.CreateCommand();
        cmd.CommandText = $"""
            SELECT p.id, p.codigo, p.monto_capital, p.moneda, p.tasa_interes, p.plazo_cuotas,
                   p.modalidad, p.fecha_inicio, p.fecha_prestamo, p.estado,
                   p.tipo_buro, p.reestructurado,
                   c.id AS cliente_id, c.cedula, c.nombre, c.apellido, c.telefono, c.direccion,
                   c.tipo_entidad, c.sexo, c.estado_civil, c.ocupacion, c.fecha_nacimiento,
                   c.nacionalidad, c.sector, c.calle_numero, c.municipio, c.ciudad,
                   c.provincia, c.pais, c.telefono2, c.empresa_trabajo,
                   c.moneda_salario, c.salario_mensual,
                   (SELECT g.fecha FROM {DbNames.Pago} g
                     WHERE g.prestamo_id = p.id
                     ORDER BY g.fecha DESC, g.id DESC LIMIT 1) AS fecha_ultimo_pago,
                   (SELECT g.monto FROM {DbNames.Pago} g
                     WHERE g.prestamo_id = p.id
                     ORDER BY g.fecha DESC, g.id DESC LIMIT 1) AS monto_ultimo_pago
            FROM {DbNames.Prestamo} p
            JOIN {DbNames.Cliente} c ON c.id = p.cliente_id
            WHERE p.deleted_at IS NULL
              AND c.deleted_at IS NULL
              AND c.ambito IN ('prestcontrol', 'autocontrol')
            ORDER BY c.nombre, c.apellido, p.codigo;
            """;

        var mapa = new Dictionary<long, PrestamoParaBuro>();
        using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var id = reader.GetInt64("id");
            mapa[id] = new PrestamoParaBuro(
                PrestamoId: id,
                ClienteId: reader.GetInt64("cliente_id"),
                Cedula: reader.GetString("cedula"),
                Nombre: reader.GetString("nombre"),
                Apellido: reader.GetString("apellido"),
                Telefono: Texto(reader, "telefono"),
                Direccion: Texto(reader, "direccion"),
                Buro: LeerBuro(reader),
                Codigo: reader.GetString("codigo"),
                MontoCapital: reader.GetDecimal("monto_capital"),
                Moneda: reader.GetString("moneda"),
                TasaInteres: reader.GetDecimal("tasa_interes"),
                PlazoCuotas: reader.GetInt32("plazo_cuotas"),
                Modalidad: LeerModalidad(reader.GetString("modalidad")),
                FechaInicio: DateOnly.FromDateTime(reader.GetDateTime("fecha_inicio")),
                FechaPrestamo: Fecha(reader, "fecha_prestamo"),
                Estado: LeerEstadoPrestamo(reader.GetString("estado")),
                TipoBuro: LeerTipoBuro(Texto(reader, "tipo_buro")),
                Reestructurado: reader.GetBoolean("reestructurado"),
                FechaUltimoPago: Fecha(reader, "fecha_ultimo_pago"),
                MontoUltimoPago: Decimal(reader, "monto_ultimo_pago") ?? 0m,
                Cuotas: []);
        }
        return mapa;
    }

    private async Task<Dictionary<long, List<CuotaParaBuro>>> LeerCuotasAsync(
        MySqlConnection conexion, IEnumerable<long> prestamoIds, CancellationToken ct)
    {
        // Los ids salen de la consulta anterior (son BIGINT de la propia base),
        // nunca de algo que haya tecleado un usuario.
        var ids = string.Join(",", prestamoIds);

        using var cmd = conexion.CreateCommand();
        cmd.CommandText = $"""
            SELECT prestamo_id, fecha_vencimiento, monto_total, monto_pagado,
                   capital, capital_pagado, estado
            FROM {DbNames.Cuota}
            WHERE prestamo_id IN ({ids})
            ORDER BY prestamo_id, numero_cuota;
            """;

        var mapa = new Dictionary<long, List<CuotaParaBuro>>();
        using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var id = reader.GetInt64("prestamo_id");
            if (!mapa.TryGetValue(id, out var lista))
                mapa[id] = lista = [];

            lista.Add(new CuotaParaBuro(
                FechaVencimiento: DateOnly.FromDateTime(reader.GetDateTime("fecha_vencimiento")),
                MontoTotal: reader.GetDecimal("monto_total"),
                MontoPagado: reader.GetDecimal("monto_pagado"),
                Capital: reader.GetDecimal("capital"),
                CapitalPagado: reader.GetDecimal("capital_pagado"),
                Estado: LeerEstadoCuota(reader.GetString("estado"))));
        }
        return mapa;
    }

    // ---------- Lectura de columnas ----------

    private static DatosBuroCliente LeerBuro(MySqlDataReader reader) => new(
        TipoEntidad: Texto(reader, "tipo_entidad") == "E" ? TipoEntidadBuro.Empresa : TipoEntidadBuro.Persona,
        Sexo: Texto(reader, "sexo") switch
        {
            "M" => SexoPersona.Masculino,
            "F" => SexoPersona.Femenino,
            _ => SexoPersona.NoIndicado
        },
        EstadoCivil: Texto(reader, "estado_civil") switch
        {
            "S" => EstadoCivilBuro.Soltero,
            "C" => EstadoCivilBuro.Casado,
            "U" => EstadoCivilBuro.UnionLibre,
            "D" => EstadoCivilBuro.Divorciado,
            _ => null
        },
        Ocupacion: Texto(reader, "ocupacion"),
        FechaNacimiento: Fecha(reader, "fecha_nacimiento"),
        Nacionalidad: Texto(reader, "nacionalidad"),
        Sector: Texto(reader, "sector"),
        CalleNumero: Texto(reader, "calle_numero"),
        Municipio: Texto(reader, "municipio"),
        Ciudad: Texto(reader, "ciudad"),
        Provincia: Texto(reader, "provincia"),
        Pais: Texto(reader, "pais"),
        Telefono2: Texto(reader, "telefono2"),
        EmpresaTrabajo: Texto(reader, "empresa_trabajo"),
        MonedaSalario: Texto(reader, "moneda_salario"),
        SalarioMensual: Decimal(reader, "salario_mensual"));

    private static TipoPrestamoBuro? LeerTipoBuro(string? valor) => valor switch
    {
        "CON" => TipoPrestamoBuro.Consumo,
        "VIV" => TipoPrestamoBuro.Vivienda,
        "COM" => TipoPrestamoBuro.Comercial,
        "MIC" => TipoPrestamoBuro.Microcredito,
        "FIV" => TipoPrestamoBuro.FinanciamientoVehiculo,
        _ => null
    };

    private static Modalidad LeerModalidad(string valor) => valor switch
    {
        "diaria" => Modalidad.Diaria,
        "semanal" => Modalidad.Semanal,
        "quincenal" => Modalidad.Quincenal,
        "mensual" => Modalidad.Mensual,
        _ => Modalidad.PagoUnico
    };

    private static EstadoPrestamo LeerEstadoPrestamo(string valor) => valor switch
    {
        "pagado" => EstadoPrestamo.Pagado,
        "cancelado" => EstadoPrestamo.Cancelado,
        _ => EstadoPrestamo.Activo
    };

    private static EstadoCuota LeerEstadoCuota(string valor) => valor switch
    {
        "pagada" => EstadoCuota.Pagada,
        "vencida" => EstadoCuota.Vencida,
        "en_mora" => EstadoCuota.EnMora,
        "cancelada" => EstadoCuota.Cancelada,
        _ => EstadoCuota.Pendiente
    };

    private static string? Texto(MySqlDataReader reader, string columna)
    {
        var i = reader.GetOrdinal(columna);
        return reader.IsDBNull(i) ? null : reader.GetString(i);
    }

    private static DateOnly? Fecha(MySqlDataReader reader, string columna)
    {
        var i = reader.GetOrdinal(columna);
        return reader.IsDBNull(i) ? null : DateOnly.FromDateTime(reader.GetDateTime(i));
    }

    private static decimal? Decimal(MySqlDataReader reader, string columna)
    {
        var i = reader.GetOrdinal(columna);
        return reader.IsDBNull(i) ? null : reader.GetDecimal(i);
    }
}
