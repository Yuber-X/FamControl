using FluentAssertions;
using MySqlConnector;
using FAControl.Common;
using FAControl.Data;
using FAControl.Models;
using FAControl.Services;

namespace FAControl.Data.Tests;

/// <summary>
/// Integración contra MySQL real (BD facontrol_test): anular un cobro (052).
/// Verifica que anular restaura EXACTO el estado previo (cuotas + préstamo),
/// borra (suave) los pagos, deja el cobro 'anulado', audita, y que luego se
/// puede volver a registrar el cobro correcto. Requiere MySQL80 local (root/root).
/// </summary>
[Collection(ColeccionSesionData.Nombre)]
public class AnularCobroTests : IAsyncLifetime
{
    private const string CadenaServidor = "Server=localhost;Port=3306;Uid=root;Pwd=root;";
    private const string CadenaTest = CadenaServidor + "Database=facontrol_test;";

    private ConexionFactory _factory = null!;
    private PrestamoService _prestamos = null!;
    private PagoService _pagos = null!;
    private long _clienteId;

    public async Task InitializeAsync()
    {
        await CrearBaseDeDatosDePruebaAsync();

        _factory = new ConexionFactory(CadenaTest);
        var prestamoRepo = new PrestamoRepository(_factory);
        var clienteRepo = new ClienteRepository(_factory);
        var pagoRepo = new PagoRepository(_factory);
        var contadorRepo = new ContadorRepository();
        var auditoria = new AuditoriaService(new AuditoriaRepository(_factory),
            new SesionRepository(_factory), new UsuarioRepository(_factory));

        _prestamos = new PrestamoService(_factory, prestamoRepo, contadorRepo,
            new AmortizacionService(), auditoria, new VehiculoRepository(_factory),
            new NcfRepository(_factory), pagoRepo, new PrestamoActaRepository(_factory));
        _pagos = new PagoService(_factory, prestamoRepo, pagoRepo, new CobroRepository(_factory),
            clienteRepo, contadorRepo, auditoria, new AjustesLocales(), new NcfRepository(_factory));

        using var conexion = await _factory.AbrirAsync();
        long usuarioId;
        using (var cmd = conexion.CreateCommand())
        {
            cmd.CommandText = """
                INSERT INTO usuario (username, password_hash, nombre)
                VALUES ('test', 'hash-de-prueba', 'Usuario Test');
                SELECT LAST_INSERT_ID();
                """;
            usuarioId = Convert.ToInt64(await cmd.ExecuteScalarAsync());
            SesionActual.Iniciar(usuarioId, "test", "Usuario Test", Roles.Admin,
                Permisos.Todos, DateTime.UtcNow, 1);
        }
        using (var cmd = conexion.CreateCommand())
        {
            cmd.CommandText = """
                INSERT INTO cliente (cedula, nombre, apellido)
                VALUES ('001-0000001-1', 'María', 'Prueba');
                SELECT LAST_INSERT_ID();
                """;
            _clienteId = Convert.ToInt64(await cmd.ExecuteScalarAsync());
        }
    }

    public Task DisposeAsync()
    {
        SesionActual.Cerrar();
        return Task.CompletedTask;
    }

    private static async Task CrearBaseDeDatosDePruebaAsync()
    {
        using var conexion = new MySqlConnection(CadenaServidor);
        await conexion.OpenAsync();
        using (var drop = conexion.CreateCommand())
        {
            drop.CommandText = "DROP DATABASE IF EXISTS facontrol_test;";
            await drop.ExecuteNonQueryAsync();
        }
        using (var crear = conexion.CreateCommand())
        {
            crear.CommandText =
                "CREATE DATABASE facontrol_test CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;";
            await crear.ExecuteNonQueryAsync();
        }
        await conexion.ChangeDatabaseAsync("facontrol_test");

        foreach (var bloque in VerificadorBaseDatos.ObtenerBloquesEjecutables())
        {
            using var cmd = conexion.CreateCommand();
            cmd.CommandText = bloque;
            cmd.CommandTimeout = 120;
            await cmd.ExecuteNonQueryAsync();
        }
    }

    // Igualdad por los campos de negocio de una cuota (para comparar antes/después).
    private static object Firma(Cuota c) => new
    {
        c.Id, c.Capital, c.Interes, c.MontoTotal, c.SaldoDespues,
        c.MontoPagado, c.CapitalPagado, c.Estado, c.FechaVencimiento
    };

    private async Task<(long Id, long CobroId)> CrearPrestamoYCobrarCuota1Async()
    {
        var (prestamoId, _) = await _prestamos.CrearAsync(new NuevoPrestamo(
            _clienteId, 12_000m, 5m, 12, Modalidad.Mensual, MetodoAmortizacion.CuotaFija,
            FechaNegocio.Hoy.AddMonths(-1), Garantia: null, Notas: null));

        var resultado = await _pagos.RegistrarPagoAsync(new SolicitudPago(
            prestamoId, 1_600m, MetodoPago.Efectivo, "Cuota 1"));
        resultado.Pagos.Should().HaveCount(1);
        resultado.Pagos[0].CobroId.Should().NotBeNull("el pago nace ligado a su cobro (052)");
        return (prestamoId, resultado.Pagos[0].CobroId!.Value);
    }

    [Fact]
    public async Task AnularCobro_RestauraLasCuotasExactoYReabreNada()
    {
        var (prestamoId, _) = await _prestamos.CrearAsync(new NuevoPrestamo(
            _clienteId, 12_000m, 5m, 12, Modalidad.Mensual, MetodoAmortizacion.CuotaFija,
            FechaNegocio.Hoy.AddMonths(-1), Garantia: null, Notas: null));

        var antes = (await _prestamos.ObtenerCuotasAsync(prestamoId)).Select(Firma).ToList();

        var resultado = await _pagos.RegistrarPagoAsync(new SolicitudPago(
            prestamoId, 1_600m, MetodoPago.Efectivo, "Cuota 1"));
        var cobroId = resultado.Pagos[0].CobroId!.Value;

        // Con el cobro, la cuota 1 quedó pagada: el estado cambió.
        (await _prestamos.ObtenerCuotasAsync(prestamoId)).Select(Firma).Should().NotEqual(antes);

        await _pagos.AnularCobroAsync(cobroId, "Se escribió 1,600 en vez de 160");

        // Tras anular, las cuotas vuelven EXACTO a como estaban antes del cobro.
        var despues = (await _prestamos.ObtenerCuotasAsync(prestamoId)).Select(Firma).ToList();
        despues.Should().Equal(antes);

        // El préstamo sigue activo y el pago desaparece del historial reciente.
        (await _prestamos.ObtenerPorIdAsync(prestamoId))!.Estado.Should().Be(EstadoPrestamo.Activo);
        (await _pagos.ObtenerRecientesAsync(50)).Should().NotContain(p => p.NumeroRecibo == "R-000001");

        // El cobro queda como 'anulado' con su motivo (constancia, no se borra).
        using var conexion = await _factory.AbrirAsync();
        using var cmd = conexion.CreateCommand();
        cmd.CommandText = "SELECT estado, anulado_motivo FROM cobro WHERE id = @id;";
        cmd.Parameters.AddWithValue("@id", cobroId);
        using var reader = await cmd.ExecuteReaderAsync();
        (await reader.ReadAsync()).Should().BeTrue();
        reader.GetString("estado").Should().Be("anulado");
        reader.GetString("anulado_motivo").Should().Contain("160");
    }

    [Fact]
    public async Task AnularCobro_QueSaldoElPrestamo_LoReabre()
    {
        var (prestamoId, _) = await _prestamos.CrearAsync(new NuevoPrestamo(
            _clienteId, 2_000m, 5m, 2, Modalidad.Mensual, MetodoAmortizacion.CuotaFija,
            FechaNegocio.Hoy.AddMonths(-1), Garantia: null, Notas: null));

        var antes = (await _prestamos.ObtenerCuotasAsync(prestamoId)).Select(Firma).ToList();

        // Liquidación: salda el préstamo completo.
        var liquidacion = await _pagos.RegistrarPagoAsync(new SolicitudPago(
            prestamoId, 0m, MetodoPago.Efectivo, null, EsLiquidacion: true));
        liquidacion.PrestamoQuedoPagado.Should().BeTrue();
        (await _prestamos.ObtenerPorIdAsync(prestamoId))!.Estado.Should().Be(EstadoPrestamo.Pagado);

        await _pagos.AnularCobroAsync(liquidacion.Pagos[0].CobroId!.Value, "Liquidación equivocada");

        // El préstamo vuelve a Activo y las cuotas a su estado previo.
        (await _prestamos.ObtenerPorIdAsync(prestamoId))!.Estado.Should().Be(EstadoPrestamo.Activo);
        (await _prestamos.ObtenerCuotasAsync(prestamoId)).Select(Firma).Should().Equal(antes);
    }

    [Fact]
    public async Task AnularCobro_PermiteVolverARegistrarElCorrecto()
    {
        var (prestamoId, cobroId) = await CrearPrestamoYCobrarCuota1Async();

        await _pagos.AnularCobroAsync(cobroId, "Monto mal");

        // El cobro correcto se registra con normalidad y el préstamo avanza.
        var correcto = await _pagos.RegistrarPagoAsync(new SolicitudPago(
            prestamoId, 1_600m, MetodoPago.Efectivo, "Cuota 1 correcta"));
        correcto.Pagos.Should().HaveCount(1);
        correcto.Pagos[0].CobroId.Should().NotBe(cobroId, "es un cobro nuevo, no el anulado");

        var cuota1 = (await _prestamos.ObtenerCuotasAsync(prestamoId)).Single(c => c.NumeroCuota == 1);
        cuota1.Estado.Should().Be(EstadoCuota.Pagada);
        cuota1.MontoPagado.Should().Be(1_600m);
    }

    [Fact]
    public async Task AnularCobro_DosVeces_SeRechaza()
    {
        var (_, cobroId) = await CrearPrestamoYCobrarCuota1Async();

        await _pagos.AnularCobroAsync(cobroId, "Primera anulación");

        var otraVez = async () => await _pagos.AnularCobroAsync(cobroId, "Otra vez");
        await otraVez.Should().ThrowAsync<InvalidOperationException>().WithMessage("*ya estaba anulado*");
    }

    [Fact]
    public async Task AnularCobro_SinMotivo_SeRechaza()
    {
        var (_, cobroId) = await CrearPrestamoYCobrarCuota1Async();

        var sinMotivo = async () => await _pagos.AnularCobroAsync(cobroId, "   ");
        await sinMotivo.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task AnularCobro_RegistraAuditoriaAnular()
    {
        var (_, cobroId) = await CrearPrestamoYCobrarCuota1Async();
        await _pagos.AnularCobroAsync(cobroId, "Motivo de prueba");

        using var conexion = await _factory.AbrirAsync();
        using var cmd = conexion.CreateCommand();
        cmd.CommandText = """
            SELECT descripcion FROM auditoria
            WHERE entidad = 'cobro' AND entidad_id = @id AND accion = 'anular'
            ORDER BY id DESC LIMIT 1;
            """;
        cmd.Parameters.AddWithValue("@id", cobroId);
        var descripcion = (string?)await cmd.ExecuteScalarAsync();
        descripcion.Should().NotBeNull();
        descripcion!.Should().Contain("Motivo de prueba");
    }
}
