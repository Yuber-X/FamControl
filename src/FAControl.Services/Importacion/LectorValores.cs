using System.Globalization;
using System.Text.RegularExpressions;

namespace FAControl.Services.Importacion;

/// <summary>Un valor leído, y por qué hay que mirarlo (null = se leyó limpio).</summary>
public readonly record struct Lectura<T>(T Valor, string? Duda) where T : struct;

/// <summary>
/// Convierte el texto del papel en números y fechas.
///
/// REGLA: nunca se "arregla" un número en silencio. Si el texto es ambiguo, se
/// devuelve la lectura más defendible CON la duda escrita, para que la pantalla
/// ponga el ⚠ y el usuario confirme. Son préstamos: un cero de más es deuda falsa.
///
/// Los casos de acá salen de los papeles reales del cliente (cartera del
/// 29-07-2026, pagaré, acta notarial): "RD$ 1,00,000.00", "16,5000",
/// "(18,117,00)", "RD 1,800", "$R.D 350000.00", "3% mensual", "(05%)",
/// "2 de junio de 2026", "25 de mayo  2026", "7/7/26", "05-08-2025",
/// "Tres (3) del mes de Mayo del año 2026".
/// </summary>
public static partial class LectorValores
{
    private static readonly CultureInfo Invariante = CultureInfo.InvariantCulture;

    // ------------------------------------------------------------------
    // Montos
    // ------------------------------------------------------------------

    [GeneratedRegex(@"\d[\d.,\s]*\d|\d")]
    private static partial Regex RegexCifra();

    /// <summary>
    /// El primer monto que aparezca en el texto. Null si no hay ninguna cifra.
    /// </summary>
    public static Lectura<decimal>? Monto(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
            return null;

        var m = RegexCifra().Match(texto);
        if (!m.Success)
            return null;

        // Los espacios dentro de la cifra: "2,461 ,935.8" (OCR) o "RD$ 5,000".
        var crudo = m.Value.Replace(" ", string.Empty);
        return InterpretarCifra(crudo);
    }

    /// <summary>
    /// Decide qué es separador de miles y qué es decimal.
    ///
    ///  - "150,000.00" / "150000.00" / "150,000"  → limpio
    ///  - "18,117,00"  → la última coma con DOS dígitos es decimal → 18,117.00 (duda)
    ///  - "1,00,000.00", "16,5000", "10,0000" → grupos que no son de 3 → duda
    ///  - "1.500"      → punto seguido de 3 dígitos: miles al estilo europeo (duda)
    /// </summary>
    internal static Lectura<decimal>? InterpretarCifra(string crudo)
    {
        crudo = crudo.Trim('.', ',');
        if (crudo.Length == 0)
            return null;

        var ultimoPunto = crudo.LastIndexOf('.');
        var ultimaComa = crudo.LastIndexOf(',');

        string entera, decimales = string.Empty;
        string? duda = null;

        if (ultimoPunto > ultimaComa)
        {
            if (crudo.Count(c => c == '.') > 1 && !crudo.Contains(','))
            {
                // "1.500.000": varios puntos solo pueden ser separadores de miles
                entera = crudo.Replace(".", string.Empty);
                duda = $"\"{crudo}\" usa puntos como separador de miles; se leyó " +
                       $"{decimal.Parse(entera, Invariante):N2}.";
            }
            else
            {
                // Un punto al final es el decimal ("150,000.00", "1.5")
                entera = crudo[..ultimoPunto];
                decimales = crudo[(ultimoPunto + 1)..];
            }
        }
        else if (ultimaComa > ultimoPunto)
        {
            var cola = crudo[(ultimaComa + 1)..];
            var cabeza = crudo[..ultimaComa];
            if (cola.Length == 2 && cabeza.Contains(','))
            {
                // "18,117,00": la última coma es la decimal
                entera = cabeza;
                decimales = cola;
                duda = $"\"{crudo}\" tiene una coma donde va el punto decimal; se leyó " +
                       $"{decimal.Parse(cabeza.Replace(",", string.Empty) + "." + cola, Invariante):N2}.";
            }
            else
            {
                entera = crudo;
            }
        }
        else
        {
            entera = crudo;
        }

        // Grupos de miles: todos menos el primero tienen que ser de 3 dígitos.
        var grupos = entera.Split(',');
        if (grupos.Length > 1 && (grupos.Skip(1).Any(g => g.Length != 3) || grupos[0].Length is 0 or > 3))
        {
            var leido = entera.Replace(",", string.Empty);
            duda ??= $"\"{crudo}\" tiene los separadores de miles mal puestos; se leyó " +
                     $"{decimal.Parse(leido + (decimales.Length > 0 ? "." + decimales : string.Empty), Invariante):N2}. " +
                     "Confirma la cantidad de ceros.";
        }

        entera = entera.Replace(",", string.Empty).Replace(".", string.Empty);
        if (entera.Length == 0 || !entera.All(char.IsAsciiDigit) || !decimales.All(char.IsAsciiDigit))
            return null;

        var texto = decimales.Length > 0 ? $"{entera}.{decimales}" : entera;
        if (!decimal.TryParse(texto, NumberStyles.Number, Invariante, out var valor))
            return null;

        if (decimales.Length > 2)
            duda ??= $"\"{crudo}\" tiene más de dos decimales; se redondeó a {Math.Round(valor, 2, MidpointRounding.AwayFromZero):N2}.";

        return new Lectura<decimal>(Math.Round(valor, 2, MidpointRounding.AwayFromZero), duda);
    }

    // ------------------------------------------------------------------
    // Porcentaje, enteros
    // ------------------------------------------------------------------

    [GeneratedRegex(@"(\d+(?:[.,]\d+)?)\s*%")]
    private static partial Regex RegexPorcentaje();

    /// <summary>"3% mensual", "(05%)", "1.5 %", "2,5%" → 3, 5, 1.5, 2.5.</summary>
    public static Lectura<decimal>? Porcentaje(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
            return null;
        var m = RegexPorcentaje().Match(texto);
        if (!m.Success)
            return null;

        var crudo = m.Groups[1].Value;
        var duda = crudo.Contains(',') ? $"\"{crudo}%\" usa coma decimal; se leyó {crudo.Replace(',', '.')}%." : null;
        if (!decimal.TryParse(crudo.Replace(',', '.'), NumberStyles.Number, Invariante, out var valor))
            return null;

        if (texto.Contains("anual", StringComparison.OrdinalIgnoreCase))
            duda = $"El papel dice {valor}% ANUAL. FAControl trabaja con tasa MENSUAL: confirma la tasa.";
        return new Lectura<decimal>(valor, duda);
    }

    [GeneratedRegex(@"\d+")]
    private static partial Regex RegexEntero();

    /// <summary>El primer número entero del texto.</summary>
    public static int? Entero(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
            return null;
        var m = RegexEntero().Match(texto);
        return m.Success && int.TryParse(m.Value, NumberStyles.None, Invariante, out var n) ? n : null;
    }

    // ------------------------------------------------------------------
    // Fechas
    // ------------------------------------------------------------------

    private static readonly Dictionary<string, int> Meses = new(StringComparer.OrdinalIgnoreCase)
    {
        ["enero"] = 1, ["febrero"] = 2, ["marzo"] = 3, ["abril"] = 4, ["mayo"] = 5, ["junio"] = 6,
        ["julio"] = 7, ["agosto"] = 8, ["septiembre"] = 9, ["setiembre"] = 9, ["octubre"] = 10,
        ["noviembre"] = 11, ["diciembre"] = 12
    };

    [GeneratedRegex(@"(\d{1,2})\s*\)?\s*(?:de\s+|del\s+mes\s+de\s+)?(enero|febrero|marzo|abril|mayo|junio|julio|agosto|septiembre|setiembre|octubre|noviembre|diciembre)(?:\s+(?:de(?:l\s+año)?\s+)?(?:[A-Za-zÁÉÍÓÚáéíóú\s]+\()?(\d{4}|\d{2}(?![\d.,])))?",
        RegexOptions.IgnoreCase)]
    private static partial Regex RegexFechaLarga();

    [GeneratedRegex(@"\b(\d{1,2})[/\-.](\d{1,2})[/\-.](\d{2,4})\b")]
    private static partial Regex RegexFechaCorta();

    /// <summary>
    /// "2 de junio de 2026", "25 de mayo  2026", "16 Abril 2026", "7/7/26",
    /// "05-08-2025", "Tres (3) del mes de Mayo del año 2026".
    /// </summary>
    /// <param name="anioSiFalta">Año a usar cuando el papel no lo dice ("24 febrero").</param>
    public static Lectura<DateOnly>? Fecha(string? texto, int? anioSiFalta = null)
    {
        if (string.IsNullOrWhiteSpace(texto))
            return null;

        var larga = RegexFechaLarga().Match(texto);
        if (larga.Success)
        {
            var dia = int.Parse(larga.Groups[1].Value, Invariante);
            var mes = Meses[larga.Groups[2].Value];
            string? duda = null;
            int anio;
            if (larga.Groups[3].Success)
                anio = AnioCompleto(int.Parse(larga.Groups[3].Value, Invariante));
            else if (anioSiFalta is { } a)
            {
                anio = a;
                duda = $"\"{larga.Value.Trim()}\" no dice el año; se asumió {a}.";
            }
            else
                return null;

            return Armar(dia, mes, anio, larga.Value, duda);
        }

        var corta = RegexFechaCorta().Match(texto);
        if (corta.Success)
        {
            var dia = int.Parse(corta.Groups[1].Value, Invariante);
            var mes = int.Parse(corta.Groups[2].Value, Invariante);
            var anio = AnioCompleto(int.Parse(corta.Groups[3].Value, Invariante));
            // En RD la fecha corta es día/mes. Si el "mes" pasa de 12 no hay duda
            // de que vino al revés; se avisa en vez de adivinar en silencio.
            if (mes > 12 && dia <= 12)
                return Armar(mes, dia, anio, corta.Value,
                    $"\"{corta.Value}\" parece mes/día; se leyó como {mes}/{dia}/{anio}.");
            return Armar(dia, mes, anio, corta.Value, null);
        }

        return null;
    }

    private static Lectura<DateOnly>? Armar(int dia, int mes, int anio, string original, string? duda)
    {
        if (mes is < 1 or > 12 || anio is < 1990 or > 2100)
            return null;
        var diasDelMes = DateTime.DaysInMonth(anio, mes);
        if (dia < 1 || dia > diasDelMes)
            return null;
        return new Lectura<DateOnly>(new DateOnly(anio, mes, dia), duda);
    }

    private static int AnioCompleto(int anio) => anio < 100 ? 2000 + anio : anio;

    // "1 primero de cada mes": admite una o dos palabras entre el número y "cada mes"
    [GeneratedRegex(@"(\d{1,2})\b[^\d\r\n]{0,20}?cada\s+mes", RegexOptions.IgnoreCase)]
    private static partial Regex RegexDiaDePago();

    /// <summary>"18 de cada mes", "Pagara los dias 30 de cada mes" → 18, 30.</summary>
    public static int? DiaDePago(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
            return null;
        var m = RegexDiaDePago().Match(texto);
        return m.Success ? int.Parse(m.Groups[1].Value, Invariante) : null;
    }

    /// <summary>
    /// La primera fecha con ese día del mes DESPUÉS de <paramref name="desde"/>.
    /// Un día 30 en febrero cae el último día del mes.
    /// </summary>
    public static DateOnly ProximoDia(DateOnly desde, int dia)
    {
        var candidato = desde.AddMonths(1);
        var d = Math.Min(dia, DateTime.DaysInMonth(candidato.Year, candidato.Month));
        var fecha = new DateOnly(candidato.Year, candidato.Month, d);
        // "paga los días 30" y el préstamo es del 3: el primer 30 es ESTE mes.
        var esteMes = new DateOnly(desde.Year, desde.Month,
            Math.Min(dia, DateTime.DaysInMonth(desde.Year, desde.Month)));
        return esteMes > desde && (esteMes.DayNumber - desde.DayNumber) >= 20 ? esteMes : fecha;
    }

    // ------------------------------------------------------------------
    // Cédula y teléfono
    // ------------------------------------------------------------------

    [GeneratedRegex(@"\d{3}\s*-?\s*\d{7}\s*-?\s*\d")]
    private static partial Regex RegexCedula();

    /// <summary>
    /// Cédula dominicana en el formato 000-0000000-0. Si el dígito verificador no
    /// cuadra, se devuelve igual con la duda: puede ser una cédula vieja o un
    /// dígito mal copiado, y eso lo decide una persona.
    /// </summary>
    public static (string Valor, string? Duda)? Cedula(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
            return null;

        var m = RegexCedula().Match(texto);
        string digitos;
        if (m.Success)
            digitos = new string(m.Value.Where(char.IsAsciiDigit).ToArray());
        else
        {
            var soloDigitos = new string(texto.Where(char.IsAsciiDigit).ToArray());
            if (soloDigitos.Length == 0)
                return null;
            return (texto.Trim(), $"\"{texto.Trim()}\" no tiene los 11 dígitos de una cédula dominicana.");
        }

        var formateada = $"{digitos[..3]}-{digitos[3..10]}-{digitos[10..]}";
        return DigitoVerificadorValido(digitos)
            ? (formateada, null)
            : (formateada, $"El último dígito de {formateada} no cuadra con el resto (dígito verificador). " +
                           "Compárala con la cédula física.");
    }

    /// <summary>Algoritmo de Luhn sobre los 11 dígitos, como valida la JCE.</summary>
    internal static bool DigitoVerificadorValido(string once)
    {
        if (once.Length != 11 || !once.All(char.IsAsciiDigit))
            return false;
        var suma = 0;
        for (var i = 0; i < 10; i++)
        {
            var d = once[i] - '0';
            var p = d * (i % 2 == 0 ? 1 : 2);
            suma += p > 9 ? p - 9 : p;
        }
        var verificador = (10 - suma % 10) % 10;
        return verificador == once[10] - '0';
    }

    private static readonly string[] CodigosRd = ["809", "829", "849"];

    /// <summary>
    /// Teléfono dominicano 809/829/849-000-0000. Otro largo u otro código se
    /// devuelve tal cual con la duda ("1649-342-6206" del papel real).
    /// </summary>
    public static (string Valor, string? Duda)? Telefono(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
            return null;
        var digitos = new string(texto.Where(char.IsAsciiDigit).ToArray());
        if (digitos.Length == 0)
            return null;
        if (digitos.Length == 11 && digitos[0] == '1')
            digitos = digitos[1..];   // +1 809...: el 1 del país es válido

        if (digitos.Length == 10 && CodigosRd.Contains(digitos[..3]))
            return ($"{digitos[..3]}-{digitos[3..6]}-{digitos[6..]}", null);

        return (texto.Trim(), $"\"{texto.Trim()}\" no es un teléfono dominicano de 10 dígitos (809, 829 u 849).");
    }
}
