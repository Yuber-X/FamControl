using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using FAControl.Common;
using FAControl.Models;

namespace FAControl.Printing;

/// <summary>
/// El pagaré notarial, siguiendo la plantilla que mandó el cliente el
/// 2026-08-26 (Verónica: "Este es el contrato notarial, los dueños lo necesitan
/// subido en el sistema").
///
/// SOBRE EL TEXTO. Las cláusulas son las de la plantilla, con las fallas
/// evidentes corregidas: el original numeraba DOS cláusulas como "QUINTO",
/// dejaba una frase cortada a la mitad ("EL DEUDOR autoriza al SEXTO:") y traía
/// varias erratas de tipeo (DOCIENTOS, taza, AMNBITO, DECIGNACION, ESPANCION,
/// ALUZING, Hemanos, el Tes). Se arreglaron aquí porque el sistema va a reimprimir
/// este texto cientos de veces y arrastrar las erratas hacía ver mal al cliente
/// delante de su propio notario.
///
/// Lo que NO se tocó es el fondo jurídico: las cláusulas dicen lo mismo, en el
/// mismo orden, con las mismas referencias legales (art. 545 del Código de
/// Procedimiento Civil).
///
/// FlowDocument y no un Visual fijo: el acta ocupa dos o tres páginas y con
/// PrintVisual se recortaría, que es el mismo defecto que fue BLOCKER el
/// 2026-07-17.
/// </summary>
public static class PagareNotarialDocumentFactory
{
    private static readonly CultureInfo CulturaRd = CultureInfo.GetCultureInfo("es-DO");
    private static readonly FontFamily Fuente = new("Segoe UI");
    private static readonly Brush Tinta = new SolidColorBrush(Color.FromRgb(0x1A, 0x1A, 0x1A));
    private static readonly Brush TintaSuave = new SolidColorBrush(Color.FromRgb(0x55, 0x55, 0x53));
    private static readonly Brush BrushOro = Congelar(new SolidColorBrush(Color.FromRgb(0xC9, 0xA1, 0x5A)));
    private static readonly Brush BrushNavy = Congelar(new SolidColorBrush(Color.FromRgb(0x1B, 0x26, 0x3B)));

    private static Brush Congelar(SolidColorBrush b) { b.Freeze(); return b; }

    /// <summary>Solo el acta.</summary>
    public static FlowDocument Crear(PagareNotarialImpreso n) => Construir(n, conTablaDeCuotas: false);

    /// <summary>
    /// El acta y, atrás, la tabla de cuotas completa (el tercer documento del
    /// pedido 2026-09-03). Es un solo papel: el deudor firma el acta y se lleva
    /// el cuadro de pagos pegado, sin que nadie tenga que juntar dos impresiones.
    /// </summary>
    public static FlowDocument CrearCombinado(PagareNotarialImpreso n) =>
        Construir(n, conTablaDeCuotas: true);

    private static FlowDocument Construir(PagareNotarialImpreso n, bool conTablaDeCuotas)
    {
        var a = n.Acto;
        var doc = new FlowDocument
        {
            FontFamily = Fuente,
            Foreground = Tinta,
            PagePadding = new Thickness(72),
            ColumnWidth = double.PositiveInfinity,
            FontSize = 11.5,
            Background = Brushes.White,
            PageWidth = 816,      // carta, 8.5" a 96 DPI
            PageHeight = 1056
        };
        DocumentoImprimible.SetPie(doc, new PieDePagina(
            n.Deuda.NombreNegocio,
            (conTablaDeCuotas ? "Pagaré notarial y cuadro de pagos" : "Pagaré notarial") +
            $"  ·  Préstamo {n.Deuda.CodigoPrestamo}"));

        // ---------- Encabezado ----------
        doc.Blocks.Add(Encabezado(n.Deuda.NombreNegocio));
        doc.Blocks.Add(ReglaDorada());

        var titulo = Centrado("PAGARÉ NOTARIAL", 17, FontWeights.Bold, espacioDespues: 4);
        doc.Blocks.Add(titulo);

        var acto = Centrado(
            $"Acto No. {Hueco(a.ActoNo, 22)}          Folio No. {Hueco(a.FolioNo, 22)}",
            11, FontWeights.Normal, TintaSuave, espacioDespues: 18);
        doc.Blocks.Add(acto);

        // ---------- Comparecencia ----------
        doc.Blocks.Add(Justificado(Comparecencia(n)));

        // ---------- Cláusulas ----------
        doc.Blocks.Add(Clausula("PRIMERO", Primero(n)));
        doc.Blocks.Add(Clausula("SEGUNDO", Segundo(n)));
        doc.Blocks.Add(Clausula("TERCERO",
            "Las partes consienten en darle un carácter ejecutorio al presente acto, conforme a " +
            "lo establecido por las leyes dominicanas y por estar éste revestido de la fuerza " +
            "ejecutoria, conforme al contenido del artículo 545 del Código de Procedimiento Civil " +
            "de la República Dominicana."));
        doc.Blocks.Add(Clausula("CUARTO", Cuarto(n)));
        doc.Blocks.Add(Clausula("QUINTO",
            $"Queda claro entre las partes que, si por alguna razón es necesario realizar " +
            $"procedimientos legales, los gastos correrán por cuenta de {Deudor(a)}."));
        doc.Blocks.Add(Clausula("SEXTO", Sexto(n)));
        doc.Blocks.Add(Clausula("SÉPTIMO", Septimo(a)));

        // ---------- Cierre, firmas y fin del acto ----------
        // Pedido del cliente 2026-09-12: las firmas en la SEGUNDA hoja, juntas,
        // y una constancia de que ahí termina el contrato. Van en un solo
        // bloque indivisible: si no entra entero en una hoja, baja entero a la
        // siguiente, y nunca más se separa la raya del nombre.
        var paginasTexto = new Run();
        var cierre = BloqueFirmas.Indivisible(Cierre(n, paginasTexto, conTablaDeCuotas), espacioAntes: 12);
        doc.Blocks.Add(cierre);
        FijarFirmasEnSegundaHoja(doc, cierre, paginasTexto);

        // ---------- Tabla de cuotas (solo el combinado) ----------
        if (conTablaDeCuotas)
        {
            var salto = new Paragraph { Margin = new Thickness(0, 30, 0, 0), BreakPageBefore = true };
            doc.Blocks.Add(salto);
            doc.Blocks.Add(Centrado("CUADRO DE PAGOS", 14, FontWeights.Bold, espacioDespues: 4));
            doc.Blocks.Add(Centrado(
                $"Préstamo {n.Deuda.CodigoPrestamo}  ·  {n.Deuda.DeudorNombre}",
                10.5, FontWeights.Normal, TintaSuave, espacioDespues: 14));
            doc.Blocks.Add(TablaCuotas(n.Deuda));
            var total = Parrafo($"Total a pagar: RD${n.Deuda.TotalAPagar.ToString("N2", CulturaRd)}",
                12, FontWeights.Bold, espacioAntes: 12);
            total.TextAlignment = TextAlignment.Right;
            doc.Blocks.Add(total);
        }

        return doc;
    }

    // ==================================================================
    // Texto de las cláusulas
    // ==================================================================

    private static string Comparecencia(PagareNotarialImpreso n)
    {
        var a = n.Acto;
        var municipio = Hueco(a.Municipio, 24);
        var texto =
            $"En la Ciudad, Municipio y Provincia de {municipio}, República Dominicana, " +
            $"{NumeroALetras.FechaLarga(a.FechaActo)}. Por ante mí, {DescribirNotario(a)}; " +
            $"compareció libre y voluntariamente {Genero.Tratamiento(a.Deudor.Sexo)} " +
            $"{a.Deudor.Descripcion()}, quien me manifestó, para que lo haga constar en el " +
            "presente acto, lo siguiente:";
        return texto;
    }

    /// <summary>
    /// El notario se describe distinto que los demás comparecientes: primero la
    /// condición profesional y la matrícula del Colegio, después los datos
    /// personales. Es el orden de la plantilla y el habitual en un acta.
    /// </summary>
    private static string DescribirNotario(DatosNotariales a)
    {
        if (a.Notario.EstaVacia)
            return $"{Hueco(string.Empty, 46)}, abogado notario público";

        var partes = new List<string>
        {
            a.Notario.Nombre.ToUpperInvariant(),
            $"abogado notario público del Municipio de {Hueco(a.Municipio, 18)}",
            "miembro activo del Colegio Dominicano de Notarios, Inc."
        };
        if (!string.IsNullOrWhiteSpace(a.NotarioMatricula))
            partes.Add($"Matrícula No. {a.NotarioMatricula.Trim()}");

        partes.Add(Genero.Gentilicio(a.Notario.Nacionalidad, a.Notario.Sexo));
        partes.Add("mayor de edad");
        var estado = Genero.EstadoCivil(a.Notario.EstadoCivil, a.Notario.Sexo);
        if (!string.IsNullOrWhiteSpace(estado))
            partes.Add(estado);
        if (!string.IsNullOrWhiteSpace(a.Notario.Cedula))
            partes.Add($"titular de la Cédula de Identidad y Electoral No. {a.Notario.Cedula.Trim()}");
        if (!string.IsNullOrWhiteSpace(a.Notario.Domicilio))
            partes.Add($"con domicilio profesional abierto en {a.Notario.Domicilio.Trim()}");

        return string.Join(", ", partes);
    }

    private static string Primero(PagareNotarialImpreso n)
    {
        var a = n.Acto;
        var d = n.Deuda;
        var deudor = Deudor(a);

        var empresa = new List<string> { $"la entidad comercial {d.NombreNegocio.ToUpperInvariant()}" };
        if (!string.IsNullOrWhiteSpace(d.Rnc))
            empresa.Add($"sociedad comercial identificada con el RNC No. {d.Rnc.Trim()}");
        if (!string.IsNullOrWhiteSpace(a.EmpresaDireccion))
            empresa.Add($"con asiento social en {a.EmpresaDireccion.Trim()}");
        if (!a.Representante.EstaVacia)
            empresa.Add($"debidamente representada en este acto por " +
                        $"{Genero.Tratamiento(a.Representante.Sexo)} {a.Representante.Descripcion()}");

        var quienEntrego = a.Representante.EstaVacia
            ? d.NombreNegocio
            : $"{Genero.Tratamiento(a.Representante.Sexo)} {a.Representante.Nombre.ToUpperInvariant()}";

        var cuotas =
            $"{NumeroALetras.ConCifra(n.CantidadCuotas, genero: NumeroALetras.GeneroPalabra.Femenino)} " +
            $"cuotas {NombreModalidad(n.Modalidad)}";

        // Corregido el 2026-09-13: el acta decía SIEMPRE "por la suma de X cada
        // una" con la primera cuota. En un préstamo de interés primero y capital
        // después eso ponía en un papel firmado ante notario "cuotas de 7,500
        // cada una" cuando desde la séptima son de 20,000. Si las cuotas no
        // miden lo mismo, el acta no inventa un monto: remite al cuadro.
        var comoSePaga = n.Metodo.TieneCuotasVariables()
            ? $"en {cuotas} de montos variables, por concepto de intereses y capital, conforme al " +
              $"cuadro de pagos acordado entre las partes, calculadas a una tasa de un " +
              $"{NumeroALetras.Porcentaje(n.TasaMensual)} de interés mensual"
            : $"en {cuotas}, por la suma de {NumeroALetras.PesosConCifra(n.MontoCuota)} cada una, " +
              $"por concepto de intereses y capital, calculada a una tasa de un " +
              $"{NumeroALetras.Porcentaje(n.TasaMensual)} de interés mensual";

        var reconocimiento =
            $"Que reconoce que adeuda y pagará a {string.Join(", ", empresa)}, la suma de " +
            $"{NumeroALetras.PesosConCifra(d.MontoPrestado)}, dinero que {deudor} afirma haber " +
            $"recibido, en calidad de préstamo, de manos de {quienEntrego}. ";

        // PRÉSTAMO ABIERTO (2026-09-17): no se pactan cuotas, así que el acta no
        // puede hablar de "treinta y seis cuotas conforme al cuadro de pagos" —
        // ese cuadro no existe. Lo obligatorio es el interés de cada mes; el
        // capital se abona cuando el deudor quiera, con fecha límite o sin ella.
        if (n.Metodo.EsAbiertoSinCuotas())
        {
            var cierre = n.Deuda.FechaLimite is { } limite
                ? $", debiendo quedar saldado el capital a más tardar {NumeroALetras.FechaEnTexto(limite)}"
                : ", sin fecha límite pactada para el pago del capital";
            return reconocimiento +
                $"{deudor} se compromete a pagar los intereses de cada período, calculados a una " +
                $"tasa de un {NumeroALetras.Porcentaje(n.TasaMensual)} de interés mensual sobre el " +
                $"capital pendiente, iniciando los pagos " +
                $"{NumeroALetras.FechaEnTexto(n.FechaPrimerPago)}{cierre}. Cada cuota comprende " +
                "únicamente los intereses del período, calculados sobre el capital pendiente." +
                Abonos(n.Metodo, deudor);
        }

        return reconocimiento +
            $"{deudor} se compromete " +
            $"a pagar en un plazo de {DescribirPlazo(n)}, de la manera siguiente: {comoSePaga}, " +
            $"iniciando los pagos {NumeroALetras.FechaEnTexto(n.FechaPrimerPago)} " +
            $"y concluyendo {NumeroALetras.FechaEnTexto(n.FechaUltimoPago)}." +
            Abonos(n.Metodo, deudor);
    }

    /// <summary>
    /// Cómo se aplican los pagos y los abonos en los préstamos ABIERTOS. Lo
    /// pide la guía que mandó el cliente el 2026-09-11 ("Importante para el
    /// contrato: debe establecerse claramente cómo se aplican los pagos, cuándo
    /// se calcula el interés, cómo se registran los abonos extraordinarios y
    /// que dichos abonos reduzcan el capital pendiente").
    ///
    /// Dice exactamente lo que hace el sistema al cobrar (PagoService y
    /// ReprogramacionAbierta), ni más ni menos. En los métodos de tabla cerrada
    /// no se agrega nada: ahí el cuadro firmado no se recalcula.
    /// </summary>
    private static string Abonos(MetodoAmortizacion metodo, string deudor)
    {
        const string aplicacion =
            " Los pagos se aplicarán primero a los intereses y luego al capital, y el interés de cada " +
            "cuota se calculará sobre el capital pendiente al inicio del período.";
        var derecho =
            $" {deudor} podrá realizar abonos extraordinarios a capital en cualquier momento; cada " +
            "abono se hará constar en un recibo y reducirá el capital pendiente";

        return metodo switch
        {
            MetodoAmortizacion.SoloInteres =>
                " Cada cuota corresponde a los intereses del período y el capital se pagará al final " +
                "del plazo." + derecho + ", y los intereses de las cuotas siguientes se calcularán " +
                "sobre el nuevo saldo.",
            MetodoAmortizacion.CapitalDiferidoAbierto =>
                aplicacion + derecho + ", y las cuotas siguientes se recalcularán sobre el nuevo " +
                "saldo, conservando el plazo acordado.",
            // Abierto sin cuotas (2026-09-17): igual que el de solo interés, pero
            // el acta lo dice con todas las letras porque el pagaré ya no lleva
            // cuadro de pagos que mirar.
            // El préstamo abierto: la frase de arriba ya dijo qué se paga cada mes
            // y si hay fecha límite, así que acá va solo el derecho a abonar.
            MetodoAmortizacion.FrancesAbierto =>
                derecho + ", y los intereses de los períodos siguientes se calcularán sobre el " +
                "nuevo saldo, reduciéndose también el capital exigible al final.",
            _ => string.Empty
        };
    }

    private static string Segundo(PagareNotarialImpreso n)
    {
        var a = n.Acto;
        var deudor = Deudor(a);
        return
            $"Queda entendido entre las partes que si {deudor} incumple con el pago en la forma y " +
            $"fechas establecidas, de {NumeroALetras.ConCifraDosDigitos(a.CuotasParaExigibilidad, capitalizar: false, genero: NumeroALetras.GeneroPalabra.Femenino)} " +
            $"cuotas, LA ACREEDORA puede reclamar el monto total adeudado, tal y como si hubiese " +
            $"llegado el plazo final, así como también podrá ejecutar el presente pagaré sobre todos " +
            $"los bienes muebles e inmuebles, presentes y futuros, propiedad {DelDeudor(a)}. Además, " +
            $"los retrasos en el pago tendrán una gracia de " +
            $"{NumeroALetras.ConCifraDosDigitos(a.DiasDeGracia, capitalizar: false, genero: NumeroALetras.GeneroPalabra.Masculino)} días, y " +
            $"transcurridos esos {NumeroALetras.ConCifraDosDigitos(a.DiasDeGracia, capitalizar: false, genero: NumeroALetras.GeneroPalabra.Masculino)} " +
            $"días después de la fecha de pago se cargará una mora de un " +
            $"{NumeroALetras.Porcentaje(a.MoraPorcentaje).ToLower(CulturaRd)} del monto adeudado.";
    }

    private static string Cuarto(PagareNotarialImpreso n)
    {
        var a = n.Acto;
        var deudor = Deudor(a);
        var garantia = string.IsNullOrWhiteSpace(a.Garantia)
            ? Hueco(string.Empty, 90)
            : a.Garantia.Trim();
        var registro = string.IsNullOrWhiteSpace(a.RegistroTitulos)
            ? $"EL REGISTRO DE TÍTULOS CORRESPONDIENTE"
            : $"EL {a.RegistroTitulos.Trim().ToUpperInvariant()}";

        return
            $"{deudor}, para asegurar el fiel cumplimiento de todos los acuerdos aquí arribados, " +
            $"pone como GARANTÍA: {garantia}. Por lo que {deudor} AUTORIZA A {registro} Y A LAS " +
            $"AUTORIDADES CORRESPONDIENTES A EJECUTAR EL TRASPASO DEL INMUEBLE OBJETO DE ESTE " +
            $"CONTRATO A NOMBRE DE LA ACREEDORA, cumplidas las formalidades de intimación de pago " +
            $"correspondientes.";
    }

    private static string Sexto(PagareNotarialImpreso n)
    {
        var deudor = Deudor(n.Acto);
        return
            $"{deudor} AUTORIZA A LA ACREEDORA, por medio del presente acto, A TRABAR OPOSICIÓN AL " +
            "RETIRO DE VALORES DE TODAS SUS CUENTAS PERSONALES Y EMPRESARIALES, EN CUALQUIER BANCO " +
            "DE LA REPÚBLICA DOMINICANA, COOPERATIVA O CUALQUIER INSTITUCIÓN PÚBLICA O PRIVADA QUE " +
            "DETENTE BIENES O ACTIVOS DE SU PROPIEDAD BAJO CUALQUIER CONCEPTO, en caso de no cumplir " +
            "con lo pactado en el presente pagaré notarial.";
    }

    private static string Septimo(DatosNotariales a)
    {
        var testigos = a.TestigosConNombre;
        if (testigos.Count == 0)
            return "El presente acto fue hecho en presencia de los señores " +
                   Hueco(string.Empty, 40) + " y " + Hueco(string.Empty, 40) +
                   ", testigos libres de tachas y excepciones como lo establece la ley.";

        var descritos = testigos.Select(t => $"{Genero.Tratamiento(t.Sexo)} {t.Descripcion()}");
        return $"El presente acto fue hecho en presencia de {string.Join("; y ", descritos)}; " +
               "testigos libres de tachas y excepciones como lo establece la ley.";
    }

    // ==================================================================
    // Helpers de texto
    // ==================================================================

    /// <summary>"EL DEUDOR" / "LA DEUDORA".</summary>
    private static string Deudor(DatosNotariales a) => Genero.Deudor(a.Deudor.Sexo);

    /// <summary>"del DEUDOR" / "de LA DEUDORA" — la contracción cambia con el género.</summary>
    private static string DelDeudor(DatosNotariales a) =>
        Genero.EsFemenino(a.Deudor.Sexo) ? "de LA DEUDORA" : "del DEUDOR";

    private static string NombreModalidad(Modalidad modalidad, bool singular = false) =>
        modalidad switch
        {
            Modalidad.Diaria => singular ? "diaria" : "diarias",
            Modalidad.Semanal => singular ? "semanal" : "semanales",
            Modalidad.Quincenal => singular ? "quincenal" : "quincenales",
            Modalidad.Mensual => singular ? "mensual" : "mensuales",
            _ => "de pago único"
        };

    /// <summary>
    /// El plazo como lo escribe el acta: "Dos (02) años", "Dieciocho (18) meses".
    /// Se dice en años cuando la cuenta da un número redondo de años, porque es
    /// como lo dice la gente y como lo escribió el notario en la plantilla.
    /// </summary>
    private static string DescribirPlazo(PagareNotarialImpreso n)
    {
        var meses = n.Modalidad switch
        {
            Modalidad.Mensual => n.CantidadCuotas,
            Modalidad.Quincenal => n.CantidadCuotas / 2,
            Modalidad.Semanal => n.CantidadCuotas / 4,
            Modalidad.Diaria => n.CantidadCuotas / 30,
            _ => 0
        };

        if (meses >= 12 && meses % 12 == 0)
        {
            var anios = meses / 12;
            return $"{NumeroALetras.ConCifraDosDigitos(anios, capitalizar: false, genero: NumeroALetras.GeneroPalabra.Masculino)} " +
                   (anios == 1 ? "año" : "años");
        }
        if (meses >= 1)
            return $"{NumeroALetras.ConCifraDosDigitos(meses, capitalizar: false, genero: NumeroALetras.GeneroPalabra.Masculino)} " +
                   (meses == 1 ? "mes" : "meses");

        // Plazos cortos (diario/semanal de pocas cuotas) se dicen en cuotas.
        return $"{NumeroALetras.ConCifra(n.CantidadCuotas, capitalizar: false, genero: NumeroALetras.GeneroPalabra.Femenino)} " +
               (n.CantidadCuotas == 1 ? "cuota " : "cuotas ") +
               NombreModalidad(n.Modalidad, n.CantidadCuotas == 1);
    }

    /// <summary>
    /// Un dato que falta se imprime como una raya para llenar a mano. Es lo que
    /// hace un acta de verdad: el notario completa lo que falte en el momento.
    /// </summary>
    private static string Hueco(string? valor, int largo) =>
        string.IsNullOrWhiteSpace(valor) ? new string('_', largo) : valor.Trim();

    // ==================================================================
    // Bloques
    // ==================================================================

    private static Paragraph Clausula(string numero, string cuerpo)
    {
        var p = new Paragraph
        {
            Margin = new Thickness(0, 0, 0, 10),
            LineHeight = 19,
            TextAlignment = TextAlignment.Justify
        };
        p.Inlines.Add(new Bold(new Run($"{numero}: ")));
        p.Inlines.Add(new Run(cuerpo));
        return p;
    }

    private static Paragraph Justificado(string texto, double espacioAntes = 0,
        double espacioDespues = 12) =>
        new(new Run(texto))
        {
            Margin = new Thickness(0, espacioAntes, 0, espacioDespues),
            LineHeight = 19,
            TextAlignment = TextAlignment.Justify
        };

    private static Paragraph Centrado(string texto, double tamano, FontWeight peso,
        Brush? color = null, double espacioDespues = 0)
    {
        var p = Parrafo(texto, tamano, peso, color, espacioDespues: espacioDespues);
        p.TextAlignment = TextAlignment.Center;
        return p;
    }

    private static Paragraph Parrafo(string texto, double tamano, FontWeight peso,
        Brush? color = null, double espacioAntes = 0, double espacioDespues = 0) =>
        new(new Run(texto))
        {
            FontSize = tamano,
            FontWeight = peso,
            Foreground = color ?? Tinta,
            Margin = new Thickness(0, espacioAntes, 0, espacioDespues)
        };

    private static BlockUIContainer Encabezado(string nombreNegocio)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var badge = LogoFa.Badge(46);
        Grid.SetColumn(badge, 0);
        grid.Children.Add(badge);

        var texto = new TextBlock
        {
            Text = nombreNegocio,
            FontFamily = Fuente,
            FontSize = 15,
            FontWeight = FontWeights.Bold,
            Foreground = BrushNavy,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(14, 0, 0, 0),
            TextWrapping = TextWrapping.Wrap
        };
        Grid.SetColumn(texto, 1);
        grid.Children.Add(texto);

        return new BlockUIContainer(grid) { Margin = new Thickness(0, 0, 0, 6) };
    }

    private static BlockUIContainer ReglaDorada() =>
        new(new Border { Height = 2.5, Background = BrushOro, Margin = new Thickness(0, 0, 0, 16) })
        {
            Margin = new Thickness(0)
        };

    /// <summary>
    /// El cierre del acta como UN bloque: el "leído en alta voz", las cinco
    /// firmas y la constancia de fin.
    ///
    /// Las firmas van de a dos por fila para que entren en el ancho de la
    /// hoja, y el notario cierra solo, centrado, como corresponde.
    /// </summary>
    private static UIElement Cierre(PagareNotarialImpreso n, Run paginasTexto, bool conTablaDeCuotas)
    {
        var a = n.Acto;
        var panel = new StackPanel();

        panel.Children.Add(new TextBlock
        {
            Text = "Acto que fue leído el día, mes y año antes indicados, en alta voz, en presencia de " +
                   "los comparecientes y testigos, quienes lo encontraron conforme a sus declaraciones, " +
                   "a los cuales puse en conocimiento de las implicaciones de violar la ley que tipifica " +
                   "y castiga el perjurio, y en señal de aprobación lo firmaron junto conmigo y por ante " +
                   "mí, Notario Público, que CERTIFICO Y DOY FE.",
            FontFamily = Fuente,
            FontSize = 11.5,
            Foreground = Tinta,
            TextAlignment = TextAlignment.Justify,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 19,
            Margin = new Thickness(0, 0, 0, 84)
        });

        var acreedora = a.Representante.EstaVacia
            ? n.Deuda.NombreNegocio.ToUpperInvariant()
            : a.Representante.Nombre.ToUpperInvariant();
        panel.Children.Add(BloqueFirmas.Par(
            new Firmante(acreedora, $"Acreedora, en representación de {n.Deuda.NombreNegocio}"),
            new Firmante(n.Deuda.DeudorNombre.ToUpperInvariant(),
                Genero.EsFemenino(a.Deudor.Sexo) ? "Deudora" : "Deudor"),
            espacioDespues: 84));

        var testigos = a.TestigosConNombre;
        panel.Children.Add(BloqueFirmas.Par(
            new Firmante(testigos.Count > 0 ? testigos[0].Nombre.ToUpperInvariant() : string.Empty, "Testigo"),
            new Firmante(testigos.Count > 1 ? testigos[1].Nombre.ToUpperInvariant() : string.Empty, "Testigo"),
            espacioDespues: 84));

        panel.Children.Add(BloqueFirmas.Centrada(
            new Firmante(a.Notario.Nombre.ToUpperInvariant(), "Notario Público"), espacioDespues: 48));

        panel.Children.Add(FinDelActo(paginasTexto, conTablaDeCuotas));
        return panel;
    }

    /// <summary>
    /// La constancia de que el contrato termina en las firmas (pedido del
    /// cliente 2026-09-12). Cierra la puerta a que alguien escriba algo en el
    /// blanco que queda debajo y lo haga pasar por parte del acta.
    ///
    /// El número de hojas se completa después de paginar (ver
    /// <see cref="FijarFirmasEnSegundaHoja"/>): hasta no paginar no se sabe.
    /// </summary>
    private static UIElement FinDelActo(Run paginasTexto, bool conTablaDeCuotas)
    {
        var panel = new StackPanel();

        // "FIN DEL ACTO" entre dos reglas doradas, el mismo acento del encabezado
        var vineta = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        vineta.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        vineta.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        vineta.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var reglaIzq = new Border { Height = 1.2, Background = BrushOro, VerticalAlignment = VerticalAlignment.Center };
        var reglaDer = new Border { Height = 1.2, Background = BrushOro, VerticalAlignment = VerticalAlignment.Center };
        var rotulo = new TextBlock
        {
            Text = "FIN DEL ACTO",
            FontFamily = Fuente,
            FontSize = 10.5,
            FontWeight = FontWeights.Bold,
            Foreground = BrushNavy,
            Margin = new Thickness(14, 0, 14, 0)
        };
        Grid.SetColumn(reglaIzq, 0);
        Grid.SetColumn(rotulo, 1);
        Grid.SetColumn(reglaDer, 2);
        vineta.Children.Add(reglaIzq);
        vineta.Children.Add(rotulo);
        vineta.Children.Add(reglaDer);
        panel.Children.Add(vineta);

        var texto = new TextBlock
        {
            FontFamily = Fuente,
            FontSize = 10,
            Foreground = TintaSuave,
            TextAlignment = TextAlignment.Justify,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 16
        };
        texto.Inlines.Add(new Run("Hasta aquí el presente acto de pagaré notarial, que consta de "));
        texto.Inlines.Add(paginasTexto);
        texto.Inlines.Add(new Run(
            ", todas numeradas al pie. Después de las firmas que anteceden no existe texto, " +
            "cláusula, enmienda ni anotación alguna que forme parte de este documento; cualquier " +
            "agregado posterior, sea manuscrito o impreso, carece de validez y no obliga a las partes."));
        if (conTablaDeCuotas)
            texto.Inlines.Add(new Run(
                " El cuadro de pagos que se anexa a continuación solo detalla el calendario acordado en " +
                "la cláusula PRIMERO."));
        panel.Children.Add(texto);
        return panel;
    }

    /// <summary>
    /// Garantiza que el cierre y las firmas queden en la segunda hoja o más
    /// adelante, nunca en la primera, y escribe cuántas hojas tiene el acta.
    ///
    /// Se pagina de verdad para saberlo. Si toda el acta entra en una sola
    /// hoja (sin garantía ni testigos cargados, por ejemplo), el cierre se
    /// manda a la segunda. Si ya pasa de una, el bloque indivisible cae solo
    /// donde corresponde y no se fuerza nada: un salto forzado ahí dejaría una
    /// hoja casi en blanco.
    ///
    /// Se llama ANTES de agregar el cuadro de pagos del combinado, así que la
    /// cuenta es solo la del acta.
    /// </summary>
    private static void FijarFirmasEnSegundaHoja(FlowDocument doc, BlockUIContainer cierre, Run paginasTexto)
    {
        paginasTexto.Text = TextoHojas(2);
        if (DocumentoImprimible.ContarPaginas(doc) <= 1)
            cierre.BreakPageBefore = true;

        // "dos" y "tres" no miden lo mismo y en teoría eso podría mover el
        // corte; se confirma con el número real.
        var hojas = DocumentoImprimible.ContarPaginas(doc);
        paginasTexto.Text = TextoHojas(hojas);
        var confirmadas = DocumentoImprimible.ContarPaginas(doc);
        if (confirmadas != hojas)
            paginasTexto.Text = TextoHojas(confirmadas);
    }

    private static string TextoHojas(int hojas) =>
        $"{NumeroALetras.ConCifraDosDigitos(hojas, capitalizar: false, genero: NumeroALetras.GeneroPalabra.Femenino)} " +
        (hojas == 1 ? "hoja" : "hojas");

    private static Table TablaCuotas(PagareImpreso p)
    {
        var tabla = new Table { CellSpacing = 0, Margin = new Thickness(0) };
        tabla.Columns.Add(new TableColumn { Width = new GridLength(50) });
        tabla.Columns.Add(new TableColumn { Width = new GridLength(150) });
        tabla.Columns.Add(new TableColumn { Width = new GridLength(150) });

        var grupo = new TableRowGroup();
        var cab = new TableRow { Background = new SolidColorBrush(Color.FromRgb(0xF2, 0xF2, 0xF2)) };
        cab.Cells.Add(CeldaTabla("#", FontWeights.SemiBold));
        cab.Cells.Add(CeldaTabla("Vencimiento", FontWeights.SemiBold));
        cab.Cells.Add(CeldaTabla("Cuota", FontWeights.SemiBold, TextAlignment.Right));
        grupo.Rows.Add(cab);

        foreach (var c in p.Cuotas)
        {
            var fila = new TableRow();
            fila.Cells.Add(CeldaTabla(c.Numero.ToString(CulturaRd), FontWeights.Normal));
            fila.Cells.Add(CeldaTabla(c.FechaTexto, FontWeights.Normal));
            fila.Cells.Add(CeldaTabla(c.Cuota.ToString("N2", CulturaRd), FontWeights.Normal,
                TextAlignment.Right));
            grupo.Rows.Add(fila);
        }

        tabla.RowGroups.Add(grupo);
        return tabla;
    }

    private static TableCell CeldaTabla(string texto, FontWeight peso,
        TextAlignment alineacion = TextAlignment.Left) =>
        new(new Paragraph(new Run(texto))
        {
            FontWeight = peso,
            FontSize = 11,
            Margin = new Thickness(0),
            TextAlignment = alineacion
        })
        {
            Padding = new Thickness(6, 4, 6, 4),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0xCC, 0xCC, 0xCC)),
            BorderThickness = new Thickness(0, 0, 0, 0.5)
        };
}
