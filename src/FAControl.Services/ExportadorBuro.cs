using System.IO;
using System.Reflection;
using ClosedXML.Excel;
using FAControl.Models;

namespace FAControl.Services;

/// <summary>
/// Escribe el reporte en la plantilla que mandó Equifax.
///
/// POR QUE SOBRE LA PLANTILLA Y NO UN EXCEL NUEVO
/// La estructura tiene seis filas de encabezado (nombre del afiliado, el
/// teléfono y el correo de recolección, los grupos "Datos Personales /
/// Información Demográfica / Datos Laborales / Datos de la Cuenta / Períodos
/// de Vencimiento" y recién después los 50 títulos). Rearmar todo eso a mano
/// es garantizar que un día deje de coincidir. Se abre el archivo original,
/// se escribe desde la fila 7 y listo.
///
/// Antes de escribir una sola celda se verifica que los títulos de la fila 6
/// sean los esperados. Si Equifax cambia la plantilla, esto falla con un
/// mensaje claro en vez de mandar los montos corridos de columna, que es la
/// clase de error que nadie nota hasta que el buró reporta mal a alguien.
/// </summary>
public static class ExportadorBuro
{
    private const string RecursoPlantilla = "FAControl.Services.plantilla_buro_equifax.xlsx";

    /// <summary>Fila donde la plantilla tiene los títulos de las 50 columnas.</summary>
    private const int FilaEncabezados = 6;

    /// <summary>Primera fila de datos.</summary>
    private const int PrimeraFila = 7;

    /// <summary>
    /// Los 50 títulos, en orden, tal como vienen en la plantilla del
    /// 2026-10-23 (los dos espacios de "MONTO ULTIMO  PAGO" son del original).
    /// </summary>
    private static readonly string[] Encabezados =
    [
        "TIPO DE ENTIDAD", "NOMBRES", "APELLIDOS", "CEDULA O RNC", "SEXO", "ESTADO CIVIL",
        "OCUPACION", "CODIGO DE CLIENTE", "FECHA DE NACIMIENTO", "NACIONALIDAD", "DIRECCION",
        "SECTOR", "CALLE/NUMERO", "MUNICIPIO", "CIUDAD", "PROVINCIA", "PAÍS", "TELEFONO1",
        "TELEFONO2", "EMPRESA DONDE TRABAJA", "MONEDA SALARIO", "SALARIO MENSUAL",
        "RELACIÓN TIPO", "FECHA APERTURA", "FECHA VENCIMIENTO", "FECHA ULTIMO PAGO",
        "NUMERO CUENTA", "ESTATUS", "TIPO DE PRESTAMO", "MONEDA", "CREDITO APROBADO",
        "MONTO ADEUDADO", "PAGO MANDATORIO O CUOTA", "MONTO ULTIMO  PAGO", "TOTAL DE ATRASO",
        "TASA DE INTERES", "FORMA DE PAGO", "CANTIDAD DE CUOTAS",
        "PERIODO DE ATRASO 1", "PERIODO DE ATRASO 2", "PERIODO DE ATRASO 3",
        "PERIODO DE ATRASO 4", "PERIODO DE ATRASO 5", "PERIODO DE ATRASO 6",
        "PERIODO DE ATRASO 7", "PERIODO DE ATRASO 8", "PERIODO DE ATRASO 9",
        "PERIODO DE ATRASO 10", "CUENTA DE REFERENCIA", "DIAS EN ATRASO"
    ];

    /// <summary>Columna (1-based) de PERIODO DE ATRASO 1.</summary>
    private const int ColPrimerPeriodo = 39;

    /// <summary>Escribe el archivo y devuelve cuántas filas de datos quedaron.</summary>
    public static int Escribir(ReporteBuro reporte, string rutaDestino)
    {
        // El MemoryStream vive tanto como el libro: ClosedXML lo sigue leyendo
        // al guardar, así que cerrarlo antes de SaveAs tira
        // ObjectDisposedException. Por eso se declara acá y no dentro del
        // método que abre la plantilla.
        using var plantilla = LeerPlantilla();
        using var libro = new XLWorkbook(plantilla);
        var hoja = libro.Worksheets.First();

        VerificarPlantilla(hoja);

        var fila = PrimeraFila;
        foreach (var f in reporte.Filas)
        {
            EscribirFila(hoja, fila, f);
            fila++;
        }

        libro.SaveAs(rutaDestino);
        return reporte.Filas.Count;
    }

    /// <summary>
    /// La plantilla embebida, copiada a memoria. Se copia en vez de usar el
    /// stream de recursos directo porque ClosedXML necesita poder
    /// reposicionarse sobre él.
    /// </summary>
    private static MemoryStream LeerPlantilla()
    {
        using var flujo = Assembly.GetExecutingAssembly().GetManifestResourceStream(RecursoPlantilla)
            ?? throw new InvalidOperationException(
                $"No se encontró la plantilla del buró embebida ({RecursoPlantilla}).");

        var memoria = new MemoryStream();
        flujo.CopyTo(memoria);
        memoria.Position = 0;
        return memoria;
    }

    /// <summary>
    /// Que la fila 6 siga diciendo lo que decía. Compara ignorando mayúsculas
    /// y espacios de más, que es lo único que cambia sin querer al editar el
    /// archivo; cualquier otra diferencia es una plantilla distinta.
    /// </summary>
    private static void VerificarPlantilla(IXLWorksheet hoja)
    {
        for (var i = 0; i < Encabezados.Length; i++)
        {
            var leido = hoja.Cell(FilaEncabezados, i + 1).GetString();
            if (!Normalizar(leido).Equals(Normalizar(Encabezados[i]), StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    $"La plantilla del buró cambió: en la columna {i + 1} de la fila {FilaEncabezados} " +
                    $"se esperaba «{Encabezados[i]}» y dice «{leido}». " +
                    "Hay que actualizar assets/plantilla_buro_equifax.xlsx y la lista de columnas " +
                    "de ExportadorBuro antes de volver a reportar.");
            }
        }
    }

    private static string Normalizar(string s) =>
        string.Join(' ', s.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

    private static void EscribirFila(IXLWorksheet hoja, int fila, FilaReporteBuro f)
    {
        void Texto(int col, string? valor)
        {
            if (!string.IsNullOrWhiteSpace(valor))
                hoja.Cell(fila, col).Value = valor;
        }

        void Numero(int col, decimal? valor)
        {
            if (valor.HasValue)
                hoja.Cell(fila, col).Value = valor.Value;
        }

        // Las fechas van como texto YYYYMMDD y no como fecha de Excel: el
        // instructivo pide ese formato literal y una celda de fecha se
        // muestra según la configuración regional de quien abra el archivo.
        void Fecha(int col, DateOnly? valor)
        {
            if (valor.HasValue)
                hoja.Cell(fila, col).SetValue(valor.Value.ToString("yyyyMMdd"));
        }

        Texto(1, f.TipoEntidad == TipoEntidadBuro.Empresa ? "E" : "P");
        Texto(2, f.Nombres);
        Texto(3, f.Apellidos);
        Texto(4, f.CedulaORnc);
        Texto(5, f.Sexo switch
        {
            SexoPersona.Masculino => "M",
            SexoPersona.Femenino => "F",
            _ => null
        });
        Texto(6, f.EstadoCivil switch
        {
            EstadoCivilBuro.Soltero => "S",
            EstadoCivilBuro.Casado => "C",
            EstadoCivilBuro.UnionLibre => "U",
            EstadoCivilBuro.Divorciado => "D",
            _ => null
        });
        Texto(7, f.Ocupacion);
        Texto(8, f.CodigoCliente);
        Fecha(9, f.FechaNacimiento);
        Texto(10, f.Nacionalidad);
        Texto(11, f.Direccion);
        Texto(12, f.Sector);
        Texto(13, f.CalleNumero);
        Texto(14, f.Municipio);
        Texto(15, f.Ciudad);
        Texto(16, f.Provincia);
        Texto(17, f.Pais);
        Texto(18, f.Telefono1);
        Texto(19, f.Telefono2);
        Texto(20, f.EmpresaTrabajo);
        Texto(21, Moneda(f.MonedaSalario));
        Numero(22, f.SalarioMensual);
        hoja.Cell(fila, 23).Value = f.RelacionTipo;
        Fecha(24, f.FechaApertura);
        Fecha(25, f.FechaVencimiento);
        Fecha(26, f.FechaUltimoPago);
        Texto(27, f.NumeroCuenta);
        Texto(28, f.Estatus switch
        {
            EstatusCuentaBuro.Normal => "N",
            EstatusCuentaBuro.Saldado => "S",
            EstatusCuentaBuro.Atraso => "A",
            EstatusCuentaBuro.Legal => "L",
            _ => "C"
        });
        Texto(29, TipoPrestamo(f));
        Texto(30, Moneda(f.Moneda));
        Numero(31, f.CreditoAprobado);
        Numero(32, f.MontoAdeudado);
        Numero(33, f.PagoMandatorio);
        Numero(34, f.MontoUltimoPago);
        // Con estatus N o S el instructivo exige que vaya vacío, no en cero.
        if (f.TotalAtraso > 0m)
            hoja.Cell(fila, 35).Value = f.TotalAtraso;
        Numero(36, f.TasaInteres);
        Texto(37, f.FormaPago);
        hoja.Cell(fila, 38).Value = f.CantidadCuotas;

        // Una sola de las diez columnas lleva monto, y es el mismo que
        // TOTAL DE ATRASO (instructivo págs. 9 a 11).
        if (f.PeriodoAtraso is int periodo && f.TotalAtraso > 0m)
            hoja.Cell(fila, ColPrimerPeriodo + periodo - 1).Value = f.TotalAtraso;

        Texto(49, f.CuentaReferencia);
        if (f.DiasEnAtraso > 0)
            hoja.Cell(fila, 50).Value = f.DiasEnAtraso;
    }

    /// <summary>ISO 4217 adentro, "RD$"/"US$" para el buró.</summary>
    private static string? Moneda(string? iso) => iso switch
    {
        "DOP" => "RD$",
        "USD" => "US$",
        null or "" => null,
        _ => iso
    };

    private static string? TipoPrestamo(FilaReporteBuro f)
    {
        if (f.TipoPrestamo is null)
            return null;

        var sigla = f.TipoPrestamo switch
        {
            TipoPrestamoBuro.Consumo => "CON",
            TipoPrestamoBuro.Vivienda => "VIV",
            TipoPrestamoBuro.Comercial => "COM",
            TipoPrestamoBuro.Microcredito => "MIC",
            _ => "FIV"
        };

        // Un refinanciado conserva la sigla del crédito original para que no
        // se pierda la trazabilidad (instructivo pág. 7).
        return f.Reestructurado ? $"REESTRUCTURADO {sigla}" : sigla;
    }
}
