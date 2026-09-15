using FluentAssertions;
using MySqlConnector;
using FAControl.Common;
using FAControl.Data;
using FAControl.Models;
using FAControl.Services;
using FAControl.Services.Importacion;

namespace FAControl.Data.Tests;

/// <summary>
/// Registrar lo importado contra MySQL: que use los mismos servicios que las
/// pantallas (códigos, cuotas, auditoría) y que un cliente que ya existe se
/// reconozca por la cédula en vez de fallar por duplicado.
/// </summary>
[Collection(ColeccionSesionData.Nombre)]
public class ImportacionRegistroTests : IAsyncLifetime
{
    private const string CadenaServidor = "Server=localhost;Port=3306;Uid=root;Pwd=root;";
    private const string CadenaTest = CadenaServidor + "Database=facontrol_test;";

    private ConexionFactory _factory = null!;
    private ImportacionService _importacion = null!;
    private PrestamoService _prestamos = null!;

    public async Task InitializeAsync()
    {
        await using (var conexion = new MySqlConnection(CadenaServidor))
        {
            await conexion.OpenAsync();
            await using (var drop = conexion.CreateCommand())
            {
                drop.CommandText = "DROP DATABASE IF EXISTS facontrol_test;";
                await drop.ExecuteNonQueryAsync();
            }
            await using (var crear = conexion.CreateCommand())
            {
                crear.CommandText = "CREATE DATABASE facontrol_test CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;";
                await crear.ExecuteNonQueryAsync();
            }
            await conexion.ChangeDatabaseAsync("facontrol_test");
            foreach (var bloque in VerificadorBaseDatos.ObtenerBloquesEjecutables())
            {
                await using var cmd = conexion.CreateCommand();
                cmd.CommandText = bloque;
                cmd.CommandTimeout = 120;
                await cmd.ExecuteNonQueryAsync();
            }
        }

        _factory = new ConexionFactory(CadenaTest);
        var auditoria = new AuditoriaService(new AuditoriaRepository(_factory),
            new SesionRepository(_factory), new UsuarioRepository(_factory));
        var clientesRepo = new ClienteRepository(_factory);
        _prestamos = new PrestamoService(_factory, new PrestamoRepository(_factory), new ContadorRepository(),
            new AmortizacionService(), auditoria, new VehiculoRepository(_factory),
            new NcfRepository(_factory), new PagoRepository(_factory), new PrestamoActaRepository(_factory));
        _importacion = new ImportacionService(new ExtractorTexto([]),
            new ClienteService(clientesRepo, auditoria), clientesRepo, _prestamos);

        await using var c = await _factory.AbrirAsync();
        await using var u = c.CreateCommand();
        u.CommandText = """
            INSERT INTO usuario (username, password_hash, nombre) VALUES ('test', 'hash', 'Usuario Test');
            SELECT LAST_INSERT_ID();
            """;
        var id = Convert.ToInt64(await u.ExecuteScalarAsync());
        SesionActual.Iniciar(id, "test", "Usuario Test", Roles.Admin, Permisos.Todos, DateTime.UtcNow, 1);
    }

    public Task DisposeAsync()
    {
        SesionActual.Cerrar();
        return Task.CompletedTask;
    }

    private static NuevoPrestamo Prestamo(decimal capital, int cuotas, MetodoAmortizacion metodo, string? notas = null) =>
        new(0, capital, 3m, cuotas, Modalidad.Mensual, metodo, FechaNegocio.Hoy.AddMonths(1),
            Garantia: "Vehículo", Notas: notas);

    [Fact]
    public async Task Un_cliente_nuevo_con_dos_prestamos_y_despues_el_mismo_cliente_por_su_cedula()
    {
        var cliente = new ClienteDatos("00100000009", "José Luis", "Luciano", "809-555-0101",
            "Piedra Blanca, Bonao", null, null);

        var primero = await _importacion.RegistrarAsync(cliente,
            [Prestamo(150_000m, 18, MetodoAmortizacion.CuotaFija, "Pagos anotados: 06/07 13,000"),
             Prestamo(400_000m, 12, MetodoAmortizacion.SoloInteres)],
            "cartera.pdf");

        primero.ClienteNuevo.Should().BeTrue();
        primero.Prestamos.Select(p => p.Codigo).Should().Equal("P-0001", "P-0002");

        var cuotas = await _prestamos.ObtenerCuotasAsync(primero.Prestamos[0].PrestamoId);
        cuotas.Should().HaveCount(18, "la tabla de cuotas sale del mismo servicio que Nuevo Préstamo");

        var prestamo = await _prestamos.ObtenerPorIdAsync(primero.Prestamos[0].PrestamoId);
        prestamo!.Notas.Should().Contain("Pagos anotados").And.Contain("Importado de \"cartera.pdf\"");

        // El mismo cliente en otro documento, con la cédula escrita con guiones
        var segundo = await _importacion.RegistrarAsync(cliente with { Cedula = "001-0000000-9" },
            [Prestamo(20_000m, 5, MetodoAmortizacion.CuotaFija)], "plantilla.xlsx");

        segundo.ClienteNuevo.Should().BeFalse("ya existía: se le cuelga el préstamo, no se crea otro cliente");
        segundo.ClienteId.Should().Be(primero.ClienteId);
        segundo.Prestamos.Single().Codigo.Should().Be("P-0003");

        (await _importacion.BuscarClienteAsync("001 0000000 9"))!.Id.Should().Be(primero.ClienteId);
    }

    [Fact]
    public async Task Si_falla_un_prestamo_a_mitad_la_excepcion_trae_lo_que_ya_entro_y_el_reintento_no_duplica()
    {
        var cliente = new ClienteDatos("40200000004", "Ana", "Mejia", null, "La Vega", null, null);

        var accion = () => _importacion.RegistrarAsync(cliente,
            [Prestamo(50_000m, 6, MetodoAmortizacion.CuotaFija), Prestamo(0m, 6, MetodoAmortizacion.CuotaFija)],
            "tabla.jpeg");

        var error = (await accion.Should().ThrowAsync<RegistroImportacionParcialException>()).Which;
        error.Parcial.ClienteNuevo.Should().BeTrue();
        error.Parcial.Prestamos.Should().ContainSingle().Which.Codigo.Should().Be("P-0001");

        // El reintento manda solo el que faltaba (corregido): mismo cliente, sin repetir P-0001
        var reintento = await _importacion.RegistrarAsync(cliente, [Prestamo(40_000m, 6, MetodoAmortizacion.CuotaFija)], "tabla.jpeg");
        reintento.ClienteNuevo.Should().BeFalse();
        reintento.ClienteId.Should().Be(error.Parcial.ClienteId);
        reintento.Prestamos.Single().Codigo.Should().Be("P-0002");
    }

    [Fact]
    public async Task Un_prestamo_identico_se_detecta_y_sobrescribirlo_manda_el_viejo_a_reciclaje()
    {
        var cliente = new ClienteDatos("00100000009", "Carmen", "Perez", null, "La Vega", null, null);
        var primero = await _importacion.RegistrarAsync(cliente, [Prestamo(80_000m, 10, MetodoAmortizacion.CuotaFija)], "a.pdf");
        var viejo = primero.Prestamos.Single();

        // El mismo papel otra vez, y uno distinto al lado
        IReadOnlyList<NuevoPrestamo> otraVez =
            [Prestamo(80_000m, 10, MetodoAmortizacion.CuotaFija), Prestamo(80_000m, 12, MetodoAmortizacion.CuotaFija)];
        var duplicados = await _importacion.BuscarDuplicadosAsync("001-0000000-9", otraVez);
        var d = duplicados.Should().ContainSingle().Which;
        d.Indice.Should().Be(0);
        d.Codigo.Should().Be(viejo.Codigo);
        d.SePuedeSobrescribir.Should().BeTrue();

        var segundo = await _importacion.RegistrarAsync(cliente, otraVez, "a.pdf",
            reemplazos: new Dictionary<int, long> { [0] = d.PrestamoId });

        segundo.Reemplazados.Should().Equal(viejo.Codigo);
        (await _prestamos.ObtenerPorIdAsync(viejo.PrestamoId))!.DeletedAtUtc.Should().NotBeNull("el viejo va a Reciclaje");
        (await _prestamos.ObtenerResumenesDelClienteAsync(segundo.ClienteId)).Should().HaveCount(2);
        (await _importacion.BuscarDuplicadosAsync("00100000009", otraVez)).Should().HaveCount(2,
            "ahora los dos importados existen");
    }

    [Fact]
    public async Task Un_duplicado_con_cobros_no_se_puede_sobrescribir_y_no_se_crea_nada()
    {
        var cliente = new ClienteDatos("40200000004", "Luis", "Diaz", null, null, null, null);
        var primero = await _importacion.RegistrarAsync(cliente, [Prestamo(30_000m, 6, MetodoAmortizacion.CuotaFija)], "b.pdf");
        var viejoId = primero.Prestamos.Single().PrestamoId;

        await using (var c = await _factory.AbrirAsync())
        await using (var cmd = c.CreateCommand())
        {
            // Un cobro vivo, sin pasar por la pantalla de Cobros
            cmd.CommandText = """
                INSERT INTO pago (cuota_id, numero_recibo, fecha_pago, monto_pagado, metodo_pago)
                SELECT q.id, 'R-TEST-1', UTC_TIMESTAMP(), 100, 'efectivo'
                FROM cuota q WHERE q.prestamo_id = @id AND q.numero_cuota = 1;
                """;
            cmd.Parameters.AddWithValue("@id", viejoId);
            await cmd.ExecuteNonQueryAsync();
        }

        IReadOnlyList<NuevoPrestamo> otraVez = [Prestamo(30_000m, 6, MetodoAmortizacion.CuotaFija)];
        var d = (await _importacion.BuscarDuplicadosAsync(cliente.Cedula, otraVez)).Single();
        d.Cobros.Should().Be(1);
        d.SePuedeSobrescribir.Should().BeFalse();

        var accion = () => _importacion.RegistrarAsync(cliente, otraVez, "b.pdf",
            reemplazos: new Dictionary<int, long> { [0] = viejoId });
        await accion.Should().ThrowAsync<InvalidOperationException>().WithMessage("*cobros*");

        (await _prestamos.ObtenerResumenesDelClienteAsync(primero.ClienteId)).Should().ContainSingle("no se creó nada");
        (await _prestamos.ObtenerPorIdAsync(viejoId))!.DeletedAtUtc.Should().BeNull();
    }

    [Fact]
    public async Task Sin_permiso_de_crear_prestamos_no_importa()
    {
        SesionActual.Iniciar(99, "cobrador", "Cobrador", Roles.Cobrador, [Permisos.Cobros], DateTime.UtcNow, 1);
        var accion = () => _importacion.RegistrarAsync(
            new ClienteDatos("00100000009", "A", "B", null, null, null, null),
            [Prestamo(1_000m, 1, MetodoAmortizacion.CuotaFija)], "x.pdf");
        await accion.Should().ThrowAsync<UnauthorizedAccessException>();
    }
}
