namespace FAControl.Models;

/// <summary>De qué tipo de papel salió la información (decide qué lector se usó).</summary>
public enum TipoDocumentoImportado
{
    /// <summary>La plantilla de Excel que exporta FAControl: lectura exacta.</summary>
    PlantillaExcel,
    /// <summary>Bloques "Nombre / Cédula / Capital / Porcentaje…" (la cartera del cliente).</summary>
    FichasDeClientes,
    /// <summary>Pagaré notarial: deudor y préstamo redactados.</summary>
    PagareNotarial,
    /// <summary>Pagaré simple: "Yo, X, cédula # debo pagar…" y la tabla de cuotas.</summary>
    Pagare,
    /// <summary>Tabla de amortización: solo el préstamo, sin datos del cliente.</summary>
    TablaAmortizacion
}

/// <summary>
/// Qué tan grave es lo que se encontró en un campo. Son los DOS íconos que pidió
/// el cliente (2026-09-14): ⚠ amarillo y ⓘ gris. No se usa azul: se confunde
/// con un enlace.
/// </summary>
public enum NivelHallazgo
{
    /// <summary>ⓘ gris: el campo está vacío y hay que llenarlo.</summary>
    Falta,
    /// <summary>⚠ amarillo: hay un valor, pero algo en él no cuadra o hay que confirmarlo.</summary>
    Advertencia
}

/// <summary>Algo que el usuario tiene que mirar en un campo antes de registrar.</summary>
/// <param name="Campo">Uno de <see cref="CamposImportacion"/>.</param>
/// <param name="Bloquea">True = no se puede registrar mientras siga así.</param>
public sealed record Hallazgo(string Campo, NivelHallazgo Nivel, string Mensaje, bool Bloquea);

/// <summary>Nombres de los campos, compartidos por lectores, validador y pantalla.</summary>
public static class CamposImportacion
{
    public const string Nombre = "nombre";
    public const string Apellido = "apellido";
    public const string Cedula = "cedula";
    public const string Telefono = "telefono";
    public const string Direccion = "direccion";
    public const string Email = "email";

    public const string Capital = "capital";
    public const string Tasa = "tasa";
    public const string Cuotas = "cuotas";
    public const string Metodo = "metodo";
    public const string Modalidad = "modalidad";
    public const string FechaPrestamo = "fecha_prestamo";
    public const string PrimerPago = "primer_pago";
    public const string CuotaInicioCapital = "cuota_inicio_capital";
    public const string Garantia = "garantia";

    /// <summary>Los campos que salen de un número leído: los que el OCR puede errar.</summary>
    public static readonly IReadOnlySet<string> Numericos = new HashSet<string>
    {
        Cedula, Telefono, Capital, Tasa, Cuotas, FechaPrestamo, PrimerPago, CuotaInicioCapital
    };
}

/// <summary>
/// El cliente tal como vino en el papel. Todo opcional: el lector llena lo que
/// encuentra y la pantalla pide el resto.
/// </summary>
public sealed record ClienteLeido
{
    public string? Nombre { get; init; }
    public string? Apellido { get; init; }
    public string? Cedula { get; init; }
    public string? Telefono { get; init; }
    public string? Direccion { get; init; }
    public string? Email { get; init; }
    /// <summary>Lo que el papel decía de la persona y no tiene campo (ej. "comerciante").</summary>
    public string? Observaciones { get; init; }

    /// <summary>Ningún dato del cliente: el documento traía solo préstamos.</summary>
    public bool EstaVacio =>
        string.IsNullOrWhiteSpace(Nombre) && string.IsNullOrWhiteSpace(Apellido) &&
        string.IsNullOrWhiteSpace(Cedula) && string.IsNullOrWhiteSpace(Telefono) &&
        string.IsNullOrWhiteSpace(Direccion);
}

/// <summary>
/// El préstamo tal como vino en el papel, más lo que el papel "decía" que
/// sirve para verificar (el interés, el abono o la cuota anotados).
/// </summary>
public sealed record PrestamoLeido
{
    public decimal? Capital { get; init; }
    public decimal? TasaMensual { get; init; }
    public int? Cuotas { get; init; }
    public MetodoAmortizacion? Metodo { get; init; }
    public Modalidad? Modalidad { get; init; }
    public DateOnly? FechaPrestamo { get; init; }
    public DateOnly? PrimerPago { get; init; }
    public int? CuotaInicioCapital { get; init; }
    public string? Garantia { get; init; }

    // --- Lo anotado en el papel, para cruzar con la cuenta ---
    public decimal? InteresAnotado { get; init; }
    public decimal? AbonoCapitalAnotado { get; init; }
    public decimal? CuotaAnotada { get; init; }

    /// <summary>Líneas que no se pudieron ubicar en un campo (pagos anotados, aclaraciones).</summary>
    public string? Notas { get; init; }

    /// <summary>
    /// El documento no traía ningún dato del préstamo (solo el cliente): la
    /// pantalla deja los campos libres para llenarlos (pedido 2026-09-14).
    /// </summary>
    public bool EstaVacio =>
        Capital is null && TasaMensual is null && Cuotas is null && Metodo is null &&
        FechaPrestamo is null && PrimerPago is null && string.IsNullOrWhiteSpace(Garantia);

    /// <summary>
    /// Avisos que el LECTOR ya sabe al leer: "separadores irregulares", "se
    /// asumió abierto a 12 cuotas", "la tasa se calculó". Se suman a los del
    /// validador.
    /// </summary>
    public IReadOnlyList<Hallazgo> AvisosDeLectura { get; init; } = [];
}

/// <summary>Un cliente con sus préstamos, listo para revisar en pantalla.</summary>
public sealed record FichaImportada(
    ClienteLeido Cliente,
    IReadOnlyList<PrestamoLeido> Prestamos,
    IReadOnlyList<Hallazgo> AvisosDelCliente);

/// <summary>Lo que salió de leer un documento.</summary>
/// <param name="DesdeOcr">
/// True si el texto salió de una foto. Todo número leído así queda marcado
/// para confirmar (regla del cliente: cero errores en números).
/// </param>
public sealed record ResultadoImportacion(
    TipoDocumentoImportado Tipo,
    IReadOnlyList<FichaImportada> Fichas,
    bool DesdeOcr,
    string NombreArchivo)
{
    /// <summary>
    /// Qué salió de comparar los dos lectores de texto de una foto ("coincidieron
    /// en 4 números"). Null si no hubo foto o si solo funcionó un lector.
    /// </summary>
    public string? AvisoLectura { get; init; }
}
