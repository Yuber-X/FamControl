using FAControl.Data;
using FluentAssertions;
using MySqlConnector;

namespace FAControl.Data.Tests;

/// <summary>
/// La migración 051 vista desde donde de verdad importa: la PC del cliente.
///
/// POR QUE ESTE TEST EXISTE
/// Las bases de prueba se crean desde `001_create_schema.sql`, que ya trae
/// las columnas nuevas. O sea que el resto de la suite **nunca ejecuta la
/// migración**. Pero la financiera no reinstala: abre la versión nueva y
/// `MigradorEsquema` le pone la base al día sola, aplicando 040 a 051 sobre
/// la base que ya tiene.
///
/// Y ese camino no es el mismo: `MigradorEsquema` manda el script entero
/// como UN solo comando por MySqlConnector, no línea por línea como
/// `mysql.exe`. Un script que corre perfecto en la consola puede fallar ahí
/// —variables de sesión, PREPARE, multi-statement—, y el estreno sería en la
/// máquina del cliente, con la aplicación sin abrir.
///
/// Se prueba sobre una base armada SIN las columnas, que es la situación real
/// de la 2.7.4 instalada.
/// </summary>
[Collection(ColeccionSesionData.Nombre)]
public class MigracionBuroTests : IAsyncLifetime
{
    private const string CadenaServidor = "Server=localhost;Port=3306;Uid=root;Pwd=root;";
    private const string Base = "facontrol_migra_test";
    private static readonly string CadenaTest = CadenaServidor + $"Database={Base};";

    /// <summary>
    /// Las 18 columnas que la 051 tiene que agregar, con su tabla.
    /// </summary>
    private static readonly (string Tabla, string Columna)[] Esperadas =
    [
        ("cliente", "tipo_entidad"), ("cliente", "sexo"), ("cliente", "estado_civil"),
        ("cliente", "ocupacion"), ("cliente", "fecha_nacimiento"), ("cliente", "nacionalidad"),
        ("cliente", "sector"), ("cliente", "calle_numero"), ("cliente", "municipio"),
        ("cliente", "ciudad"), ("cliente", "provincia"), ("cliente", "pais"),
        ("cliente", "telefono2"), ("cliente", "empresa_trabajo"),
        ("cliente", "moneda_salario"), ("cliente", "salario_mensual"),
        ("prestamo", "tipo_buro"), ("prestamo", "reestructurado")
    ];

    public async Task InitializeAsync()
    {
        using var conexion = new MySqlConnection(CadenaServidor);
        await conexion.OpenAsync();

        using (var drop = conexion.CreateCommand())
        {
            drop.CommandText = $"DROP DATABASE IF EXISTS {Base};";
            await drop.ExecuteNonQueryAsync();
        }
        using (var crear = conexion.CreateCommand())
        {
            crear.CommandText =
                $"CREATE DATABASE {Base} CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;";
            await crear.ExecuteNonQueryAsync();
        }
        await conexion.ChangeDatabaseAsync(Base);

        // Esquema completo, y después se le QUITAN las columnas del buró para
        // dejar la base como la tiene hoy la financiera (2.7.4). Es más
        // honesto que guardar una copia vieja del esquema: esa copia se
        // desactualizaría sola y el test dejaría de probar lo que dice.
        foreach (var bloque in VerificadorBaseDatos.ObtenerBloquesEjecutables())
        {
            using var cmd = conexion.CreateCommand();
            cmd.CommandText = bloque;
            cmd.CommandTimeout = 120;
            await cmd.ExecuteNonQueryAsync();
        }

        foreach (var (tabla, columna) in Esperadas)
        {
            using var cmd = conexion.CreateCommand();
            cmd.CommandText = $"ALTER TABLE {tabla} DROP COLUMN {columna};";
            await cmd.ExecuteNonQueryAsync();
        }
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task El_migrador_agrega_las_18_columnas_del_buro()
    {
        var faltanAntes = await ColumnasPresentesAsync();
        faltanAntes.Should().BeEmpty("la base arranca como la del cliente, sin las columnas");

        var migrador = new MigradorEsquema(CadenaTest);
        var ejecutados = await migrador.AplicarPendientesAsync();

        ejecutados.Should().Contain("051_datos_buro_credito.sql",
            "la migración tiene que entrar por el camino del arranque de la aplicación");

        var presentes = await ColumnasPresentesAsync();
        presentes.Should().BeEquivalentTo(Esperadas.Select(e => $"{e.Tabla}.{e.Columna}"),
            "las 18 columnas tienen que quedar creadas");
    }

    [Fact]
    public async Task Aplicarla_dos_veces_no_rompe_nada()
    {
        // El migrador anota lo aplicado y no repite, pero una base con el
        // registro a medias —o alguien corriendo el .sql a mano— sí la
        // reejecuta. Tiene que ser inofensivo.
        var migrador = new MigradorEsquema(CadenaTest);
        await migrador.AplicarPendientesAsync();

        using var conexion = new MySqlConnection(CadenaTest);
        await conexion.OpenAsync();
        using (var olvidar = conexion.CreateCommand())
        {
            olvidar.CommandText =
                "DELETE FROM esquema_migracion WHERE script = '051_datos_buro_credito.sql';";
            await olvidar.ExecuteNonQueryAsync();
        }

        var segunda = new MigradorEsquema(CadenaTest);
        var accion = async () => await segunda.AplicarPendientesAsync();

        await accion.Should().NotThrowAsync("la 051 se escribió para poder repetirse");
        (await ColumnasPresentesAsync()).Should().HaveCount(18);
    }

    [Fact]
    public async Task El_relleno_desde_el_pagare_completa_la_ficha_del_cliente()
    {
        // Un cliente sin datos de buró, con un préstamo cuyo pagaré notarial
        // sí los tiene. La migración tiene que copiarlos.
        using (var conexion = new MySqlConnection(CadenaTest))
        {
            await conexion.OpenAsync();
            using var cmd = conexion.CreateCommand();
            cmd.CommandText = """
                INSERT INTO cliente (id, ambito, cedula, nombre, apellido)
                VALUES (900, 'prestcontrol', '001-9999999-9', 'Ana', 'Perez');

                INSERT INTO prestamo
                    (id, codigo, cliente_id, monto_capital, moneda, tasa_interes, plazo_cuotas,
                     modalidad, metodo_amortizacion, fecha_inicio, estado,
                     deudor_sexo, deudor_nacionalidad, deudor_estado_civil, deudor_ocupacion)
                VALUES
                    (900, 'P-0900', 900, 50000, 'DOP', 5, 12, 'mensual', 'cuota_fija',
                     '2026-01-15', 'activo', 2, 'Dominicana', 'Union libre', 'Enfermera');
                """;
            await cmd.ExecuteNonQueryAsync();
        }

        await new MigradorEsquema(CadenaTest).AplicarPendientesAsync();

        using var leer = new MySqlConnection(CadenaTest);
        await leer.OpenAsync();
        using var consulta = leer.CreateCommand();
        consulta.CommandText =
            "SELECT sexo, nacionalidad, estado_civil, ocupacion FROM cliente WHERE id = 900;";
        using var reader = await consulta.ExecuteReaderAsync();
        (await reader.ReadAsync()).Should().BeTrue();

        reader.GetString("sexo").Should().Be("F", "deudor_sexo = 2 es femenino");
        reader.GetString("nacionalidad").Should().Be("Dominicana");
        reader.GetString("estado_civil").Should().Be("U", "«Union libre» mapea a U por su inicial");
        reader.GetString("ocupacion").Should().Be("Enfermera");
    }

    private static async Task<List<string>> ColumnasPresentesAsync()
    {
        using var conexion = new MySqlConnection(CadenaTest);
        await conexion.OpenAsync();
        using var cmd = conexion.CreateCommand();
        cmd.CommandText = """
            SELECT TABLE_NAME, COLUMN_NAME
            FROM information_schema.COLUMNS
            WHERE TABLE_SCHEMA = DATABASE()
              AND ( (TABLE_NAME = 'cliente' AND COLUMN_NAME IN
                      ('tipo_entidad','sexo','estado_civil','ocupacion','fecha_nacimiento',
                       'nacionalidad','sector','calle_numero','municipio','ciudad','provincia',
                       'pais','telefono2','empresa_trabajo','moneda_salario','salario_mensual'))
                 OR (TABLE_NAME = 'prestamo' AND COLUMN_NAME IN ('tipo_buro','reestructurado')) );
            """;
        var encontradas = new List<string>();
        using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            encontradas.Add($"{reader.GetString(0)}.{reader.GetString(1)}");
        return encontradas;
    }
}
