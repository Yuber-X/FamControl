using FAControl.Models;

namespace FAControl.Services.Importacion;

/// <summary>
/// Decide qué se le marca al usuario en cada campo antes de registrar.
///
///  - ⓘ gris (<see cref="NivelHallazgo.Falta"/>): falta un dato obligatorio.
///  - ⚠ amarillo (<see cref="NivelHallazgo.Advertencia"/>): hay un dato, pero no
///    cuadra o hay que confirmarlo.
///
/// CERO ERRORES EN NÚMEROS (pedido del cliente 2026-09-14). Tres candados:
///  1. Toda duda de lectura bloquea hasta que el usuario confirme el campo.
///  2. Todo número leído de una FOTO bloquea hasta confirmarlo, aunque se haya
///     leído "limpio": el OCR confunde 1 con 7 y 0 con 8 sin avisar (se probó con
///     las fotos reales del cliente el 2026-09-14).
///  3. Los números se cruzan entre sí: capital × tasa contra el interés anotado,
///     capital ÷ cuotas contra el abono, la cuota calculada contra la anotada.
///     Así se encontró en julio que el papel de un cliente decía 2% pero cobraba
///     un 4%.
///
/// Confirmar un campo apaga sus ⚠; nunca apaga un ⓘ: un campo vacío no se
/// confirma, se llena.
///
/// Lógica pura: la pantalla la vuelve a correr cada vez que el usuario escribe.
/// </summary>
public static class ValidadorImportacion
{
    public static IReadOnlyList<Hallazgo> ValidarCliente(ClienteLeido c, IEnumerable<Hallazgo> avisosDeLectura,
        bool desdeOcr, IReadOnlySet<string> confirmados)
    {
        var h = new List<Hallazgo>();

        Obligatorio(h, CamposImportacion.Nombre, c.Nombre, "Escribe el nombre del cliente.");
        Obligatorio(h, CamposImportacion.Apellido, c.Apellido,
            string.IsNullOrWhiteSpace(c.Nombre) ? "Escribe el apellido del cliente."
                : "El documento trae solo el nombre. Escribe el apellido: sale impreso en el pagaré.");
        Obligatorio(h, CamposImportacion.Cedula, c.Cedula, "Escribe la cédula del cliente.");

        if (!string.IsNullOrWhiteSpace(c.Cedula) && LectorValores.Cedula(c.Cedula) is { Duda: { } dc })
            h.Add(new(CamposImportacion.Cedula, NivelHallazgo.Advertencia, dc, true));
        if (!string.IsNullOrWhiteSpace(c.Telefono) && LectorValores.Telefono(c.Telefono) is { Duda: { } dt })
            h.Add(new(CamposImportacion.Telefono, NivelHallazgo.Advertencia, dt, true));

        // No bloquean: el cliente se puede registrar, pero el acta sale con huecos.
        if (string.IsNullOrWhiteSpace(c.Direccion))
            h.Add(new(CamposImportacion.Direccion, NivelHallazgo.Falta,
                "Falta la dirección. No es obligatoria para registrar, pero el pagaré notarial la pide.", false));
        if (string.IsNullOrWhiteSpace(c.Telefono))
            h.Add(new(CamposImportacion.Telefono, NivelHallazgo.Falta,
                "Falta el teléfono. No es obligatorio, pero sirve para cobrar.", false));

        h.AddRange(avisosDeLectura);
        if (desdeOcr)
            MarcarOcr(h, new Dictionary<string, bool>
            {
                [CamposImportacion.Cedula] = !string.IsNullOrWhiteSpace(c.Cedula),
                [CamposImportacion.Telefono] = !string.IsNullOrWhiteSpace(c.Telefono)
            });

        return Depurar(h, confirmados);
    }

    public static IReadOnlyList<Hallazgo> ValidarPrestamo(PrestamoLeido p, bool desdeOcr,
        IReadOnlySet<string> confirmados)
    {
        var h = new List<Hallazgo>();

        if (p.Capital is null)
            h.Add(new(CamposImportacion.Capital, NivelHallazgo.Falta, "Escribe el monto prestado.", true));
        else if (p.Capital <= 0)
            h.Add(new(CamposImportacion.Capital, NivelHallazgo.Advertencia, "El capital tiene que ser mayor que cero.", true));

        if (p.TasaMensual is null)
            h.Add(new(CamposImportacion.Tasa, NivelHallazgo.Falta, "Escribe la tasa de interés mensual.", true));
        else if (p.TasaMensual > 20)
            h.Add(new(CamposImportacion.Tasa, NivelHallazgo.Advertencia,
                $"Una tasa del {p.TasaMensual}% MENSUAL es muy alta. ¿No será anual?", true));

        if (p.Cuotas is null)
            h.Add(new(CamposImportacion.Cuotas, NivelHallazgo.Falta, "Escribe la cantidad de cuotas.", true));
        else if (p.Cuotas <= 0)
            h.Add(new(CamposImportacion.Cuotas, NivelHallazgo.Advertencia, "Las cuotas tienen que ser al menos 1.", true));

        if (p.Metodo is null)
            h.Add(new(CamposImportacion.Metodo, NivelHallazgo.Falta, "Elige el método de cálculo.", true));
        if (p.Modalidad is null)
            h.Add(new(CamposImportacion.Modalidad, NivelHallazgo.Falta, "Elige cada cuánto paga.", true));
        if (p.PrimerPago is null)
            h.Add(new(CamposImportacion.PrimerPago, NivelHallazgo.Falta, "Escribe la fecha del primer pago.", true));

        if (p.PrimerPago is { } primer && p.FechaPrestamo is { } fecha && primer < fecha)
            h.Add(new(CamposImportacion.PrimerPago, NivelHallazgo.Advertencia,
                $"El primer pago ({primer:dd/MM/yyyy}) es ANTES que el préstamo ({fecha:dd/MM/yyyy}).", true));

        if (p.Metodo.HasValue && p.Metodo.Value.UsaCuotaInicioCapital() && p.CuotaInicioCapital is { } inicio &&
            p.Cuotas is { } n && (inicio < 1 || inicio > n))
            h.Add(new(CamposImportacion.CuotaInicioCapital, NivelHallazgo.Advertencia,
                $"El capital tiene que empezar entre la cuota 1 y la {n}.", true));

        Cruzar(p, h);
        h.AddRange(p.AvisosDeLectura);

        if (desdeOcr)
            MarcarOcr(h, new Dictionary<string, bool>
            {
                [CamposImportacion.Capital] = p.Capital is not null,
                [CamposImportacion.Tasa] = p.TasaMensual is not null,
                [CamposImportacion.Cuotas] = p.Cuotas is not null,
                [CamposImportacion.FechaPrestamo] = p.FechaPrestamo is not null,
                [CamposImportacion.PrimerPago] = p.PrimerPago is not null,
                [CamposImportacion.CuotaInicioCapital] = p.CuotaInicioCapital is not null
            });

        return Depurar(h, confirmados);
    }

    /// <summary>
    /// Lo que el papel anotó contra lo que dan las cuentas. Tolerancia de un
    /// peso: los papeles redondean ("8,333" por 8,333.33).
    /// </summary>
    private static void Cruzar(PrestamoLeido p, List<Hallazgo> h)
    {
        if (p.Capital is not { } capital || p.TasaMensual is not { } tasa || capital <= 0)
            return;

        var interesCalculado = Math.Round(capital * tasa / 100m, 2, MidpointRounding.AwayFromZero);
        if (p.InteresAnotado is { } interes && interes > 0 && Math.Abs(interes - interesCalculado) > 1m)
        {
            var tasaQueCuadra = Math.Round(interes / capital * 100m, 4, MidpointRounding.AwayFromZero);
            var capitalQueCuadra = Math.Round(interes / (tasa / 100m), 2, MidpointRounding.AwayFromZero);
            var mensaje =
                $"El documento anota {interes:N2} de interés, pero el {tasa:0.##}% de {capital:N2} es " +
                $"{interesCalculado:N2}. Cuadraría con una tasa de {tasaQueCuadra:0.##}% o con un capital de " +
                $"{capitalQueCuadra:N2}.";
            h.Add(new(CamposImportacion.Tasa, NivelHallazgo.Advertencia, mensaje, true));
            h.Add(new(CamposImportacion.Capital, NivelHallazgo.Advertencia, mensaje, true));
        }

        if (p.Metodo == MetodoAmortizacion.CuotaFija && p.Cuotas is { } n && n > 0 &&
            p.AbonoCapitalAnotado is { } abono && abono > 0)
        {
            var abonoCalculado = Math.Round(capital / n, 2, MidpointRounding.AwayFromZero);
            if (Math.Abs(abono - abonoCalculado) > 1m)
                h.Add(new(CamposImportacion.Cuotas, NivelHallazgo.Advertencia,
                    $"El documento anota {abono:N2} de abono a capital, pero {capital:N2} en {n} cuotas da " +
                    $"{abonoCalculado:N2}. Revisa las cuotas o el capital.", true));
        }

        if (p.CuotaAnotada is { } cuota && cuota > 0 && p.Cuotas is { } plazo && plazo > 0 &&
            p.Metodo is { } metodo && p.Modalidad is { } modalidad)
        {
            decimal calculada;
            try
            {
                calculada = new AmortizacionService().Calcular(new ParametrosAmortizacion(
                    capital, tasa, plazo, modalidad, metodo, new DateOnly(2000, 1, 1), p.CuotaInicioCapital))[0].MontoTotal;
            }
            catch (ArgumentException)
            {
                return;
            }
            // En el abierto la "cuota" anotada es solo el interés: ya se cruzó arriba.
            if (metodo != MetodoAmortizacion.SoloInteres && Math.Abs(calculada - cuota) > ToleranciaCuota)
                h.Add(new(CamposImportacion.Metodo, NivelHallazgo.Advertencia,
                    $"Con estos datos la primera cuota da {calculada:N2}, pero el documento dice {cuota:N2}. " +
                    "Revisa el capital, la tasa, las cuotas y el método.", true));
        }
    }

    /// <summary>
    /// Un peso: los papeles redondean la cuota a unidades. Hasta el 2026-09-14
    /// era el 0.1% de la cuota, más de 10 pesos en una de 10 mil: una tasa mal
    /// escrita (1.6% en vez de 1.599%) pasaba sin aviso.
    /// </summary>
    internal const decimal ToleranciaCuota = 1m;

    private static void MarcarOcr(List<Hallazgo> h, Dictionary<string, bool> camposConValor)
    {
        foreach (var (campo, tieneValor) in camposConValor)
            if (tieneValor)
                h.Add(AvisoDeFoto(campo));
    }

    /// <summary>
    /// El aviso de un número leído de una foto. Público para la pantalla, que al
    /// completar con un segundo archivo sabe CAMPO POR CAMPO cuál salió de una
    /// foto y cuál no.
    /// </summary>
    public static Hallazgo AvisoDeFoto(string campo) =>
        new(campo, NivelHallazgo.Advertencia,
            "Leído de una foto: el reconocimiento de texto puede confundir números. " +
            "Compáralo con el papel y confírmalo.", true);

    private static void Obligatorio(List<Hallazgo> h, string campo, string? valor, string mensaje)
    {
        if (string.IsNullOrWhiteSpace(valor))
            h.Add(new(campo, NivelHallazgo.Falta, mensaje, true));
    }

    /// <summary>
    /// Confirmar un campo apaga sus ⚠ (nunca sus ⓘ). Un campo vacío puede
    /// tener los dos a la vez: el ⓘ pide llenarlo y el ⚠ dice qué traía el
    /// documento ("a redicto" no es un método de la lista), que es la pista
    /// para llenarlo bien.
    /// </summary>
    private static IReadOnlyList<Hallazgo> Depurar(List<Hallazgo> h, IReadOnlySet<string> confirmados)
    {
        return [.. h
            .Where(x => x.Nivel == NivelHallazgo.Falta || !confirmados.Contains(x.Campo))
            .GroupBy(x => (x.Campo, x.Nivel, x.Mensaje))
            .Select(g => g.First())];
    }

    /// <summary>¿Se puede registrar? Ningún hallazgo que bloquee.</summary>
    public static bool SePuedeRegistrar(IEnumerable<Hallazgo> hallazgos) => !hallazgos.Any(x => x.Bloquea);
}
