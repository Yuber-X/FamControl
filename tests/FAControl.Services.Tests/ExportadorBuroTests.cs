using ClosedXML.Excel;
using FAControl.Models;
using FAControl.Services;
using FluentAssertions;

namespace FAControl.Services.Tests;

/// <summary>
/// Escribe el archivo de verdad en un temporal y lo vuelve a leer. Comprueba
/// tres cosas que no se ven mirando el código: que la plantilla de Equifax
/// quedó bien embebida, que los datos caen en la columna que les toca entre
/// las cincuenta, y que las reglas del instructivo sobre celdas vacías se
/// cumplen en el papel y no solo en el cálculo.
/// </summary>
public class ExportadorBuroTests : IDisposable
{
    private static readonly DateOnly Corte = new(2026, 11, 29);
    private readonly string _ruta = Path.Combine(
        Path.GetTempPath(), $"buro_prueba_{Guid.NewGuid():N}.xlsx");

    public void Dispose()
    {
        if (File.Exists(_ruta))
            File.Delete(_ruta);
        GC.SuppressFinalize(this);
    }

    private const int FilaEncabezados = 6;
    private const int PrimeraFila = 7;

    private static CuotaParaBuro Cuota(int diasAntesDelCorte, decimal monto, decimal pagado = 0m,
        EstadoCuota estado = EstadoCuota.Pendiente, decimal? capital = null)
        => new(Corte.AddDays(-diasAntesDelCorte), monto, pagado, capital ?? monto, 0m, estado);

    private static PrestamoParaBuro Prestamo(
        IReadOnlyList<CuotaParaBuro> cuotas,
        TipoPrestamoBuro? tipo = TipoPrestamoBuro.Consumo,
        bool reestructurado = false,
        EstadoPrestamo estado = EstadoPrestamo.Activo)
        => new(
            PrestamoId: 1,
            ClienteId: 42,
            Cedula: "001-1234567-8",
            Nombre: "Dionicia",
            Apellido: "Lagares Sanchez",
            Telefono: "809-555-0100",
            Direccion: "Calle Duarte 15",
            Buro: new DatosBuroCliente(
                Sexo: SexoPersona.Femenino,
                EstadoCivil: EstadoCivilBuro.Soltero,
                Ocupacion: "Comerciante",
                FechaNacimiento: new DateOnly(1985, 3, 14),
                Nacionalidad: "Dominicana",
                Provincia: "Santo Domingo",
                MonedaSalario: "DOP",
                SalarioMensual: 45_000m),
            Codigo: "P-0004",
            MontoCapital: 100_000m,
            Moneda: "DOP",
            TasaInteres: 5m,
            PlazoCuotas: cuotas.Count,
            Modalidad: Modalidad.Mensual,
            FechaInicio: new DateOnly(2026, 5, 15),
            FechaPrestamo: new DateOnly(2026, 5, 12),
            Estado: estado,
            TipoBuro: tipo,
            Reestructurado: reestructurado,
            FechaUltimoPago: new DateOnly(2026, 11, 19),
            MontoUltimoPago: 8_000m,
            Cuotas: cuotas);

    private IXLWorksheet Generar(params PrestamoParaBuro[] prestamos)
    {
        var reporte = CalculadorBuro.Armar(prestamos, Corte);
        ExportadorBuro.Escribir(reporte, _ruta);
        return new XLWorkbook(_ruta).Worksheets.First();
    }

    [Fact]
    public void La_plantilla_embebida_conserva_los_50_titulos_de_Equifax()
    {
        var hoja = Generar(Prestamo([Cuota(-30, 9_000m)]));

        hoja.Cell(FilaEncabezados, 1).GetString().Should().Be("TIPO DE ENTIDAD");
        hoja.Cell(FilaEncabezados, 28).GetString().Should().Be("ESTATUS");
        hoja.Cell(FilaEncabezados, 39).GetString().Should().Be("PERIODO DE ATRASO 1");
        hoja.Cell(FilaEncabezados, 48).GetString().Should().Be("PERIODO DE ATRASO 10");
        hoja.Cell(FilaEncabezados, 50).GetString().Should().Be("DIAS EN ATRASO");
    }

    [Fact]
    public void Los_datos_del_cliente_caen_en_su_columna()
    {
        var hoja = Generar(Prestamo([Cuota(-30, 9_000m)]));

        hoja.Cell(PrimeraFila, 1).GetString().Should().Be("P");
        hoja.Cell(PrimeraFila, 2).GetString().Should().Be("Dionicia");
        hoja.Cell(PrimeraFila, 3).GetString().Should().Be("Lagares Sanchez");
        hoja.Cell(PrimeraFila, 4).GetString().Should().Be("001-1234567-8");
        hoja.Cell(PrimeraFila, 5).GetString().Should().Be("F");
        hoja.Cell(PrimeraFila, 6).GetString().Should().Be("S");
        hoja.Cell(PrimeraFila, 8).GetString().Should().Be("42", "el código de cliente es su id, no el del préstamo");
        hoja.Cell(PrimeraFila, 27).GetString().Should().Be("P-0004");
    }

    [Fact]
    public void Las_fechas_salen_en_el_formato_YYYYMMDD_que_pide_el_instructivo()
    {
        var hoja = Generar(Prestamo([Cuota(-30, 9_000m)]));

        hoja.Cell(PrimeraFila, 9).GetString().Should().Be("19850314", "fecha de nacimiento");
        hoja.Cell(PrimeraFila, 24).GetString().Should().Be("20260512", "fecha de apertura");
        hoja.Cell(PrimeraFila, 26).GetString().Should().Be("20261119", "fecha del último pago");
    }

    [Fact]
    public void La_moneda_se_traduce_de_ISO_a_la_notacion_del_buro()
    {
        var hoja = Generar(Prestamo([Cuota(-30, 9_000m)]));

        hoja.Cell(PrimeraFila, 21).GetString().Should().Be("RD$", "moneda del salario");
        hoja.Cell(PrimeraFila, 30).GetString().Should().Be("RD$", "moneda del crédito");
    }

    [Fact]
    public void Una_cuenta_al_dia_deja_los_campos_de_atraso_vacios()
    {
        // Instructivo pág. 6: con "N" no puede haber monto en TOTAL DE ATRASO
        // ni en ningún PERIODO DE ATRASO.
        var hoja = Generar(Prestamo([Cuota(-30, 9_000m)]));

        hoja.Cell(PrimeraFila, 28).GetString().Should().Be("N");
        hoja.Cell(PrimeraFila, 35).IsEmpty().Should().BeTrue("TOTAL DE ATRASO");
        hoja.Cell(PrimeraFila, 50).IsEmpty().Should().BeTrue("DIAS EN ATRASO");
        for (var col = 39; col <= 48; col++)
            hoja.Cell(PrimeraFila, col).IsEmpty().Should().BeTrue($"PERIODO DE ATRASO {col - 38}");
    }

    [Fact]
    public void Una_cuenta_en_atraso_llena_una_sola_columna_de_periodo()
    {
        // 95 días de atraso → estatus L (91-120) y columna PERIODO DE ATRASO 4.
        var hoja = Generar(Prestamo([Cuota(95, 9_000m), Cuota(65, 9_000m)]));

        hoja.Cell(PrimeraFila, 28).GetString().Should().Be("L");
        hoja.Cell(PrimeraFila, 50).GetValue<int>().Should().Be(95);

        var total = hoja.Cell(PrimeraFila, 35).GetValue<decimal>();
        total.Should().Be(18_000m, "las dos cuotas vencidas sin cobrar");

        hoja.Cell(PrimeraFila, 42).GetValue<decimal>().Should().Be(total, "PERIODO DE ATRASO 4");

        var llenas = Enumerable.Range(39, 10).Count(c => !hoja.Cell(PrimeraFila, c).IsEmpty());
        llenas.Should().Be(1, "el instructivo admite una sola columna de período por registro");
    }

    [Fact]
    public void Un_refinanciado_conserva_la_sigla_del_credito_original()
    {
        var hoja = Generar(Prestamo([Cuota(-30, 9_000m)],
            tipo: TipoPrestamoBuro.Microcredito, reestructurado: true));

        hoja.Cell(PrimeraFila, 29).GetString().Should().Be("REESTRUCTURADO MIC");
    }

    [Fact]
    public void Sin_tipo_de_prestamo_la_celda_queda_vacia_en_vez_de_inventar_una_sigla()
    {
        var hoja = Generar(Prestamo([Cuota(-30, 9_000m)], tipo: null));

        hoja.Cell(PrimeraFila, 29).IsEmpty().Should().BeTrue();
    }

    [Fact]
    public void Cada_prestamo_ocupa_su_propia_fila_a_partir_de_la_septima()
    {
        var hoja = Generar(
            Prestamo([Cuota(-30, 9_000m)]),
            Prestamo([Cuota(40, 9_000m)]),
            Prestamo([Cuota(200, 9_000m)]));

        hoja.Cell(PrimeraFila, 28).GetString().Should().Be("N");
        hoja.Cell(PrimeraFila + 1, 28).GetString().Should().Be("A");
        hoja.Cell(PrimeraFila + 2, 28).GetString().Should().Be("C");
        hoja.Cell(PrimeraFila + 3, 1).IsEmpty().Should().BeTrue("no hay una cuarta fila");
    }

    [Fact]
    public void Un_prestamo_saldado_reporta_S_y_sin_monto_adeudado()
    {
        var cuotas = new[]
        {
            Cuota(60, 9_000m, pagado: 9_000m, estado: EstadoCuota.Pagada),
            Cuota(30, 9_000m, pagado: 9_000m, estado: EstadoCuota.Pagada)
        };
        var hoja = Generar(Prestamo(cuotas, estado: EstadoPrestamo.Pagado));

        hoja.Cell(PrimeraFila, 28).GetString().Should().Be("S");
        hoja.Cell(PrimeraFila, 32).GetValue<decimal>().Should().Be(0m);
        hoja.Cell(PrimeraFila, 35).IsEmpty().Should().BeTrue();
    }
}
