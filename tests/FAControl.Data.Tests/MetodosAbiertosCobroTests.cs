using FluentAssertions;
using MySqlConnector;
using FAControl.Common;
using FAControl.Data;
using FAControl.Models;
using FAControl.Services;

namespace FAControl.Data.Tests;

/// <summary>
/// Métodos abiertos a abonos (pedido del cliente 2026-09-11), de punta a
/// punta contra MySQL: se crea el préstamo, se cobra con abono por el camino
/// real de PagoService y se lee lo que quedó guardado.
///
/// Las pruebas de ReprogramacionAbiertaTests validan la matemática en memoria.
/// Esta valida lo que no se ve ahí: que el ENUM acepte los métodos nuevos, que
/// las cuotas reescritas se GUARDEN en la misma transacción del cobro, que el
/// préstamo se dé por pagado cuando las cuotas que sobran quedan canceladas, y
/// que el Historial diga lo que pasó.
/// </summary>
[Collection(ColeccionSesionData.Nombre)]
public class MetodosAbiertosCobroTests : IAsyncLifetime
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
        using (var cmd = conexion.CreateCommand())
        {
            cmd.CommandText = """
                INSERT INTO usuario (username, password_hash, nombre)
                VALUES ('test', 'hash-de-prueba', 'Usuario Test');
                SELECT LAST_INSERT_ID();
                """;
            var usuarioId = Convert.ToInt64(await cmd.ExecuteScalarAsync());
            SesionActual.Iniciar(usuarioId, "test", "Usuario Test", Roles.Admin,
                Permisos.Todos, DateTime.UtcNow, 1);
        }
        using (var cmd = conexion.CreateCommand())
        {
            cmd.CommandText = """
                INSERT INTO cliente (cedula, nombre, apellido)
                VALUES ('001-0000002-2', 'María Teresa', 'Prueba');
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

    [Fact]
    public async Task Diferido_abierto_guarda_la_tabla_del_cliente_despues_del_abono_de_500_mil()
    {
        // La cuota 7 vence HOY: las 6 de solo interés ya pasaron.
        var (prestamoId, codigo) = await _prestamos.CrearAsync(new NuevoPrestamo(
            _clienteId, 1_000_000m, 5m, 13, Modalidad.Mensual, MetodoAmortizacion.CapitalDiferidoAbierto,
            FechaNegocio.Hoy.AddMonths(-6), Garantia: null, Notas: null, CuotaInicioCapital: 7));

        // Meses 1 a 6 al día: 6 × 50,000
        await _pagos.RegistrarPagoAsync(new SolicitudPago(prestamoId, 300_000m, MetodoPago.Efectivo, null));

        var antes = await _prestamos.ObtenerCuotasAsync(prestamoId);
        var cuota7 = antes.Single(c => c.NumeroCuota == 7);

        // Mes 7: 550,000 en total — la cuota y el resto como abono
        var resultado = await _pagos.RegistrarPagoAsync(new SolicitudPago(
            prestamoId, cuota7.MontoTotal, MetodoPago.Transferencia, "Abono extraordinario",
            AbonoCapital: 500_000m - cuota7.Capital));

        resultado.PrestamoQuedoPagado.Should().BeFalse();

        var cuotas = (await _prestamos.ObtenerCuotasAsync(prestamoId)).OrderBy(c => c.NumeroCuota).ToList();
        cuotas[6].Capital.Should().Be(500_000m);
        cuotas[6].MontoTotal.Should().Be(550_000m);
        cuotas[6].Estado.Should().Be(EstadoCuota.Pagada);

        cuotas.Skip(7).Select(c => c.Interes).Should().Equal(
            25_000.00m, 20_833.33m, 16_666.67m, 12_500.00m, 8_333.33m, 4_166.67m);
        cuotas.Skip(7).Select(c => c.MontoTotal).Should().Equal(
            108_333.33m, 104_166.66m, 100_000.00m, 95_833.33m, 91_666.66m, 87_500.02m);
        cuotas[^1].SaldoDespues.Should().Be(0m);
        cuotas.Sum(c => c.Capital).Should().Be(1_000_000m);

        // El recibo dice el CAPITAL pendiente (2026-09-23): 1,000,000 menos los
        // 500,000 ya cobrados. Los 483,333.31 de intereses que quedan por venir
        // NO se suman: al deudor le parecía que debía mucho más de lo prestado.
        resultado.Recibo.SaldoRestantePrestamo.Should().Be(500_000m);
        resultado.Recibo.SaldoRestantePrestamo.Should().Be(cuotas.Skip(7).Sum(c => c.Capital),
            "es el capital que queda repartido en las cuotas que faltan");

        (await DescripcionDelUltimoCobroAsync()).Should()
            .Contain("abono de 357,142.86 DOP a capital en la cuota 7")
            .And.Contain("6 cuota(s) reprogramada(s)");

        _ = codigo;
    }

    [Fact]
    public async Task El_abierto_nace_a_doce_meses_de_solo_interes_y_el_abono_baja_el_capital_del_final()
    {
        // Préstamo ABIERTO (2026-09-17): el plazo no se pacta. Aunque acá se
        // pidan 68 cuotas y una cuota de inicio, el servicio guarda doce meses
        // de solo interés — es lo que la pantalla ya no deja escribir.
        var (prestamoId, _) = await _prestamos.CrearAsync(new NuevoPrestamo(
            _clienteId, 100_000m, 5m, 68, Modalidad.Mensual, MetodoAmortizacion.FrancesAbierto,
            FechaNegocio.Hoy, Garantia: null, Notas: null, CuotaInicioCapital: 7));

        var original = (await _prestamos.ObtenerCuotasAsync(prestamoId)).OrderBy(c => c.NumeroCuota).ToList();
        original.Should().HaveCount(AmortizacionService.PlazoAbiertoPorDefecto);
        original.SkipLast(1).Should().OnlyContain(c => c.Capital == 0m && c.MontoTotal == 5_000m);
        original[^1].Capital.Should().Be(100_000m);

        // Hoy vence la 1: paga el interés del mes y abona 60,000 a capital
        await _pagos.RegistrarPagoAsync(new SolicitudPago(
            prestamoId, original[0].MontoTotal, MetodoPago.Efectivo, null, AbonoCapital: 60_000m));

        var cuotas = (await _prestamos.ObtenerCuotasAsync(prestamoId)).OrderBy(c => c.NumeroCuota).ToList();
        var quedan = cuotas.Skip(1).ToList();
        quedan.SkipLast(1).Should().OnlyContain(c => c.MontoTotal == 2_000m,
            "el interés se calcula sobre los 40,000 que quedan");
        quedan[^1].Capital.Should().Be(40_000m, "el capital del final baja con el abono");
        cuotas.Sum(c => c.Capital).Should().Be(100_000m);

        // Cobra todo lo que queda: el préstamo se salda
        var resto = quedan.Sum(c => c.SaldoPendiente);
        var final = await _pagos.RegistrarPagoAsync(new SolicitudPago(prestamoId, resto, MetodoPago.Efectivo, null));
        final.PrestamoQuedoPagado.Should().BeTrue();
    }

    /// <summary>
    /// ACTUALIZADO EN LA 2.8.0. Este test afirmaba la regla anterior a la
    /// 2.7.4 —"el abono paga la cuota siguiente y le exonera el interés"— y
    /// quedó en rojo cuando esa regla se dio vuelta el 2026-10-02 por pedido
    /// del cliente (recibo R-000077: se estaban regalando RD$ 3,901.40).
    /// La 2.7.4 salió con estas dos pruebas fallando; acá se ponen al día.
    ///
    /// La regla de hoy, para TODOS los métodos: se cobra la cuota que toca,
    /// el abono baja el capital, y lo que queda se recalcula sobre el saldo
    /// nuevo. No se adelanta ninguna cuota ni se perdona interés.
    /// </summary>
    [Fact]
    public async Task Un_abono_en_tabla_cerrada_baja_capital_sin_adelantar_la_cuota_siguiente()
    {
        var (prestamoId, _) = await _prestamos.CrearAsync(new NuevoPrestamo(
            _clienteId, 1_000_000m, 5m, 13, Modalidad.Mensual, MetodoAmortizacion.CapitalDiferido,
            FechaNegocio.Hoy.AddMonths(-6), Garantia: null, Notas: null, CuotaInicioCapital: 7));
        await _pagos.RegistrarPagoAsync(new SolicitudPago(prestamoId, 300_000m, MetodoPago.Efectivo, null));

        var antes = (await _prestamos.ObtenerCuotasAsync(prestamoId)).OrderBy(c => c.NumeroCuota).ToList();
        var abono = antes[7].Capital;

        await _pagos.RegistrarPagoAsync(new SolicitudPago(
            prestamoId, antes[6].MontoTotal, MetodoPago.Efectivo, null, AbonoCapital: abono));

        var despues = (await _prestamos.ObtenerCuotasAsync(prestamoId)).OrderBy(c => c.NumeroCuota).ToList();

        despues[6].Estado.Should().Be(EstadoCuota.Pagada, "la cuota que tocaba se cobró y quedó saldada");
        despues[7].Estado.Should().NotBe(EstadoCuota.Pagada,
            "desde la 2.7.4 el abono ya no adelanta la cuota siguiente ni le exonera el interés");

        despues.Sum(c => c.Capital).Should().Be(1_000_000m,
            "reprogramar reparte el capital de nuevo, no lo crea ni lo destruye");

        var capitalVivoAntes = antes.Skip(7).Sum(c => c.Capital);
        var capitalVivoDespues = despues.Skip(7).Sum(c => c.Capital);
        capitalVivoDespues.Should().Be(capitalVivoAntes - abono,
            "el abono bajó el capital que queda por pagar");
    }

    /// <summary>
    /// 2026-09-14: la lista de Préstamos calculaba el saldo como "total −
    /// pagado", y un préstamo liquidado seguía mostrando como deuda el interés
    /// que se le exoneró.
    /// </summary>
    [Fact]
    public async Task Un_prestamo_con_abono_o_liquidado_no_muestra_interes_exonerado_como_saldo()
    {
        var (prestamoId, codigo) = await _prestamos.CrearAsync(new NuevoPrestamo(
            _clienteId, 12_000m, 5m, 12, Modalidad.Mensual, MetodoAmortizacion.CuotaFija,
            FechaNegocio.Hoy, Garantia: null, Notas: null));
        var cuotas = (await _prestamos.ObtenerCuotasAsync(prestamoId)).OrderBy(c => c.NumeroCuota).ToList();

        // Paga la 1 y abona el capital de la 2: la 2 queda pagada con su interés exonerado
        await _pagos.RegistrarPagoAsync(new SolicitudPago(prestamoId, cuotas[0].MontoTotal,
            MetodoPago.Efectivo, null, AbonoCapital: cuotas[1].Capital));

        var resumen = (await _prestamos.ObtenerResumenesAsync()).Single(p => p.Codigo == codigo);
        var despues = await _prestamos.ObtenerCuotasAsync(prestamoId);

        // Lo que este test vino a cuidar desde el 2026-09-14: el saldo de la
        // lista sale de lo que de verdad queda por cobrar, y no de
        // "total − pagado", que contaba como deuda el interés exonerado.
        resumen.SaldoPendiente.Should().Be(despues.Sum(c => c.SaldoPorCobrar));

        // ACTUALIZADO EN LA 2.8.0: acá decía "quedan 10 cuotas completas",
        // que era cierto cuando el abono adelantaba la cuota 2 y le perdonaba
        // el interés. Desde la 2.7.4 no se adelanta ninguna: la 1 queda
        // pagada, el abono baja capital y las 11 restantes se recalculan.
        despues.Count(c => c.Estado == EstadoCuota.Pagada).Should().Be(1, "solo se saldó la cuota 1");
        despues.Count(c => c.SaldoPorCobrar > 0m).Should().Be(11, "siguen vivas las once que faltan");

        // Liquida el resto
        var impagas = despues.Where(c => c.Estado == EstadoCuota.Pendiente).ToList();
        await _pagos.RegistrarPagoAsync(new SolicitudPago(prestamoId,
            PagoService.CalcularLiquidacion(impagas, FechaNegocio.Hoy), MetodoPago.Efectivo, null, EsLiquidacion: true));

        (await _prestamos.ObtenerResumenesAsync()).Single(p => p.Codigo == codigo)
            .SaldoPendiente.Should().Be(0m, "un préstamo liquidado no debe nada");
    }

    private async Task<string> DescripcionDelUltimoCobroAsync()
    {
        using var conexion = await _factory.AbrirAsync();
        using var cmd = conexion.CreateCommand();
        cmd.CommandText = """
            SELECT descripcion FROM auditoria
            WHERE entidad = 'pago' ORDER BY id DESC LIMIT 1;
            """;
        return (string)(await cmd.ExecuteScalarAsync())!;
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
}
