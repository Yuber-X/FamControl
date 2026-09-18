using System.IO;
using ClosedXML.Excel;
using FAControl.Models;

namespace FAControl.Services.Importacion;

/// <summary>
/// La plantilla de Excel para importar préstamos (pedido del cliente 2026-09-14:
/// "que se pueda llenar de forma intuitiva y sumamente fácil").
///
/// ES EL ÚNICO CAMINO SIN ADIVINAR NADA. Los números se leen como números de la
/// celda, las fechas como fechas y el método de una lista cerrada. Por eso es
/// lo que se recomienda cuando el cliente tiene muchos préstamos que cargar.
///
/// Una fila por préstamo. Para un segundo préstamo del mismo cliente se repite
/// la cédula, o se dejan vacías las columnas del cliente en la fila de abajo.
/// </summary>
public static class PlantillaImportacion
{
    public const string HojaDatos = "Préstamos";
    private const string HojaAyuda = "Cómo llenar";
    private const string HojaListas = "Listas";
    private const string Marca = "FAControl.PlantillaImportacion";

    private sealed record Columna(string Titulo, bool Obligatoria, double Ancho, string Ayuda);

    private static readonly Columna[] Columnas =
    [
        new("Nombre", true, 18, "Nombre(s) del cliente. Ej.: José Luis"),
        new("Apellido", true, 18, "Apellido(s). Ej.: Luciano Pérez"),
        new("Cédula", true, 16, "11 dígitos, con o sin guiones. Ej.: 001-0000000-9"),
        new("Teléfono", false, 14, "Ej.: 809-555-0101"),
        new("Dirección", false, 30, "Sale en el pagaré notarial"),
        new("Correo", false, 24, "Para los recordatorios de pago"),
        new("Capital (RD$)", true, 15, "Monto prestado, solo el número. Ej.: 150000"),
        new("Tasa mensual (%)", true, 13, "Porcentaje MENSUAL, solo el número. Ej.: 3 (para 3%)"),
        new("Cuotas", true, 9, "Cantidad de cuotas. En un préstamo abierto: hasta dónde se proyecta (ej. 12)"),
        new("Método", true, 34, "Elígelo de la lista"),
        new("Frecuencia", true, 12, "Elígela de la lista"),
        new("Fecha del préstamo", false, 14, "Día en que se entregó el dinero"),
        new("Primer pago", true, 14, "Fecha de la primera cuota"),
        new("Capital desde la cuota", false, 12, "Solo en los métodos con meses de solo interés: cuota donde empieza el capital. Ej.: 7"),
        new("Garantía", false, 26, "Ej.: Vehículo Toyota Corolla 2018"),
        new("Notas", false, 30, "Cualquier aclaración del préstamo"),
    ];

    /// <summary>Texto de la lista de métodos → método. El orden es el de Nuevo Préstamo.</summary>
    public static readonly IReadOnlyList<(string Texto, MetodoAmortizacion Metodo)> Metodos =
    [
        ("Interés fijo (dominicano)", MetodoAmortizacion.CuotaFija),
        ("Sistema francés", MetodoAmortizacion.Frances),
        ("Abierto (solo interés)", MetodoAmortizacion.SoloInteres),
        ("Interés fijo primero, capital después", MetodoAmortizacion.CapitalDiferido),
        ("Interés fijo primero, capital después (abierto a abonos)", MetodoAmortizacion.CapitalDiferidoAbierto),
        ("Préstamo abierto (interés mensual, abonos a capital)", MetodoAmortizacion.FrancesAbierto),
    ];

    /// <summary>
    /// Nombres VIEJOS que siguen valiendo al leer una plantilla. El método
    /// cambió de nombre el 2026-09-17 y una plantilla que el cliente llenó
    /// antes tiene que seguir entrando.
    /// </summary>
    private static readonly IReadOnlyList<(string Texto, MetodoAmortizacion Metodo)> MetodosViejos =
    [
        ("Sistema francés abierto", MetodoAmortizacion.FrancesAbierto),
        ("Sistema francés abierto (abonos a capital)", MetodoAmortizacion.FrancesAbierto),
    ];

    public static readonly IReadOnlyList<(string Texto, Modalidad Modalidad)> Frecuencias =
    [
        ("Mensual", Modalidad.Mensual),
        ("Quincenal", Modalidad.Quincenal),
        ("Semanal", Modalidad.Semanal),
        ("Diaria", Modalidad.Diaria),
        ("Pago único", Modalidad.PagoUnico),
    ];

    // ==================================================================
    // Crear
    // ==================================================================

    public static void Crear(string ruta)
    {
        using var libro = new XLWorkbook();
        libro.CustomProperties.Add(Marca, "1");

        CrearAyuda(libro.Worksheets.Add(HojaAyuda));
        var datos = libro.Worksheets.Add(HojaDatos);
        var listas = libro.Worksheets.Add(HojaListas);

        // Listas desplegables
        for (var i = 0; i < Metodos.Count; i++)
            listas.Cell(i + 1, 1).Value = Metodos[i].Texto;
        for (var i = 0; i < Frecuencias.Count; i++)
            listas.Cell(i + 1, 2).Value = Frecuencias[i].Texto;
        listas.Visibility = XLWorksheetVisibility.VeryHidden;

        const int filasDatos = 500;
        for (var c = 0; c < Columnas.Length; c++)
        {
            var col = Columnas[c];
            var celda = datos.Cell(1, c + 1);
            celda.Value = col.Obligatoria ? $"{col.Titulo} *" : col.Titulo;
            celda.Style.Font.Bold = true;
            celda.Style.Font.FontColor = XLColor.White;
            celda.Style.Fill.BackgroundColor = XLColor.FromHtml(col.Obligatoria ? "#1B263B" : "#415A77");
            celda.Style.Alignment.WrapText = true;
            celda.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            celda.GetComment().AddText(col.Ayuda);
            datos.Column(c + 1).Width = col.Ancho;
        }
        datos.Row(1).Height = 32;
        datos.SheetView.FreezeRows(1);

        var rango = (int columna) => datos.Range(2, columna, filasDatos + 1, columna);

        // Formatos: la cédula y el teléfono como TEXTO (Excel se come los ceros
        // del principio), montos con miles, fechas dd/mm/aaaa.
        rango(Indice("Cédula")).Style.NumberFormat.Format = "@";
        rango(Indice("Teléfono")).Style.NumberFormat.Format = "@";
        rango(Indice("Capital (RD$)")).Style.NumberFormat.Format = "#,##0.00";
        rango(Indice("Tasa mensual (%)")).Style.NumberFormat.Format = "0.00##";
        rango(Indice("Fecha del préstamo")).Style.NumberFormat.Format = "dd/mm/yyyy";
        rango(Indice("Primer pago")).Style.NumberFormat.Format = "dd/mm/yyyy";

        var metodo = rango(Indice("Método")).CreateDataValidation();
        metodo.List(listas.Range(1, 1, Metodos.Count, 1), true);
        metodo.ErrorTitle = "Método";
        metodo.ErrorMessage = "Elige un método de la lista.";

        var frecuencia = rango(Indice("Frecuencia")).CreateDataValidation();
        frecuencia.List(listas.Range(1, 2, Frecuencias.Count, 2), true);
        frecuencia.ErrorTitle = "Frecuencia";
        frecuencia.ErrorMessage = "Elige una frecuencia de la lista.";

        var capital = rango(Indice("Capital (RD$)")).CreateDataValidation();
        capital.Decimal.GreaterThan(0);
        capital.ErrorMessage = "El capital es un número mayor que cero, sin RD$ ni letras.";

        var tasa = rango(Indice("Tasa mensual (%)")).CreateDataValidation();
        tasa.Decimal.Between(0, 100);
        tasa.ErrorMessage = "La tasa mensual es un número entre 0 y 100. Para 3% escribe 3.";

        var cuotas = rango(Indice("Cuotas")).CreateDataValidation();
        cuotas.WholeNumber.Between(1, 1000);
        cuotas.ErrorMessage = "Las cuotas son un número entero.";

        foreach (var nombreFecha in new[] { "Fecha del préstamo", "Primer pago" })
        {
            var fecha = rango(Indice(nombreFecha)).CreateDataValidation();
            fecha.Date.Between(new DateTime(1990, 1, 1), new DateTime(2100, 12, 31));
            fecha.ErrorMessage = "Escribe una fecha. Ej.: 02/07/2026";
        }

        // Frecuencia mensual por defecto: es la de casi todos los préstamos
        rango(Indice("Frecuencia")).Value = "Mensual";

        datos.SetTabActive();
        libro.SaveAs(ruta);
    }

    private static void CrearAyuda(IXLWorksheet hoja)
    {
        var lineas = new[]
        {
            "PLANTILLA PARA IMPORTAR PRÉSTAMOS — FAControl",
            "",
            "1. Llena la hoja \"Préstamos\": una fila por cada préstamo.",
            "2. Las columnas con * son obligatorias. Las demás, si las tienes, mejor.",
            "3. Escribe los montos y la tasa SOLO con el número: 150000 y 3 (no \"RD$150,000\" ni \"3%\").",
            "4. Método y Frecuencia se eligen de la lista que aparece al hacer clic en la celda.",
            "5. Si un cliente tiene DOS préstamos: pon cada préstamo en su fila y repite la cédula,",
            "   o deja vacías las columnas del cliente en la fila de abajo.",
            "6. Guarda el archivo y en FAControl usa Importar préstamos → Excel.",
            "",
            "Pasa el mouse sobre cada título de la hoja \"Préstamos\" para ver una explicación.",
            "",
            "EJEMPLO (no lo copies en la hoja Préstamos, es solo para ver cómo va):",
        };
        for (var i = 0; i < lineas.Length; i++)
            hoja.Cell(i + 1, 1).Value = lineas[i];
        hoja.Cell(1, 1).Style.Font.Bold = true;
        hoja.Cell(1, 1).Style.Font.FontSize = 14;
        hoja.Cell(1, 1).Style.Font.FontColor = XLColor.FromHtml("#1B263B");

        var fila = lineas.Length + 2;
        for (var c = 0; c < Columnas.Length; c++)
        {
            var t = hoja.Cell(fila, c + 1);
            t.Value = Columnas[c].Titulo;
            t.Style.Font.Bold = true;
            t.Style.Fill.BackgroundColor = XLColor.FromHtml("#EEF0FE");
        }
        object?[] ejemplo1 = ["José Luis", "Luciano", "001-0000000-9", "809-555-0101", "Piedra Blanca, Bonao", "",
            150000, 3, 18, "Interés fijo (dominicano)", "Mensual", new DateTime(2026, 6, 2), new DateTime(2026, 7, 2), null,
            "Automóvil Suzuki", ""];
        object?[] ejemplo2 = ["", "", "", "", "", "", 400000, 2, 12, "Abierto (solo interés)", "Mensual",
            new DateTime(2026, 7, 1), new DateTime(2026, 8, 1), null, "Camión Isuzu", "Segundo préstamo del mismo cliente"];
        foreach (var (valores, desplazamiento) in new[] { (ejemplo1, 1), (ejemplo2, 2) })
            for (var c = 0; c < valores.Length; c++)
            {
                var celda = hoja.Cell(fila + desplazamiento, c + 1);
                switch (valores[c])
                {
                    case null: break;
                    case string s: celda.Value = s; break;
                    case int n: celda.Value = n; break;
                    case DateTime d: celda.Value = d; celda.Style.NumberFormat.Format = "dd/mm/yyyy"; break;
                }
                celda.Style.Font.FontColor = XLColor.FromHtml("#555553");
            }
        hoja.Columns(1, Columnas.Length).Width = 16;
        hoja.Column(1).Width = 22;
    }

    private static int Indice(string titulo) => Array.FindIndex(Columnas, c => c.Titulo == titulo) + 1;

    // ==================================================================
    // Leer
    // ==================================================================

    /// <summary>¿El archivo es la plantilla? (si no, se lee como Excel cualquiera).</summary>
    public static bool EsPlantilla(string ruta)
    {
        try
        {
            using var libro = new XLWorkbook(ruta);
            return EsPlantilla(libro);
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static bool EsPlantilla(XLWorkbook libro) =>
        libro.TryGetWorksheet(HojaDatos, out var hoja) &&
        hoja.Cell(1, 1).GetString().StartsWith("Nombre", StringComparison.OrdinalIgnoreCase) &&
        hoja.Cell(1, Indice("Capital (RD$)")).GetString().StartsWith("Capital", StringComparison.OrdinalIgnoreCase);

    public static ResultadoImportacion Leer(string ruta)
    {
        using var libro = new XLWorkbook(ruta);
        if (!EsPlantilla(libro))
            throw new DocumentoNoReconocidoException("El Excel no es la plantilla de FAControl.");

        var hoja = libro.Worksheet(HojaDatos);
        var ultima = hoja.LastRowUsed()?.RowNumber() ?? 1;

        var fichas = new List<(ClienteLeido Cliente, List<Hallazgo> Avisos, List<PrestamoLeido> Prestamos)>();

        for (var f = 2; f <= ultima; f++)
        {
            string Texto(string titulo) => hoja.Cell(f, Indice(titulo)).GetFormattedString().Trim();
            var celdaCapital = hoja.Cell(f, Indice("Capital (RD$)"));

            var hayPrestamo = !celdaCapital.IsEmpty() || Texto("Cuotas").Length > 0 || Texto("Tasa mensual (%)").Length > 0;
            var hayCliente = Texto("Nombre").Length > 0 || Texto("Apellido").Length > 0 || Texto("Cédula").Length > 0;
            if (!hayPrestamo && !hayCliente)
                continue;

            var avisosPrestamo = new List<Hallazgo>();
            var prestamo = LeerPrestamo(hoja, f, avisosPrestamo);

            if (!hayCliente && fichas.Count > 0)
            {
                // Fila sin cliente: otro préstamo del cliente de arriba
                fichas[^1].Prestamos.Add(prestamo);
                continue;
            }

            var avisosCliente = new List<Hallazgo>();
            string? cedula = null;
            if (Texto("Cédula") is { Length: > 0 } tc && LectorValores.Cedula(tc) is { } lc)
            {
                cedula = lc.Valor;
                if (lc.Duda is { } d)
                    avisosCliente.Add(new(CamposImportacion.Cedula, NivelHallazgo.Advertencia, d, true));
            }
            string? telefono = null;
            if (Texto("Teléfono") is { Length: > 0 } tt && LectorValores.Telefono(tt) is { } lt)
            {
                telefono = lt.Valor;
                if (lt.Duda is { } d)
                    avisosCliente.Add(new(CamposImportacion.Telefono, NivelHallazgo.Advertencia, d, true));
            }

            var cliente = new ClienteLeido
            {
                Nombre = Vacio(Texto("Nombre")),
                Apellido = Vacio(Texto("Apellido")),
                Cedula = cedula,
                Telefono = telefono,
                Direccion = Vacio(Texto("Dirección")),
                Email = Vacio(Texto("Correo"))
            };

            // Misma cédula que un cliente anterior: es otro préstamo suyo
            var existente = cedula is null ? -1 : fichas.FindIndex(x => x.Cliente.Cedula == cedula);
            if (existente >= 0)
                fichas[existente].Prestamos.Add(prestamo);
            else
                fichas.Add((cliente, avisosCliente, [prestamo]));
        }

        if (fichas.Count == 0)
            throw new DocumentoNoReconocidoException(
                "La plantilla está vacía. Llena al menos una fila en la hoja \"Préstamos\" y vuelve a importarla.");

        return new ResultadoImportacion(TipoDocumentoImportado.PlantillaExcel,
            [.. fichas.Select(x => new FichaImportada(x.Cliente, x.Prestamos, x.Avisos))],
            DesdeOcr: false, Path.GetFileName(ruta));
    }

    private static PrestamoLeido LeerPrestamo(IXLWorksheet hoja, int fila, List<Hallazgo> avisos)
    {
        IXLCell Celda(string titulo) => hoja.Cell(fila, Indice(titulo));

        decimal? Numero(string titulo, string campo)
        {
            var c = Celda(titulo);
            if (c.IsEmpty())
                return null;
            if (c.DataType == XLDataType.Number)
                return Math.Round((decimal)c.GetDouble(), 4, MidpointRounding.AwayFromZero);
            // Escrito como texto ("RD$150,000"): se interpreta con las mismas reglas del papel
            var l = campo == CamposImportacion.Tasa
                ? LectorValores.Porcentaje(c.GetString().Contains('%') ? c.GetString() : c.GetString() + "%")
                : LectorValores.Monto(c.GetString());
            if (l is null)
            {
                avisos.Add(new(campo, NivelHallazgo.Advertencia, $"\"{c.GetString()}\" no es un número. Corrígelo.", true));
                return null;
            }
            if (l.Value.Duda is { } d)
                avisos.Add(new(campo, NivelHallazgo.Advertencia, d, true));
            return l.Value.Valor;
        }

        DateOnly? Fecha(string titulo, string campo)
        {
            var c = Celda(titulo);
            if (c.IsEmpty())
                return null;
            if (c.DataType == XLDataType.DateTime)
                return DateOnly.FromDateTime(c.GetDateTime());
            var l = LectorValores.Fecha(c.GetString());
            if (l is null)
            {
                avisos.Add(new(campo, NivelHallazgo.Advertencia, $"\"{c.GetString()}\" no es una fecha. Ej.: 02/07/2026.", true));
                return null;
            }
            if (l.Value.Duda is { } d)
                avisos.Add(new(campo, NivelHallazgo.Advertencia, d, true));
            return l.Value.Valor;
        }

        var textoMetodo = Celda("Método").GetString().Trim();
        MetodoAmortizacion? metodo = Metodos.Concat(MetodosViejos).FirstOrDefault(m =>
            string.Equals(m.Texto, textoMetodo, StringComparison.OrdinalIgnoreCase)) is { Texto: not null } mm ? mm.Metodo : null;
        if (metodo is null && textoMetodo.Length > 0)
            avisos.Add(new(CamposImportacion.Metodo, NivelHallazgo.Advertencia,
                $"\"{textoMetodo}\" no es un método de la lista. Elige uno.", true));

        var textoFrecuencia = Celda("Frecuencia").GetString().Trim();
        Modalidad? modalidad = Frecuencias.FirstOrDefault(m =>
            string.Equals(m.Texto, textoFrecuencia, StringComparison.OrdinalIgnoreCase)) is { Texto: not null } mf ? mf.Modalidad : null;

        var capital = Numero("Capital (RD$)", CamposImportacion.Capital);
        var tasa = Numero("Tasa mensual (%)", CamposImportacion.Tasa);
        var cuotas = Numero("Cuotas", CamposImportacion.Cuotas);
        var inicio = Numero("Capital desde la cuota", CamposImportacion.CuotaInicioCapital);

        if (cuotas is { } q && q != Math.Truncate(q))
            avisos.Add(new(CamposImportacion.Cuotas, NivelHallazgo.Advertencia, $"Las cuotas no pueden tener decimales ({q}).", true));

        return new PrestamoLeido
        {
            Capital = capital is { } cap ? Math.Round(cap, 2, MidpointRounding.AwayFromZero) : null,
            TasaMensual = tasa,
            Cuotas = cuotas is { } n ? (int)n : null,
            Metodo = metodo,
            Modalidad = modalidad,
            FechaPrestamo = Fecha("Fecha del préstamo", CamposImportacion.FechaPrestamo),
            PrimerPago = Fecha("Primer pago", CamposImportacion.PrimerPago),
            CuotaInicioCapital = inicio is { } i ? (int)i : null,
            Garantia = Vacio(Celda("Garantía").GetString().Trim()),
            Notas = Vacio(Celda("Notas").GetString().Trim()),
            AvisosDeLectura = avisos
        };
    }

    private static string? Vacio(string texto) => string.IsNullOrWhiteSpace(texto) ? null : texto;
}
