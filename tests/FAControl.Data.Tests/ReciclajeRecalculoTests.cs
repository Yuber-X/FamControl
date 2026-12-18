using FluentAssertions;
using MySqlConnector;
using FAControl.Common;
using FAControl.Data;
using FAControl.Models;
using FAControl.Services;

namespace FAControl.Data.Tests;

/// <summary>
/// PRÉSTAMOS FANTASMA (pedido del cliente 2026-09-10).
///
/// Eliminar un préstamo tiene que dejar el Panel, los Reportes y los listados
/// exactamente como si ese préstamo nunca se hubiera dado — y restaurarlo tiene
/// que devolverlos exactamente a como estaban. Nada de "casi igual".
///
/// POR QUÉ ESTE TEST Y NO UNA REVISIÓN DEL CÓDIGO. Los filtros son 28 puntos
/// repartidos en 5 repositorios; leerlos uno por uno prueba que hoy están, no
/// que mañana sigan. Este test toma una FOTO de todos los números antes y
/// después, y compara. Si alguien agrega una consulta nueva sin el filtro, o
/// quita uno existente, el número se mueve y el test cae.
///
/// La foto incluye a propósito cosas que NO se agregan por préstamo (los cobros
/// del mes, la proyección de interés, el conteo de cuotas): son justo las que
/// se escapan cuando una consulta suma `cuota` o `pago` sin pasar por
/// `prestamo`.
/// </summary>
[Collection(ColeccionSesionData.Nombre)]
public class ReciclajeRecalculoTests : IAsyncLifetime
{
    private const string CadenaServidor = "Server=localhost;Port=3306;Uid=root;Pwd=root;";
    private const string CadenaTest = CadenaServidor + "Database=facontrol_test;";

    private ConexionFactory _factory = null!;
    private PrestamoService _prestamos = null!;
    private PagoService _pagos = null!;
    private ReciclajeService _reciclaje = null!;
    private DashboardRepository _panel = null!;
    private ReporteRepository _reportes = null!;
    private PrestamoRepository _prestamoRepo = null!;
    private ClienteRepository _clienteRepo = null!;
    private long _clienteId;

    public async Task InitializeAsync()
    {
        await CrearBaseDeDatosDePruebaAsync();

        _factory = new ConexionFactory(CadenaTest);
        _prestamoRepo = new PrestamoRepository(_factory);
        _clienteRepo = new ClienteRepository(_factory);
        var pagoRepo = new PagoRepository(_factory);
        var contadorRepo = new ContadorRepository();
        var auditoria = new AuditoriaService(new AuditoriaRepository(_factory),
            new SesionRepository(_factory), new UsuarioRepository(_factory));

        _prestamos = new PrestamoService(_factory, _prestamoRepo, contadorRepo,
            new AmortizacionService(), auditoria, new VehiculoRepository(_factory),
            new NcfRepository(_factory), pagoRepo, new PrestamoActaRepository(_factory));
        _pagos = new PagoService(_factory, _prestamoRepo, pagoRepo, new CobroRepository(_factory),
            _clienteRepo, contadorRepo, auditoria, new AjustesLocales(), new NcfRepository(_factory));
        _reciclaje = new ReciclajeService(_factory, new ReciclajeRepository(_factory),
            auditoria, new AjustesLocales());
        _panel = new DashboardRepository(_factory);
        _reportes = new ReporteRepository(_factory);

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

    // ============================================================
    // La foto
    // ============================================================

    /// <summary>
    /// Todo lo que el dueño mira. Es un record para poder compararlo entero con
    /// una sola aserción: si cualquier número se movió, el mensaje de falla dice
    /// cuál.
    /// </summary>
    private record Foto(
        decimal CapitalColocado,
        decimal CobrosDelMes,
        int ClientesActivos,
        int PrestamosActivos,
        decimal Morosidad,
        decimal CobrosPorDiaSuma,
        int Alertas,
        decimal ReporteTotalPrestado,
        int ReportePrestamos,
        int CuotasCobradas,
        int CuotasProgramadas,
        decimal ProyeccionInteres,
        decimal IngresosDiariosSuma,
        int FilasPorCliente,
        int PrestamosEnLaLista,
        int PrestamosDelCliente);

    private async Task<Foto> TomarFotoAsync()
    {
        var hoy = FechaNegocio.Hoy;
        var inicioMes = new DateTime(hoy.Year, hoy.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var inicioMesSiguiente = inicioMes.AddMonths(1);
        var inicioMesAnterior = inicioMes.AddMonths(-1);

        // Ventana ancha a propósito: los reportes tienen que dejar de contar el
        // préstamo aunque se pregunte por un rango que lo incluye.
        var desde = inicioMes.AddYears(-1);
        var hasta = inicioMesSiguiente.AddYears(1);

        var panel = await _panel.ObtenerAsync(hoy, inicioMes, inicioMesSiguiente, inicioMesAnterior, null);
        var colocacion = await _reportes.ObtenerColocacionAsync(desde, hasta);
        var cuotas = await _reportes.ContarCuotasAsync(desde, hasta,
            DateOnly.FromDateTime(desde), DateOnly.FromDateTime(hasta));
        var proyeccion = await _reportes.ObtenerProyeccionInteresAsync();
        var ingresos = await _reportes.ObtenerIngresosDiariosAsync(desde, hasta);
        var porCliente = await _reportes.ObtenerPorClienteAsync(desde, hasta);
        var lista = await _prestamoRepo.ObtenerResumenesAsync();
        var delCliente = await _clienteRepo.ContarPrestamosActivosAsync(_clienteId);

        return new Foto(
            panel.CapitalColocado,
            panel.CobrosDelMes,
            panel.ClientesActivos,
            panel.PrestamosActivos,
            panel.Morosidad,
            panel.CobrosPorDia.Sum(c => c.Monto),
            panel.Alertas.Count,
            colocacion.TotalPrestado,
            colocacion.Prestamos,
            cuotas.Cobradas,
            cuotas.Programadas,
            proyeccion,
            ingresos.Sum(i => i.Total),
            porCliente.Count,
            lista.Count,
            delCliente);
    }

    // ============================================================
    // El test
    // ============================================================

    [Fact]
    public async Task Eliminar_borra_el_prestamo_de_todos_los_numeros_y_restaurar_lo_devuelve()
    {
        // ---------- 1. Cómo se ve el negocio sin nada ----------
        var vacio = await TomarFotoAsync();

        // ---------- 2. Un préstamo con un cobro encima ----------
        var (prestamoId, codigo) = await _prestamos.CrearAsync(new NuevoPrestamo(
            _clienteId, 12_000m, 5m, 12, Modalidad.Mensual, MetodoAmortizacion.CuotaFija,
            FechaNegocio.Hoy.AddMonths(-1),   // la 1ra cuota ya venció: entra en morosidad
            Garantia: null, Notas: "Fantasma"));

        await _pagos.RegistrarPagoAsync(new SolicitudPago(
            prestamoId, 1_600m, MetodoPago.Efectivo, "Cobro de prueba"));

        var conPrestamo = await TomarFotoAsync();

        // El préstamo tiene que HABER movido los números; si no, el resto del
        // test no probaría nada.
        conPrestamo.Should().NotBeEquivalentTo(vacio,
            "el préstamo recién creado tiene que aparecer en el Panel y en los reportes");
        conPrestamo.PrestamosActivos.Should().Be(1);
        conPrestamo.CapitalColocado.Should().BeGreaterThan(0);
        conPrestamo.CobrosDelMes.Should().Be(1_600m);
        conPrestamo.PrestamosEnLaLista.Should().Be(1);

        // ---------- 3. Eliminarlo ----------
        await _prestamos.EliminarAsync(prestamoId, liberarNcf: false, motivo: "prueba");

        var trasEliminar = await TomarFotoAsync();

        // ESTA es la aserción que importa: TODO vuelve a como si nunca se hubiera
        // prestado. No "casi": exactamente.
        trasEliminar.Should().BeEquivalentTo(vacio,
            "un préstamo eliminado no puede dejar ni un peso ni una fila en ningún " +
            "panel, gráfico, reporte ni listado");

        // ---------- 4. Restaurarlo ----------
        var item = (await _reciclaje.ObtenerAsync(TipoReciclaje.Prestamo))
            .Single(i => i.Id == prestamoId);
        item.Codigo.Should().Be(codigo);

        await _reciclaje.RestaurarAsync(item);

        var trasRestaurar = await TomarFotoAsync();

        // Y al volver, vuelve entero: el mismo capital, los mismos cobros, las
        // mismas cuotas. Restaurar no es crear de nuevo.
        trasRestaurar.Should().BeEquivalentTo(conPrestamo,
            "restaurar tiene que devolver los números exactamente a como estaban");
    }

    /// <summary>
    /// El préstamo eliminado desaparece del negocio pero NO del Historial. Es la
    /// otra mitad del pedido: "que no haya préstamos fantasmas" no puede
    /// significar "que no quede rastro de quién lo borró".
    /// </summary>
    [Fact]
    public async Task El_prestamo_eliminado_sigue_en_el_historial()
    {
        var (prestamoId, codigo) = await _prestamos.CrearAsync(new NuevoPrestamo(
            _clienteId, 5_000m, 4m, 6, Modalidad.Mensual, MetodoAmortizacion.CuotaFija,
            FechaNegocio.Hoy.AddMonths(1), null, null));

        await _prestamos.EliminarAsync(prestamoId, liberarNcf: false, motivo: "se cargó dos veces");

        (await _prestamoRepo.ObtenerResumenesAsync())
            .Should().NotContain(p => p.Codigo == codigo, "ya no es parte de la cartera");

        using var conexion = await _factory.AbrirAsync();
        using var cmd = conexion.CreateCommand();
        cmd.CommandText = """
            SELECT descripcion FROM auditoria
            WHERE entidad = 'prestamo' AND entidad_id = @id AND accion = 'eliminar';
            """;
        cmd.Parameters.AddWithValue("@id", prestamoId);
        var descripcion = (string?)await cmd.ExecuteScalarAsync();

        descripcion.Should().NotBeNull();
        descripcion.Should().Contain(codigo).And.Contain("se cargó dos veces");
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
