using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using FAControl.Models;

namespace FAControl.Services.Importacion;

/// <summary>El texto no se parece a ningún documento que FAControl sepa leer.</summary>
public sealed class DocumentoNoReconocidoException(string mensaje) : Exception(mensaje);

/// <summary>
/// Convierte el TEXTO de un documento (ya extraído de un PDF, un Word, un Excel
/// o una foto) en clientes y préstamos para revisar.
///
/// Reconoce los cuatro papeles con los que de verdad trabaja el cliente (carpeta
/// Active\FamControl\Old): la cartera en fichas, el pagaré notarial, el pagaré
/// simple y la tabla de amortización.
///
/// No valida: lee. Las dudas de lectura ("separadores raros", "se asumió el
/// año") viajan como <see cref="PrestamoLeido.AvisosDeLectura"/>; lo que no
/// cuadra entre números lo decide <see cref="ValidadorImportacion"/>.
/// </summary>
public static partial class LectorDocumentos
{
    /// <summary>Plazo con el que se proyecta un préstamo abierto: uno solo para todo el sistema.</summary>
    public const int PlazoAbiertoPorDefecto = AmortizacionService.PlazoAbiertoPorDefecto;

    public static ResultadoImportacion Leer(string texto, bool desdeOcr, string nombreArchivo)
    {
        var limpio = Normalizar(texto);
        var correccionesOcr = new List<string>();
        if (desdeOcr)
            limpio = CorregirOcr(limpio, correccionesOcr);
        var resultado = LeerNormalizado(limpio, desdeOcr, nombreArchivo);
        return correccionesOcr.Count == 0 ? resultado : ConCorrecciones(resultado, correccionesOcr);
    }

    private static ResultadoImportacion LeerNormalizado(string limpio, bool desdeOcr, string nombreArchivo)
    {
        if (limpio.Trim().Length < 20)
            throw new DocumentoNoReconocidoException(
                "El documento no tiene texto que se pueda leer. Si es un PDF escaneado o una " +
                "imagen, usa el botón de Foto para leerlo con reconocimiento de texto.");

        var sinAcentos = QuitarAcentos(limpio);

        if (RegexCompareciente().IsMatch(sinAcentos) && sinAcentos.Contains("adeuda", StringComparison.OrdinalIgnoreCase))
            return new(TipoDocumentoImportado.PagareNotarial, [LeerNotarial(limpio)], desdeOcr, nombreArchivo);

        if (RegexDeboPagar().IsMatch(sinAcentos))
            return new(TipoDocumentoImportado.Pagare, [LeerPagare(limpio)], desdeOcr, nombreArchivo);

        var fichas = LeerFichas(limpio);
        if (fichas.Count > 0)
            return new(TipoDocumentoImportado.FichasDeClientes, fichas, desdeOcr, nombreArchivo);

        if (RegexMontoDelPrestamo().IsMatch(sinAcentos))
            return new(TipoDocumentoImportado.TablaAmortizacion, [LeerTabla(limpio)], desdeOcr, nombreArchivo);

        throw new DocumentoNoReconocidoException(
            "No se encontró ningún préstamo ni datos de un cliente en el documento. FAControl reconoce: " +
            "fichas de clientes (Nombre, Cédula, Capital, Porcentaje, Cuotas…), datos de un cliente solo " +
            "(Nombre, Cédula, Dirección…), pagarés, pagarés notariales y tablas de amortización. Si el " +
            "documento es otro, usa la plantilla de Excel.");
    }

    // ==================================================================
    // Fichas: "Nombre / Cédula / Residencia / Capital / Porcentaje…"
    // ==================================================================

    private enum Etiqueta
    {
        Nombre, Cedula, Direccion, Telefono, Email, Capital, Tasa, FechaPrestamo, FechaPago, Cuotas,
        Interes, Abono, Total, PrimerPago, MontoPrimerPago, Garantia, Tipo
    }

    /// <summary>
    /// Etiquetas y sus variantes, de la más larga a la más corta: "Monto del
    /// primer pago" tiene que ganarle a "Primer pago", y "Abono a capital" a
    /// "Capital". Sin acentos y en minúscula (se compara contra el texto igual).
    /// </summary>
    private static readonly (string Texto, Etiqueta Etiqueta)[] Etiquetas =
    [
        ("monto del primer pago", Etiqueta.MontoPrimerPago),
        ("fecha del prestamo", Etiqueta.FechaPrestamo),
        ("tipos de prestamos", Etiqueta.Tipo),
        ("tipos de prestamo", Etiqueta.Tipo),
        ("tipo de prestamos", Etiqueta.Tipo),
        ("tipo de prestamo", Etiqueta.Tipo),
        ("capital prestado", Etiqueta.Capital),
        ("abono a capital", Etiqueta.Abono),
        ("total a pagar", Etiqueta.Total),
        ("fecha de pago", Etiqueta.FechaPago),
        ("primer pago", Etiqueta.PrimerPago),
        ("residencia", Etiqueta.Direccion),
        ("direccion", Etiqueta.Direccion),
        ("domicilio", Etiqueta.Direccion),
        ("porcentaje", Etiqueta.Tasa),
        ("garantia", Etiqueta.Garantia),
        ("telefono", Etiqueta.Telefono),
        ("celular", Etiqueta.Telefono),
        ("interes", Etiqueta.Interes),
        ("capital", Etiqueta.Capital),
        ("cedula", Etiqueta.Cedula),
        ("correo", Etiqueta.Email),
        ("cuotas", Etiqueta.Cuotas),
        ("nombre", Etiqueta.Nombre),
        ("email", Etiqueta.Email),
        ("tasa", Etiqueta.Tasa),
    ];

    private static List<FichaImportada> LeerFichas(string texto)
    {
        var lineas = texto.Split('\n');
        var bloques = new List<List<(Etiqueta Etiqueta, string Valor, List<string> Extra)>>();
        List<(Etiqueta Etiqueta, string Valor, List<string> Extra)>? actual = null;

        foreach (var linea in lineas)
        {
            if (string.IsNullOrWhiteSpace(linea))
                continue;

            var (etiqueta, valor) = SepararEtiqueta(linea);
            if (etiqueta == Etiqueta.Nombre)
            {
                actual = [];
                bloques.Add(actual);
            }

            if (actual is null)
                continue;   // lo que viene antes del primer "Nombre" es encabezado

            if (etiqueta is { } e)
                actual.Add((e, valor, []));
            else if (actual.Count > 0)
                actual[^1].Extra.Add(linea.Trim());   // continuación del campo anterior
        }

        // Un bloque vale si trae un préstamo (capital) o, aunque no lo traiga, un
        // cliente identificable: cédula, o nombre con dirección o teléfono.
        // Pedido 2026-09-14: un documento con SOLO los datos del cliente llena
        // el cliente y deja el préstamo libre. Un "Nombre" suelto en un
        // encabezado no alcanza.
        return [.. bloques
            .Where(b => b.Any(c => c.Etiqueta == Etiqueta.Capital) || EsClienteIdentificable(b))
            .Select(ArmarFicha)];
    }

    private static bool EsClienteIdentificable(List<(Etiqueta Etiqueta, string Valor, List<string> Extra)> bloque)
    {
        bool Tiene(Etiqueta e) => bloque.Any(c => c.Etiqueta == e && !string.IsNullOrWhiteSpace(c.Valor));
        return (Tiene(Etiqueta.Cedula) && LectorValores.Cedula(bloque.First(c => c.Etiqueta == Etiqueta.Cedula).Valor) is not null)
               || (Tiene(Etiqueta.Nombre) && (Tiene(Etiqueta.Direccion) || Tiene(Etiqueta.Telefono)));
    }

    private static (Etiqueta? Etiqueta, string Valor) SepararEtiqueta(string linea)
    {
        var recortada = linea.TrimStart();
        var comparable = QuitarAcentos(recortada).ToLowerInvariant();
        foreach (var (textoEtiqueta, etiqueta) in Etiquetas)
        {
            if (!comparable.StartsWith(textoEtiqueta, StringComparison.Ordinal))
                continue;
            // "Capital" no puede ser el principio de "Capitalizable": después de la
            // etiqueta viene un separador, un número o nada.
            var resto = recortada[textoEtiqueta.Length..];
            if (resto.Length > 0 && char.IsLetter(resto[0]))
                continue;
            return (etiqueta, resto.TrimStart(':', ' ', '\t').Trim());
        }
        return (null, linea.Trim());
    }

    private static FichaImportada ArmarFicha(List<(Etiqueta Etiqueta, string Valor, List<string> Extra)> campos)
    {
        string? Valor(Etiqueta e) => campos.FirstOrDefault(c => c.Etiqueta == e).Valor is { Length: > 0 } v ? v : null;
        List<string> Extra(Etiqueta e) => campos.FirstOrDefault(c => c.Etiqueta == e).Extra ?? [];

        var avisosCliente = new List<Hallazgo>();
        var avisos = new List<Hallazgo>();
        var notas = new List<string>();

        // ---------- Cliente ----------
        var (nombre, apellido, dudaNombre) = PartirNombre(Valor(Etiqueta.Nombre));
        if (dudaNombre is not null)
            avisosCliente.Add(new(CamposImportacion.Apellido, NivelHallazgo.Advertencia, dudaNombre, true));

        string? cedula = null, observaciones = null;
        if (Valor(Etiqueta.Cedula) is { } textoCedula)
        {
            var parentesis = RegexParentesis().Match(textoCedula);
            if (parentesis.Success)
                observaciones = parentesis.Groups[1].Value.Trim();
            var c = LectorValores.Cedula(RegexParentesis().Replace(textoCedula, string.Empty));
            if (c is { } lc)
            {
                cedula = lc.Valor;
                if (lc.Duda is { } d)
                    avisosCliente.Add(new(CamposImportacion.Cedula, NivelHallazgo.Advertencia, d, true));
            }
        }

        string? telefono = null;
        if (LectorValores.Telefono(Valor(Etiqueta.Telefono)) is { } lt)
        {
            telefono = lt.Valor;
            if (lt.Duda is { } d)
                avisosCliente.Add(new(CamposImportacion.Telefono, NivelHallazgo.Advertencia, d, true));
        }

        var cliente = new ClienteLeido
        {
            Nombre = nombre,
            Apellido = apellido,
            Cedula = cedula,
            Telefono = telefono,
            Direccion = Valor(Etiqueta.Direccion),
            Email = Valor(Etiqueta.Email),
            Observaciones = observaciones
        };

        // ---------- Préstamo ----------
        var capital = LeerMonto(Valor(Etiqueta.Capital), CamposImportacion.Capital, avisos);
        var tasa = LeerPorcentaje(Valor(Etiqueta.Tasa), CamposImportacion.Tasa, avisos);

        var fecha = LeerFecha(Valor(Etiqueta.FechaPrestamo), null, CamposImportacion.FechaPrestamo, avisos);

        var textoCuotas = Valor(Etiqueta.Cuotas);
        var textoTipo = QuitarAcentos(Valor(Etiqueta.Tipo) ?? string.Empty).ToLowerInvariant();
        var abierto = (textoCuotas?.Contains("abierto", StringComparison.OrdinalIgnoreCase) ?? false)
                      || textoTipo.Contains("abierto");

        int? cuotas;
        MetodoAmortizacion? metodo;
        if (abierto)
        {
            metodo = MetodoAmortizacion.SoloInteres;
            cuotas = LectorValores.Entero(textoCuotas) ?? PlazoAbiertoPorDefecto;
            if (LectorValores.Entero(textoCuotas) is null)
                avisos.Add(new(CamposImportacion.Cuotas, NivelHallazgo.Advertencia,
                    $"Préstamo abierto: el papel no da cuotas. Se proyecta a {PlazoAbiertoPorDefecto}; " +
                    "el cliente sigue pagando solo el interés hasta saldar.", true));
            if (textoTipo.Contains("amortiz") || textoTipo.Contains("redito") || textoTipo.Contains("redicto"))
                avisos.Add(new(CamposImportacion.Metodo, NivelHallazgo.Advertencia,
                    $"El papel dice \"{Valor(Etiqueta.Tipo)}\" pero las cuotas son abiertas. Se tomó " +
                    "como préstamo abierto (solo interés); confirma el método.", true));
        }
        else
        {
            cuotas = LectorValores.Entero(textoCuotas);
            metodo = textoTipo switch
            {
                var t when t.Contains("redito") || t.Contains("redicto") || t.Contains("credito") =>
                    MetodoAmortizacion.CuotaFija,
                var t when t.Contains("frances") || t.Contains("amortiz") => MetodoAmortizacion.Frances,
                _ => null
            };
            if (metodo is null && textoTipo.Length > 0)
                avisos.Add(new(CamposImportacion.Metodo, NivelHallazgo.Advertencia,
                    $"No se reconoce el tipo \"{Valor(Etiqueta.Tipo)}\". Elige el método.", true));
        }

        // Día de pago y primer pago
        var dia = LectorValores.DiaDePago(Valor(Etiqueta.FechaPago));
        var primer = LeerFecha(Valor(Etiqueta.PrimerPago), fecha?.Year, CamposImportacion.PrimerPago, avisos);
        if (primer is null && fecha is { } f && dia is { } d2)
        {
            primer = LectorValores.ProximoDia(f, d2);
            avisos.Add(new(CamposImportacion.PrimerPago, NivelHallazgo.Advertencia,
                $"El papel no da la fecha del primer pago. Se calculó el {primer:dd/MM/yyyy} porque " +
                $"paga el día {d2} de cada mes.", true));
        }
        else if (primer is { } p && dia is { } d3 && p.Day != d3 && Math.Abs(p.Day - d3) > 3)
        {
            avisos.Add(new(CamposImportacion.PrimerPago, NivelHallazgo.Advertencia,
                $"El papel dice que paga el día {d3} de cada mes, pero el primer pago es el día {p.Day}.", true));
        }

        // Lo que se anota para verificar
        var interes = LectorValores.Monto(Valor(Etiqueta.Interes))?.Valor;
        var abono = LectorValores.Monto(Valor(Etiqueta.Abono))?.Valor;
        var total = LectorValores.Monto(Valor(Etiqueta.Total))?.Valor;

        // Lo que no tiene campo va a las notas del préstamo, tal cual
        if (Extra(Etiqueta.Interes) is { Count: > 0 } ei)
            notas.Add($"Interés: {Valor(Etiqueta.Interes)} {string.Join(" ", ei)}");
        if (Valor(Etiqueta.Interes) is { } vi && RegexLetras().IsMatch(QuitarCifras(vi)))
            notas.Add($"Interés anotado: {vi}");
        var pagos = Extra(Etiqueta.PrimerPago).Concat(Extra(Etiqueta.Total)).Concat(Extra(Etiqueta.Abono)).ToList();
        if (Valor(Etiqueta.PrimerPago) is { } vp || pagos.Count > 0)
            notas.Add("Pagos anotados en el papel (NO se registraron): " +
                      string.Join(" · ", new[] { Valor(Etiqueta.PrimerPago) }.Concat(pagos).Where(x => !string.IsNullOrWhiteSpace(x))));
        if (Valor(Etiqueta.MontoPrimerPago) is { } mp && LectorValores.Monto(mp) is not null)
            notas.Add($"Monto del primer pago anotado: {mp}");
        if (Valor(Etiqueta.FechaPago) is { } fp)
            notas.Add($"Fecha de pago según el papel: {fp}");
        if (observaciones is not null)
            notas.Add($"Observación del papel: {observaciones}");

        var prestamo = new PrestamoLeido
        {
            Capital = capital,
            TasaMensual = tasa,
            Cuotas = cuotas,
            Metodo = metodo,
            // Mensual es la de casi toda la cartera; si el papel no traía
            // préstamo, igual se deja propuesta para no pedir un campo más.
            Modalidad = Modalidad.Mensual,
            FechaPrestamo = fecha,
            PrimerPago = primer,
            Garantia = Valor(Etiqueta.Garantia),
            InteresAnotado = interes,
            AbonoCapitalAnotado = metodo == MetodoAmortizacion.SoloInteres ? null : abono,
            CuotaAnotada = total,
            Notas = notas.Count > 0 ? string.Join(Environment.NewLine, notas) : null,
            AvisosDeLectura = avisos
        };

        return new FichaImportada(cliente, [prestamo], avisosCliente);
    }

    // ==================================================================
    // Pagaré notarial
    // ==================================================================

    private static FichaImportada LeerNotarial(string texto)
    {
        var plano = Regex.Replace(texto, @"\s+", " ");
        var sin = QuitarAcentos(plano);
        var avisos = new List<Hallazgo>();
        var avisosCliente = new List<Hallazgo>();

        // --- El deudor: "compareció libre y voluntariamente, el señor X, ... quien me manifestó"
        ClienteLeido cliente = new();
        var comp = RegexDeudorNotarial().Match(sin);
        if (comp.Success)
        {
            var inicio = comp.Groups["nombre"].Index;
            var nombreOriginal = plano.Substring(inicio, comp.Groups["nombre"].Length);
            var descripcion = plano.Substring(comp.Groups["resto"].Index, comp.Groups["resto"].Length);
            var (nombre, apellido, duda) = PartirNombre(nombreOriginal);
            if (duda is not null)
                avisosCliente.Add(new(CamposImportacion.Apellido, NivelHallazgo.Advertencia, duda, true));

            string? cedula = null;
            if (LectorValores.Cedula(descripcion) is { } lc)
            {
                cedula = lc.Valor;
                if (lc.Duda is { } d)
                    avisosCliente.Add(new(CamposImportacion.Cedula, NivelHallazgo.Advertencia, d, true));
            }

            var dom = RegexDomicilio().Match(descripcion);
            cliente = new ClienteLeido
            {
                Nombre = nombre,
                Apellido = apellido,
                Cedula = cedula,
                Direccion = dom.Success ? dom.Groups[1].Value.Trim().TrimEnd(',', ';') : null
            };
        }

        // --- El préstamo
        var monto = RegexMontoNotarial().Match(plano);
        var capital = monto.Success ? LeerMonto(monto.Groups[1].Value, CamposImportacion.Capital, avisos) : null;

        var cuotasM = RegexCuotasNotarial().Match(sin);
        int? cuotas = cuotasM.Success ? int.Parse(cuotasM.Groups[1].Value, CultureInfo.InvariantCulture) : null;
        var modalidad = cuotasM.Success ? ModalidadDe(cuotasM.Groups[2].Value) : Modalidad.Mensual;

        decimal? cuota = null;
        var cuotaM = RegexCuotaNotarial().Match(plano);
        if (cuotaM.Success)
            // La cuota anotada no tiene campo propio: sirve para decidir el
            // método, así que su duda se confirma ahí.
            cuota = LeerMonto(cuotaM.Groups[1].Value, CamposImportacion.Metodo, avisos);

        var tasaM = RegexTasaNotarial().Match(sin);
        var tasa = tasaM.Success ? LeerPorcentaje(tasaM.Value, CamposImportacion.Tasa, avisos) : null;

        var iniciando = RegexIniciandoPagos().Match(plano);
        var primer = iniciando.Success
            ? LeerFecha(iniciando.Groups[1].Value, null, CamposImportacion.PrimerPago, avisos)
            : null;

        var fechaActo = RegexFechaActo().Match(sin);
        DateOnly? fecha = null;
        if (fechaActo.Success)
            fecha = LectorValores.Fecha($"{fechaActo.Groups[1].Value} de {fechaActo.Groups[2].Value} de {fechaActo.Groups[3].Value}")?.Valor;

        var garantia = RegexGarantia().Match(plano);

        var (metodo, dudaMetodo) = MetodoPorCuota(capital, tasa, cuotas, modalidad, cuota);
        if (dudaMetodo is not null)
            avisos.Add(new(CamposImportacion.Metodo, NivelHallazgo.Advertencia, dudaMetodo, true));

        var prestamo = new PrestamoLeido
        {
            Capital = capital,
            TasaMensual = tasa,
            Cuotas = cuotas,
            Modalidad = modalidad,
            Metodo = metodo,
            FechaPrestamo = fecha,
            PrimerPago = primer,
            CuotaAnotada = cuota,
            Garantia = garantia.Success ? garantia.Groups[1].Value.Trim() : null,
            AvisosDeLectura = avisos
        };
        return new FichaImportada(cliente, [prestamo], avisosCliente);
    }

    // ==================================================================
    // Pagaré simple
    // ==================================================================

    private static FichaImportada LeerPagare(string texto)
    {
        var avisos = new List<Hallazgo>();
        var avisosCliente = new List<Hallazgo>();
        var plano = Regex.Replace(texto, @"\s+", " ");

        ClienteLeido cliente = new();
        decimal? capital = null;
        decimal? tasa = null;
        var cab = RegexPagare().Match(QuitarAcentos(plano));
        if (cab.Success)
        {
            var nombreOriginal = plano.Substring(cab.Groups["nombre"].Index, cab.Groups["nombre"].Length);
            var (nombre, apellido, duda) = PartirNombre(nombreOriginal);
            if (duda is not null)
                avisosCliente.Add(new(CamposImportacion.Apellido, NivelHallazgo.Advertencia, duda, true));
            string? cedula = null;
            if (LectorValores.Cedula(cab.Groups["cedula"].Value) is { } lc)
            {
                cedula = lc.Valor;
                if (lc.Duda is { } d)
                    avisosCliente.Add(new(CamposImportacion.Cedula, NivelHallazgo.Advertencia, d, true));
            }
            cliente = new ClienteLeido { Nombre = nombre, Apellido = apellido, Cedula = cedula };
            capital = LeerMonto(plano.Substring(cab.Groups["suma"].Index, cab.Groups["suma"].Length),
                CamposImportacion.Capital, avisos);
            if (cab.Groups["tasa"].Success)
                tasa = LeerPorcentaje(cab.Groups["tasa"].Value, CamposImportacion.Tasa, avisos);
        }

        // Filas de la tabla: "  1   05-08-2025  10499.79"
        var filas = RegexFilaPagare().Matches(texto)
            .Select(m => (Numero: int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture),
                          Fecha: LectorValores.Fecha(m.Groups[2].Value)?.Valor,
                          Cuota: LectorValores.Monto(m.Groups[3].Value)?.Valor))
            .Where(f => f.Fecha is not null && f.Cuota is not null)
            .GroupBy(f => f.Numero).Select(g => g.First())
            .OrderBy(f => f.Numero)
            .ToList();

        int? cuotas = filas.Count > 0 ? filas.Count : null;
        var primer = filas.Count > 0 ? filas[0].Fecha : null;
        var cuota = filas.Count > 0 ? filas[0].Cuota : null;
        var modalidad = filas.Count > 1 ? ModalidadPorFechas(filas[0].Fecha!.Value, filas[1].Fecha!.Value) : Modalidad.Mensual;

        if (filas.Count > 0 && filas.Last().Numero != filas.Count)
            avisos.Add(new(CamposImportacion.Cuotas, NivelHallazgo.Advertencia,
                $"La tabla llega a la cuota {filas.Last().Numero} pero se leyeron {filas.Count} filas: " +
                "falta alguna. Confirma la cantidad de cuotas.", true));

        MetodoAmortizacion? metodo = null;
        if (tasa is null && capital is { } cap && cuotas is { } n && cuota is { } q)
        {
            (metodo, tasa) = DeducirMetodoYTasa(cap, n, modalidad, q, filas.Select(f => f.Cuota!.Value).ToList());
            avisos.Add(new(CamposImportacion.Tasa, NivelHallazgo.Advertencia,
                metodo is null
                    ? "El pagaré no dice la tasa ni el método, y la tabla no cuadra con ninguno de los " +
                      "dos. Escribe la tasa y el método del contrato."
                    : $"El pagaré no dice la tasa. Se calculó {tasa:0.####}% mensual con el método " +
                      $"{(metodo == MetodoAmortizacion.Frances ? "francés" : "interés fijo")}, que es el que " +
                      "reproduce la tabla. Confírmala con el contrato.", true));
        }
        else
        {
            var (m2, duda2) = MetodoPorCuota(capital, tasa, cuotas, modalidad, cuota);
            metodo = m2;
            if (duda2 is not null)
                avisos.Add(new(CamposImportacion.Metodo, NivelHallazgo.Advertencia, duda2, true));
        }

        var prestamo = new PrestamoLeido
        {
            Capital = capital,
            TasaMensual = tasa,
            Cuotas = cuotas,
            Modalidad = modalidad,
            Metodo = metodo,
            PrimerPago = primer,
            CuotaAnotada = cuota,
            AvisosDeLectura = avisos
        };
        return new FichaImportada(cliente, [prestamo], avisosCliente);
    }

    // ==================================================================
    // Tabla de amortización (sin cliente)
    // ==================================================================

    private static FichaImportada LeerTabla(string texto)
    {
        var avisos = new List<Hallazgo>();
        var sin = QuitarAcentos(texto);

        // "Monto del préstamo:", pero también "Préstamo:", "Monto:", "Capital:" o
        // "Monto prestado:" (2026-09-14: otras tablas no dicen "del")
        var lineaMonto = LineaQueContiene(texto, sin, "del prestamo") ?? LineaQueCumple(texto, sin, RegexEtiquetaMontoTabla());
        var capital = LeerMonto(DespuesDe(lineaMonto, ':'), CamposImportacion.Capital, avisos);

        var lineaInteres = LineaQueContiene(texto, sin, "eres:") ?? LineaQueContiene(texto, sin, "tasa");
        var tasa = LeerPorcentaje(lineaInteres, CamposImportacion.Tasa, avisos);

        var lineaPlazo = QuitarAcentos(LineaQueContiene(texto, sin, "plazo") ?? string.Empty);
        var cuotas = LectorValores.Entero(lineaPlazo);
        var modalidad = lineaPlazo.Contains("quincen", StringComparison.OrdinalIgnoreCase) ? Modalidad.Quincenal
            : lineaPlazo.Contains("seman", StringComparison.OrdinalIgnoreCase) ? Modalidad.Semanal
            : Modalidad.Mensual;

        MetodoAmortizacion metodo = MetodoAmortizacion.CuotaFija;
        int? inicio = null;
        var gracia = RegexMesesInteresFijo().Match(lineaPlazo);
        if (gracia.Success)
        {
            inicio = int.Parse(gracia.Groups[1].Value, CultureInfo.InvariantCulture) + 1;
            metodo = lineaPlazo.Contains("abono", StringComparison.OrdinalIgnoreCase)
                ? MetodoAmortizacion.CapitalDiferidoAbierto
                : MetodoAmortizacion.CapitalDiferido;
            if (metodo == MetodoAmortizacion.CapitalDiferidoAbierto)
                avisos.Add(new(CamposImportacion.Metodo, NivelHallazgo.Advertencia,
                    "La tabla trae un abono extraordinario. El préstamo se crea con su tabla original; " +
                    "el abono se registra después en Cobros, el día que se pagó.", true));
        }
        else
        {
            avisos.Add(new(CamposImportacion.Metodo, NivelHallazgo.Advertencia,
                "La tabla no dice el método. Se propone interés fijo; compáralo con la tabla.", true));
        }

        var prestamo = new PrestamoLeido
        {
            Capital = capital,
            TasaMensual = tasa,
            Cuotas = cuotas,
            Modalidad = modalidad,
            Metodo = metodo,
            CuotaInicioCapital = inicio,
            AvisosDeLectura = avisos
        };
        // Sin cliente: la pantalla pide que el usuario lo llene (pedido 2026-09-14)
        return new FichaImportada(new ClienteLeido(), [prestamo], []);
    }

    // ==================================================================
    // Fotos: las confusiones típicas del OCR pegadas a un monto
    // ==================================================================

    /// <summary>
    /// Corrige lo que el OCR confunde SIEMPRE igual alrededor de un monto, y
    /// anota cada corrección para mostrarla en el aviso del campo. Probado con
    /// las fotos reales del cliente: "RDSI 50,000" era RD$150,000 (el "$1" se
    /// leyó "SI"); "RD$1Ñ00,ooo.oo"; "RDS25.t10Ü00".
    ///
    /// No es "arreglar en silencio": el número corregido entra con su ⚠, con el
    /// texto ORIGINAL de la foto al lado, para que la persona compare con el papel.
    /// </summary>
    internal static string CorregirOcr(string texto, List<string> correcciones)
    {
        var lineas = texto.Split('\n');
        for (var i = 0; i < lineas.Length; i++)
        {
            var original = lineas[i];
            var linea = RegexSignoRd().Replace(original, "RD$");          // "RDS", "RD5", "R D $"
            linea = RegexUnoTrasSigno().Replace(linea, "RD$1");            // "RD$I 50,000", "RD$l"
            linea = RegexLetraEnCifra().Replace(linea, m => m.Value
                .Replace('O', '0').Replace('o', '0').Replace('I', '1').Replace('l', '1'));
            if (linea != original)
            {
                correcciones.Add($"\"{original.Trim()}\" → \"{linea.Trim()}\"");
                lineas[i] = linea;
            }
        }
        return string.Join('\n', lineas);
    }

    /// <summary>
    /// Pone en el CAPITAL el aviso con la línea del monto tal como la leyó la
    /// foto, si hubo que corregirla. Solo esa línea y solo ese campo: la lista
    /// entera de correcciones de una tabla son decenas de filas, y un aviso que
    /// no se puede leer es un aviso que se confirma sin mirar.
    /// </summary>
    private static ResultadoImportacion ConCorrecciones(ResultadoImportacion r, List<string> correcciones)
    {
        var delMonto = correcciones.FirstOrDefault(c =>
        {
            var sin = QuitarAcentos(c).ToLowerInvariant();
            return sin.Contains("prestamo") || sin.Contains("capital") || sin.Contains("monto");
        });
        if (delMonto is null)
            return r;

        var aviso = $"La foto tenía letras mezcladas con el monto y se interpretó así: {delMonto}. " +
                    "Compara cada cifra con el papel antes de confirmar.";
        var fichas = r.Fichas.Select(f => f with
        {
            Prestamos = [.. f.Prestamos.Select(p => p.Capital is null ? p : p with
            {
                AvisosDeLectura = [.. p.AvisosDeLectura,
                    new Hallazgo(CamposImportacion.Capital, NivelHallazgo.Advertencia, aviso, true)]
            })]
        }).ToList();
        return r with { Fichas = fichas };
    }

    // ==================================================================
    // Método y tasa a partir de la cuota
    // ==================================================================

    /// <summary>
    /// Con la tasa conocida, qué método produce la cuota anotada. En el acta
    /// real: 250,000 al 5% en 24 cuotas de 18,117 → francés (interés fijo daría 22,916.67).
    /// </summary>
    internal static (MetodoAmortizacion? Metodo, string? Duda) MetodoPorCuota(
        decimal? capital, decimal? tasa, int? cuotas, Modalidad modalidad, decimal? cuota)
    {
        if (capital is not { } c || tasa is not { } t || cuotas is not { } n || n <= 0)
            return (null, null);
        if (cuota is not { } q)
            return (null, "El documento no dice el método. Elige el método del contrato.");

        var servicio = new AmortizacionService();
        decimal Primera(MetodoAmortizacion m) =>
            servicio.Calcular(new ParametrosAmortizacion(c, t, n, modalidad, m, new DateOnly(2000, 1, 1)))[0].MontoTotal;

        var fija = Primera(MetodoAmortizacion.CuotaFija);
        var frances = Primera(MetodoAmortizacion.Frances);
        var tolerancia = ValidadorImportacion.ToleranciaCuota;

        if (Math.Abs(frances - q) <= tolerancia)
            return (MetodoAmortizacion.Frances, null);
        if (Math.Abs(fija - q) <= tolerancia)
            return (MetodoAmortizacion.CuotaFija, null);

        return (null, $"La cuota del documento ({q:N2}) no coincide con el interés fijo ({fija:N2}) " +
                      $"ni con el francés ({frances:N2}). Revisa capital, tasa y cuotas, y elige el método.");
    }

    /// <summary>
    /// Sin tasa: prueba los dos métodos, calcula la tasa que da la cuota, y se
    /// queda con el que reproduce TODA la tabla (no solo la primera fila).
    /// </summary>
    internal static (MetodoAmortizacion? Metodo, decimal? Tasa) DeducirMetodoYTasa(
        decimal capital, int cuotas, Modalidad modalidad, decimal cuota, IReadOnlyList<decimal> tabla)
    {
        var servicio = new AmortizacionService();
        foreach (var metodo in new[] { MetodoAmortizacion.Frances, MetodoAmortizacion.CuotaFija })
        {
            decimal tasa;
            try
            {
                tasa = servicio.TasaMensualParaTotal(capital, cuota * cuotas, cuotas, modalidad, metodo);
            }
            catch (ArgumentException)
            {
                continue;
            }

            // La tasa "redonda" más cercana (1.6 en vez de 1.5990) si reproduce la
            // tabla igual de bien: es la que se escribió en el contrato.
            foreach (var candidata in new[] { Math.Round(tasa, 2, MidpointRounding.AwayFromZero),
                                              Math.Round(tasa * 4m, MidpointRounding.AwayFromZero) / 4m,
                                              Math.Round(tasa, 4, MidpointRounding.AwayFromZero) })
            {
                if (candidata <= 0m)
                    continue;
                var calculada = servicio.Calcular(new ParametrosAmortizacion(
                    capital, candidata, cuotas, modalidad, metodo, new DateOnly(2000, 1, 1)));
                // La última fila absorbe el redondeo: se comparan todas menos esa.
                var cuadra = calculada.Take(Math.Max(1, calculada.Count - 1))
                    .Select((c, i) => i < tabla.Count && Math.Abs(c.MontoTotal - tabla[i]) <= 0.05m)
                    .All(x => x);
                if (cuadra)
                    return (metodo, candidata);
            }
        }
        return (null, null);
    }

    // ==================================================================
    // Ayudas
    // ==================================================================

    private static decimal? LeerMonto(string? texto, string campo, List<Hallazgo> avisos)
    {
        if (LectorValores.Monto(texto) is not { } l)
            return null;
        if (l.Duda is { } d)
            avisos.Add(new(campo, NivelHallazgo.Advertencia, d, true));
        return l.Valor;
    }

    private static decimal? LeerPorcentaje(string? texto, string campo, List<Hallazgo> avisos)
    {
        if (LectorValores.Porcentaje(texto) is not { } l)
            return null;
        if (l.Duda is { } d)
            avisos.Add(new(campo, NivelHallazgo.Advertencia, d, true));
        return l.Valor;
    }

    private static DateOnly? LeerFecha(string? texto, int? anio, string campo, List<Hallazgo> avisos)
    {
        if (LectorValores.Fecha(texto, anio) is not { } l)
            return null;
        if (l.Duda is { } d)
            avisos.Add(new(campo, NivelHallazgo.Advertencia, d, true));
        return l.Valor;
    }

    /// <summary>
    /// "Jose Luis Luciano" → ("Jose Luis", "Luciano"). Con un solo nombre no hay
    /// apellido y se pide; con tres palabras no se sabe dónde termina el nombre
    /// y se avisa.
    /// </summary>
    internal static (string? Nombre, string? Apellido, string? Duda) PartirNombre(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
            return (null, null, null);

        var palabras = texto.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(Capitalizar).ToArray();
        return palabras.Length switch
        {
            1 => (palabras[0], null, null),
            2 when NombresDePila.Contains(LectorDocumentos.QuitarAcentos(palabras[1])) =>
                (palabras[0], palabras[1],
                 $"\"{palabras[1]}\" suele ser un nombre, no un apellido (\"{palabras[0]} {palabras[1]}\"). " +
                 "Revisa el nombre y escribe el apellido."),
            2 => (palabras[0], palabras[1], null),
            3 => ($"{palabras[0]} {palabras[1]}", palabras[2],
                  $"\"{string.Join(' ', palabras)}\": se tomó \"{palabras[2]}\" como apellido. Revisa dónde termina el nombre."),
            _ => ($"{palabras[0]} {palabras[1]}", string.Join(' ', palabras[2..]),
                  $"\"{string.Join(' ', palabras)}\": se tomaron las dos primeras palabras como nombre. Revísalo.")
        };
    }

    /// <summary>
    /// Segundos nombres frecuentes en RD. Con "Miguel angel" en el papel real,
    /// "Angel" quedaba como apellido sin avisar.
    /// </summary>
    private static readonly HashSet<string> NombresDePila = new(StringComparer.OrdinalIgnoreCase)
    {
        "Angel", "Luis", "Jose", "Juan", "Antonio", "Manuel", "Carlos", "Miguel", "Rafael", "Ramon",
        "Francisco", "Alberto", "Andres", "Enrique", "Maria", "Ana", "Rosa", "Carmen", "Mercedes",
        "Altagracia", "Isabel", "Josefina", "Esther", "Elena", "Teresa", "Luisa", "Milagros", "Margarita"
    };

    private static string Capitalizar(string palabra)
    {
        if (palabra.Length == 0)
            return palabra;
        var minus = palabra.ToLower(CultureInfo.GetCultureInfo("es-DO"));
        return char.ToUpper(minus[0], CultureInfo.GetCultureInfo("es-DO")) + minus[1..];
    }

    private static Modalidad ModalidadDe(string texto) => QuitarAcentos(texto).ToLowerInvariant() switch
    {
        var t when t.StartsWith("quincen") => Modalidad.Quincenal,
        var t when t.StartsWith("seman") => Modalidad.Semanal,
        var t when t.StartsWith("diari") => Modalidad.Diaria,
        _ => Modalidad.Mensual
    };

    private static Modalidad ModalidadPorFechas(DateOnly a, DateOnly b) => (b.DayNumber - a.DayNumber) switch
    {
        <= 2 => Modalidad.Diaria,
        <= 9 => Modalidad.Semanal,
        <= 20 => Modalidad.Quincenal,
        _ => Modalidad.Mensual
    };

    private static string? LineaQueContiene(string texto, string sinAcentos, string buscado)
    {
        var lineas = texto.Split('\n');
        var lineasSin = sinAcentos.Split('\n');
        for (var i = 0; i < lineasSin.Length && i < lineas.Length; i++)
            if (lineasSin[i].Contains(buscado, StringComparison.OrdinalIgnoreCase))
                return lineas[i];
        return null;
    }

    private static string? LineaQueCumple(string texto, string sinAcentos, Regex regex)
    {
        var lineas = texto.Split('\n');
        var lineasSin = sinAcentos.Split('\n');
        for (var i = 0; i < lineasSin.Length && i < lineas.Length; i++)
            if (regex.IsMatch(lineasSin[i]))
                return lineas[i];
        return null;
    }

    private static string? DespuesDe(string? texto, char separador)
    {
        if (texto is null)
            return null;
        var i = texto.IndexOf(separador);
        return i >= 0 ? texto[(i + 1)..] : texto;
    }

    private static string QuitarCifras(string texto) => Regex.Replace(texto, @"[\d.,$]|RD", string.Empty);

    internal static string Normalizar(string texto) =>
        string.Join('\n', texto.Replace("\r\n", "\n").Replace('\r', '\n').Replace('\u00A0', ' ')
            .Split('\n').Select(l => Regex.Replace(l, @"[ \t]+", " ").TrimEnd()));

    internal static string QuitarAcentos(string texto)
    {
        var descompuesto = texto.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(descompuesto.Length);
        foreach (var c in descompuesto)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                sb.Append(c);
        // Cada letra con tilde (o la ñ) queda como UNA letra sin marca, así
        // que las posiciones coinciden con el original (en NFC). Los lectores
        // buscan en el texto sin acentos y recortan del original con esas
        // posiciones.
        return sb.ToString();
    }

    // ------------------------------------------------------------------
    // Expresiones (sobre texto SIN acentos cuando dice "sin")
    // ------------------------------------------------------------------

    [GeneratedRegex(@"compareci\w*\s+libre\s+y\s+voluntariamente", RegexOptions.IgnoreCase)]
    private static partial Regex RegexCompareciente();

    [GeneratedRegex(@"compareci\w*\s+libre\s+y\s+voluntariamente,?\s+(?:el|la)\s+senor(?:a|ita)?\s+(?<nombre>[^,]+),(?<resto>.*?)quien(?:es)?\s+me\s+manifest", RegexOptions.IgnoreCase)]
    private static partial Regex RegexDeudorNotarial();

    [GeneratedRegex(@"domiciliad[oa]s?\s+y\s+residentes?\s+en\s+(.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex RegexDomicilio();

    [GeneratedRegex(@"la\s+suma\s+de\s+[^()]*\(\s*RD\$?\s*([\d.,]+)\s*\)", RegexOptions.IgnoreCase)]
    private static partial Regex RegexMontoNotarial();

    [GeneratedRegex(@"en\s+[a-z]+\s*\(\s*(\d+)\s*\)\s*cuotas\s+(mensuales|quincenales|semanales|diarias)", RegexOptions.IgnoreCase)]
    private static partial Regex RegexCuotasNotarial();

    [GeneratedRegex(@"cuotas\s+\w+,?\s+por\s+la\s+suma\s+de\s+[^()]*\(\s*([\d.,]+)\s*\)", RegexOptions.IgnoreCase)]
    private static partial Regex RegexCuotaNotarial();

    [GeneratedRegex(@"\(\s*\d+(?:[.,]\d+)?\s*%\s*\)\s*de\s+interes", RegexOptions.IgnoreCase)]
    private static partial Regex RegexTasaNotarial();

    [GeneratedRegex(@"iniciando\s+los\s+pagos\s+(.{0,90})", RegexOptions.IgnoreCase)]
    private static partial Regex RegexIniciandoPagos();

    [GeneratedRegex(@"a\s+los\s+[a-z\s]*\(\s*(\d{1,2})\s*\)\s*dias\s+del\s+mes\s+de\s+([a-z]+)\s+del\s+ano\s+[a-z\s]*\(\s*(\d{4})\s*\)", RegexOptions.IgnoreCase)]
    private static partial Regex RegexFechaActo();

    [GeneratedRegex(@"GARANT[IÍ]A:\s*(.+?)(?:[.,;]\s*por\s+lo\s+que|\.\s*[A-Z]{4,}\s*:|$)", RegexOptions.IgnoreCase)]
    private static partial Regex RegexGarantia();

    [GeneratedRegex(@"debo\s+pagar\s+a", RegexOptions.IgnoreCase)]
    private static partial Regex RegexDeboPagar();

    [GeneratedRegex(@"Yo,\s*(?<nombre>[^,]+),\s*cedula\s*(?:No\.?|#)?\s*(?<cedula>[\d\-\s]{11,15})\s*debo\s+pagar\s+a\s+.+?\s+la\s+suma\s+de\s+(?<suma>.+?)(?:\s+con\s+una\s+tasa\s+de\s+interes\s+del\s+(?<tasa>[\d.,]+\s*%))?\s+como", RegexOptions.IgnoreCase)]
    private static partial Regex RegexPagare();

    [GeneratedRegex(@"^\s*(\d{1,3})\s+(\d{1,2}[-/]\d{1,2}[-/]\d{2,4})\s+(?:RD\$?\s*)?([\d.,]+)", RegexOptions.Multiline)]
    private static partial Regex RegexFilaPagare();

    // "nto del préstamo:" — en una captura de WhatsApp el globo de la página
    // tapa las primeras letras de la línea (foto real del cliente, 2026-09-14).
    [GeneratedRegex(@"(?:monto\s+|\bn?to\s+)?del\s+prestamo\s*:|tabla\s+de\s+amortizaci", RegexOptions.IgnoreCase)]
    private static partial Regex RegexMontoDelPrestamo();

    // La línea del capital en una tabla: la etiqueta al principio y los dos puntos
    [GeneratedRegex(@"^\s*(?:monto(?:\s+prestado)?|prestamo|capital(?:\s+prestado|\s+inicial)?)\s*:", RegexOptions.IgnoreCase)]
    private static partial Regex RegexEtiquetaMontoTabla();

    // "interés fl'o", "interés fio": el OCR rompe "fijo" a menudo
    [GeneratedRegex(@"(\d+)\s*meses\s+de\s+interes\s+f\S{0,3}o\b", RegexOptions.IgnoreCase)]
    private static partial Regex RegexMesesInteresFijo();

    [GeneratedRegex(@"\(([^)]*)\)")]
    private static partial Regex RegexParentesis();

    [GeneratedRegex(@"R\s?D\s?[S5$]\s?(?=[\dIl|])")]
    private static partial Regex RegexSignoRd();

    [GeneratedRegex(@"RD\$\s?[Il|](?=[\s\d,.])")]
    private static partial Regex RegexUnoTrasSigno();

    // Una O/o/I/l entre cifras o separadores: "1,0oo.oo", "2O,000". También
    // los dos decimales del final de un monto: "1,000.oo".
    [GeneratedRegex(@"(?<=[\d,.])[OoIl]+(?=[\d,.OoIl]*\d)|(?<=\d)[OoIl]+(?=[,.])|(?<=[\dOo][.,])[Oo]{1,2}\b")]
    private static partial Regex RegexLetraEnCifra();

    [GeneratedRegex(@"[A-Za-z]{3,}")]
    private static partial Regex RegexLetras();
}
