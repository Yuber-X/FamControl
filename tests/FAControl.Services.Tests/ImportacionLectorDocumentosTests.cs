using FluentAssertions;
using FAControl.Models;
using FAControl.Services;
using FAControl.Services.Importacion;

namespace FAControl.Services.Tests;

/// <summary>
/// Los cuatro papeles reales del cliente (Active\FamControl\Old), con los mismos
/// formatos, etiquetas y ERRORES, pero con personas y cédulas inventadas: los
/// datos reales de clientes no van al repositorio.
///
/// Cada trampa de acá existió en el papel real y en julio se encontró a mano
/// (informe FAControl_CarteraReal_Informe_v1_2026-07-30). Ahora la tiene que
/// marcar el importador solo.
/// </summary>
public class ImportacionLectorDocumentosTests
{
    private static readonly IReadOnlySet<string> NadaConfirmado = new HashSet<string>();

    private const string Cartera = """
        Datos del cliente que tiene deuda con nosotros

        Nombre Pedro Antonio Almanzar
        Cédula 001-0000000-9
        Residencia Villa Real, La Vega
        Celular 809-555-0101
        Capital RD$150,000.00
        Porcentaje 3% mensual
        Fecha del préstamo 2 de junio de 2026
        Fecha de pago 2 de julio de 2026
        Cuotas 18
        Interés RD$4,500.00
        Abono a capital RD$8,333.00
        Total a pagar RD$12,833.00
        Primer pago 2 de julio de 2026
        Monto del primer pago RD$12,833.00
        Garantia  Automovil Suzuki
        Tipo de prestamos  A REDICTO


        Nombre Ramon
        Cédula 402-0000000-4      (comerciante)
        Residencia Constanza
        Celular 829-555-0202
        Capital RD$ 400,000.00
        Porcentaje 2% mensual
        Fecha del préstamo 24 diciembre   2025
        Fecha de pago 1 primero de cada mes
        Cuotas abierto
        Interés RD$16,000
        Abono a capital RD$  0
        Total a pagar RD$ 16,000

        24 febrero 16,000
        24 marzo 16,000
        Primer pago  24 enero DE 2026
        Monto del primer pago 16,000
        Garantia  Yippeta tacoma
        Tipo de prestamos  ABIERTO

        Nombre  Luisa mercedes
        Cédula
        Residencia Bonao
        Celular 1649-342-6206
        Capital RD$ 1,00,000.00
        Porcentaje 2% mensual
        Fecha del préstamo 18 diciembre 2025
        Fecha de pago 18 de cada mes
        Cuotas abierto
        Interés RD$ 20,000
        Abono a capital RD$ abierto
        Total a pagar RD$16,5000
        Garantia  Casa
        Tipo de prestamos  Amortizado
        """;

    [Fact]
    public void La_cartera_en_fichas_trae_tres_clientes_con_sus_prestamos()
    {
        var r = LectorDocumentos.Leer(Cartera, desdeOcr: false, "cartera.pdf");

        r.Tipo.Should().Be(TipoDocumentoImportado.FichasDeClientes);
        r.Fichas.Should().HaveCount(3);

        var pedro = r.Fichas[0];
        pedro.Cliente.Nombre.Should().Be("Pedro Antonio");
        pedro.Cliente.Apellido.Should().Be("Almanzar");
        pedro.Cliente.Telefono.Should().Be("809-555-0101");
        var p = pedro.Prestamos.Single();
        p.Capital.Should().Be(150_000m);
        p.TasaMensual.Should().Be(3m);
        p.Cuotas.Should().Be(18);
        p.Metodo.Should().Be(MetodoAmortizacion.CuotaFija, "\"A REDICTO\" es interés fijo dominicano");
        p.FechaPrestamo.Should().Be(new DateOnly(2026, 6, 2));
        p.PrimerPago.Should().Be(new DateOnly(2026, 7, 2));
        p.Garantia.Should().Be("Automovil Suzuki");
    }

    [Fact]
    public void Un_prestamo_limpio_no_tiene_nada_que_confirmar_salvo_el_nombre_largo()
    {
        var pedro = LectorDocumentos.Leer(Cartera, false, "cartera.pdf").Fichas[0];

        ValidadorImportacion.ValidarPrestamo(pedro.Prestamos[0], false, NadaConfirmado)
            .Should().BeEmpty("interés, abono y cuota cuadran con capital, tasa y cuotas");

        ValidadorImportacion.ValidarCliente(pedro.Cliente, pedro.AvisosDelCliente, false, NadaConfirmado)
            .Where(h => h.Bloquea).Select(h => h.Campo)
            .Should().BeEquivalentTo([CamposImportacion.Apellido],
                "con tres palabras no se sabe dónde termina el nombre");
    }

    [Fact]
    public void La_tasa_que_no_cuadra_con_el_interes_se_marca_en_tasa_y_capital()
    {
        var ramon = LectorDocumentos.Leer(Cartera, false, "cartera.pdf").Fichas[1];
        var p = ramon.Prestamos.Single();

        p.Metodo.Should().Be(MetodoAmortizacion.SoloInteres);
        p.Cuotas.Should().Be(LectorDocumentos.PlazoAbiertoPorDefecto);

        var h = ValidadorImportacion.ValidarPrestamo(p, false, NadaConfirmado);
        h.Should().Contain(x => x.Campo == CamposImportacion.Tasa && x.Mensaje.Contains("4%"),
            "el 2% de 400,000 es 8,000 y el papel cobra 16,000: cuadra con un 4%");
        h.Should().Contain(x => x.Campo == CamposImportacion.Capital && x.Mensaje.Contains("800,000"));
        p.Notas.Should().Contain("24 febrero 16,000", "los pagos anotados no se pierden: van a las notas");
    }

    [Fact]
    public void Solo_con_nombre_pide_apellido_y_sin_cedula_la_pide()
    {
        var ramon = LectorDocumentos.Leer(Cartera, false, "cartera.pdf").Fichas[1];
        ramon.Cliente.Apellido.Should().BeNull();
        ramon.Cliente.Observaciones.Should().Be("comerciante");

        var luisa = LectorDocumentos.Leer(Cartera, false, "cartera.pdf").Fichas[2];
        var h = ValidadorImportacion.ValidarCliente(luisa.Cliente, luisa.AvisosDelCliente, false, NadaConfirmado);
        h.Should().Contain(x => x.Campo == CamposImportacion.Cedula && x.Nivel == NivelHallazgo.Falta);
        h.Should().Contain(x => x.Campo == CamposImportacion.Telefono && x.Nivel == NivelHallazgo.Advertencia);

        var hRamon = ValidadorImportacion.ValidarCliente(ramon.Cliente, ramon.AvisosDelCliente, false, NadaConfirmado);
        hRamon.Should().Contain(x => x.Campo == CamposImportacion.Apellido && x.Nivel == NivelHallazgo.Falta);
    }

    [Fact]
    public void El_capital_con_separadores_raros_y_el_tipo_que_se_contradice_se_avisan()
    {
        var luisa = LectorDocumentos.Leer(Cartera, false, "cartera.pdf").Fichas[2];
        var p = luisa.Prestamos.Single();
        var h = ValidadorImportacion.ValidarPrestamo(p, false, NadaConfirmado);

        h.Should().Contain(x => x.Campo == CamposImportacion.Capital && x.Mensaje.Contains("separadores"));
        h.Should().Contain(x => x.Campo == CamposImportacion.Metodo && x.Mensaje.Contains("Amortizado"));
        h.Should().Contain(x => x.Campo == CamposImportacion.PrimerPago,
            "no hay fecha del primer pago: se calcula por el día 18 y se pide confirmar");
        p.PrimerPago.Should().Be(new DateOnly(2026, 1, 18));
    }

    [Fact]
    public void Confirmar_un_campo_apaga_sus_advertencias_pero_no_lo_que_falta()
    {
        var luisa = LectorDocumentos.Leer(Cartera, false, "cartera.pdf").Fichas[2];
        var p = luisa.Prestamos.Single();

        var confirmados = new HashSet<string> { CamposImportacion.Capital, CamposImportacion.Metodo,
            CamposImportacion.PrimerPago, CamposImportacion.Cuotas, CamposImportacion.Tasa };
        ValidadorImportacion.ValidarPrestamo(p, false, confirmados).Should().BeEmpty();

        var hc = ValidadorImportacion.ValidarCliente(luisa.Cliente, luisa.AvisosDelCliente, false,
            new HashSet<string> { CamposImportacion.Cedula, CamposImportacion.Telefono });
        hc.Should().Contain(x => x.Campo == CamposImportacion.Cedula && x.Nivel == NivelHallazgo.Falta,
            "una cédula vacía no se confirma: se llena");
    }

    [Fact]
    public void Leido_de_una_foto_todo_numero_se_confirma_aunque_se_haya_leido_limpio()
    {
        var pedro = LectorDocumentos.Leer(Cartera, desdeOcr: true, "foto.jpg").Fichas[0];
        var h = ValidadorImportacion.ValidarPrestamo(pedro.Prestamos[0], true, NadaConfirmado);

        h.Select(x => x.Campo).Should().Contain([CamposImportacion.Capital, CamposImportacion.Tasa,
            CamposImportacion.Cuotas, CamposImportacion.PrimerPago]);
        ValidadorImportacion.SePuedeRegistrar(h).Should().BeFalse();

        var todo = new HashSet<string> { CamposImportacion.Capital, CamposImportacion.Tasa, CamposImportacion.Cuotas,
            CamposImportacion.PrimerPago, CamposImportacion.FechaPrestamo };
        ValidadorImportacion.SePuedeRegistrar(ValidadorImportacion.ValidarPrestamo(pedro.Prestamos[0], true, todo))
            .Should().BeTrue();
    }

    // ------------------------------------------------------------------

    private const string Notarial = """
        PAGARE NOTARIAL
        Acto No. ______.      Folio No. ______.
        En la Ciudad, Municipio y Provincia de La Vega, República Dominicana, a los Tres (3) días del mes de abril del año Dos Mil Veintiséis (2026). Por ante mí DR. CARLOS NOTARIO PRUEBA, abogado notario público, Titular de la Cédula de Identidad y Electoral No. 047-0000000-5, con domicilio profesional abierto en la calle Uno No. 1; Comparecieron libre y voluntariamente, el señor MANUEL DE PRUEBA, dominicano, mayor de edad, soltero, comerciante, portador de la cédula de identidad No. 001-0000000-9, domiciliado y residente en la calle Hermanos Estrella numero 4 de esta ciudad, quien me manifestó para que lo haga constar en el presente acto lo siguiente: PRIMERO: Que reconoce que adeuda y pagará a la entidad comercial FAMILIA ALMONTE AUTO IMPORT, S.R.L., representada por la señora REPRESENTANTE DE PRUEBA, portadora de la cédula No. 402-0000000-9, la suma de DOSCIENTOS CINCUENTA MIL PESOS DOMINICANO  (RD$250,000.00), DINERO que EL DEUDOR afirma haber recibido, EL DEUDOR se compromete a pagar en un plazo de Dos (02) años, de la manera siguiente: en Veinticuatro (24) cuotas mensuales, por la suma de DIECIOCHO MIL CIENTO DIECISIETE (18,117,00) pesos por concepto de intereses y capital, calculado a una taza de un Cinco (05%) de interés mensual, iniciando los pagos  en fecha Tres (3) del mes de Mayo del año 2026, SEGUNDO: Queda entendido. CUARTO: EL DEUDOR pone como GARANTIA: UN SOLAR DE 200M2 EN LA VEGA. Por lo que EL DEUDOR AUTORIZA.
        """;

    [Fact]
    public void El_pagare_notarial_trae_al_deudor_y_no_confunde_la_cedula_del_notario()
    {
        var r = LectorDocumentos.Leer(Notarial, false, "notarial.docx");
        r.Tipo.Should().Be(TipoDocumentoImportado.PagareNotarial);

        var f = r.Fichas.Single();
        f.Cliente.Nombre.Should().Be("Manuel De");
        f.Cliente.Cedula.Should().Be("001-0000000-9", "la del notario y la de la representante no son del deudor");
        f.Cliente.Direccion.Should().StartWith("la calle Hermanos Estrella");

        var p = f.Prestamos.Single();
        p.Capital.Should().Be(250_000m);
        p.Cuotas.Should().Be(24);
        p.TasaMensual.Should().Be(5m);
        p.CuotaAnotada.Should().Be(18_117.00m);
        p.PrimerPago.Should().Be(new DateOnly(2026, 5, 3));
        p.FechaPrestamo.Should().Be(new DateOnly(2026, 4, 3));
        p.Metodo.Should().Be(MetodoAmortizacion.Frances,
            "250,000 al 5% en 24 da 18,117.40 en francés y 22,916.67 en interés fijo");
        p.Garantia.Should().Be("UN SOLAR DE 200M2 EN LA VEGA");
    }

    // ------------------------------------------------------------------

    [Fact]
    public void El_pagare_simple_deduce_metodo_y_tasa_de_la_tabla()
    {
        var tabla = new AmortizacionService().Calcular(new ParametrosAmortizacion(
            100_000m, 3m, 12, Modalidad.Mensual, MetodoAmortizacion.Frances, new DateOnly(2025, 8, 5)));
        var filas = string.Join("\n", tabla.Select(c =>
            $"  {c.NumeroCuota}   {c.FechaVencimiento:dd-MM-yyyy}  {c.MontoTotal:0.00}"));
        var texto = $"""
            familiaautoimport
            Pagaré
            Yo, Ana Prueba Gomez, cédula #00100000009 debo pagar a marleny de prueba la suma de $R.D 100000.00 como se detalla a continuación:
              #   Fecha   Cuota
            {filas}
            En caso de incumplimiento con el presente préstamo quedan afectados todos mis bienes.
            """;

        var r = LectorDocumentos.Leer(texto, false, "Pagaré.pdf");
        r.Tipo.Should().Be(TipoDocumentoImportado.Pagare);
        var f = r.Fichas.Single();
        f.Cliente.Cedula.Should().Be("001-0000000-9");
        f.Cliente.Direccion.Should().BeNull("el pagaré no trae la dirección: la llena el usuario");

        var p = f.Prestamos.Single();
        p.Capital.Should().Be(100_000m);
        p.Cuotas.Should().Be(12);
        p.PrimerPago.Should().Be(new DateOnly(2025, 8, 5));
        p.Metodo.Should().Be(MetodoAmortizacion.Frances);
        p.TasaMensual.Should().BeApproximately(3m, 0.001m);
        p.AvisosDeLectura.Should().Contain(h => h.Campo == CamposImportacion.Tasa,
            "una tasa calculada siempre se confirma");
    }

    [Fact]
    public void La_tabla_de_amortizacion_trae_solo_el_prestamo_y_el_cliente_queda_por_llenar()
    {
        const string texto = """
            Tabla de Amortización
            Monto del préstamo: RD$150,000
            Interés: 5% mensual
            Plazo: 18 meses (6 meses de interés fijo y 12 meses amortizando capital)
            Mes Saldo inicial Interés Abono a capital Pago total Saldo final
            """;

        var r = LectorDocumentos.Leer(texto, true, "tabla.jpeg");
        r.Tipo.Should().Be(TipoDocumentoImportado.TablaAmortizacion);

        var f = r.Fichas.Single();
        f.Cliente.EstaVacio.Should().BeTrue();
        ValidadorImportacion.ValidarCliente(f.Cliente, f.AvisosDelCliente, true, NadaConfirmado)
            .Where(h => h.Nivel == NivelHallazgo.Falta && h.Bloquea).Select(h => h.Campo)
            .Should().BeEquivalentTo([CamposImportacion.Nombre, CamposImportacion.Apellido, CamposImportacion.Cedula]);

        var p = f.Prestamos.Single();
        p.Capital.Should().Be(150_000m);
        p.TasaMensual.Should().Be(5m);
        p.Cuotas.Should().Be(18);
        p.Metodo.Should().Be(MetodoAmortizacion.CapitalDiferido);
        p.CuotaInicioCapital.Should().Be(7);
    }

    [Fact]
    public void Un_segundo_nombre_no_se_toma_callado_como_apellido()
    {
        var (nombre, apellido, duda) = LectorDocumentos.PartirNombre("Miguel angel");
        nombre.Should().Be("Miguel");
        apellido.Should().Be("Angel");
        duda.Should().Contain("nombre", "en el papel real \"Miguel angel\" no traía apellido");
    }

    [Fact]
    public void La_garantia_termina_donde_empieza_la_autorizacion_y_la_duda_de_la_cuota_se_confirma_en_metodo()
    {
        var texto = Notarial.Replace("GARANTIA: UN SOLAR DE 200M2 EN LA VEGA. Por lo que",
                                     "GARANTIA: UN SOLAR DE 200M2 EN LA VEGA, por lo que");
        var p = LectorDocumentos.Leer(texto, false, "notarial.docx").Fichas.Single().Prestamos.Single();

        p.Garantia.Should().Be("UN SOLAR DE 200M2 EN LA VEGA");
        p.AvisosDeLectura.Should().Contain(h => h.Campo == CamposImportacion.Metodo && h.Mensaje.Contains("18,117,00"),
            "la duda tiene que caer en un campo que se ve en pantalla, o no habría cómo confirmarla");
    }

    [Fact]
    public void Una_tasa_redondeada_que_no_reproduce_la_cuota_del_documento_se_avisa()
    {
        // Pagaré real: 350,000 en 48 cuotas de 10,499.79. Con 1.6% la cuota da
        // 10,502.02 — 2.23 de diferencia. Antes pasaba por la tolerancia del 0.1%.
        var p = new PrestamoLeido
        {
            Capital = 350_000m, TasaMensual = 1.6m, Cuotas = 48, Metodo = MetodoAmortizacion.Frances,
            Modalidad = Modalidad.Mensual, PrimerPago = new DateOnly(2025, 8, 5), CuotaAnotada = 10_499.79m
        };
        ValidadorImportacion.ValidarPrestamo(p, false, NadaConfirmado)
            .Should().Contain(h => h.Campo == CamposImportacion.Metodo && h.Mensaje.Contains("10,499.79"));
    }

    [Fact]
    public void Un_documento_con_solo_datos_del_cliente_llena_el_cliente_y_deja_el_prestamo_libre()
    {
        const string texto = """
            Datos del cliente
            Nombre Carmen Rosa Perez
            Cédula 001-0000000-9
            Residencia Calle Duarte 12, La Vega
            Celular 829-555-0303
            """;

        var r = LectorDocumentos.Leer(texto, false, "cliente.docx");
        r.Tipo.Should().Be(TipoDocumentoImportado.FichasDeClientes);

        var f = r.Fichas.Single();
        f.Cliente.Cedula.Should().Be("001-0000000-9");
        f.Cliente.Direccion.Should().Be("Calle Duarte 12, La Vega");
        var p = f.Prestamos.Single();
        p.EstaVacio.Should().BeTrue();

        ValidadorImportacion.ValidarPrestamo(p, false, NadaConfirmado)
            .Where(h => h.Nivel == NivelHallazgo.Falta).Select(h => h.Campo)
            .Should().Contain([CamposImportacion.Capital, CamposImportacion.Tasa, CamposImportacion.Cuotas,
                CamposImportacion.Metodo, CamposImportacion.PrimerPago]);
    }

    [Fact]
    public void Un_nombre_suelto_sin_mas_datos_no_es_un_cliente()
    {
        var accion = () => LectorDocumentos.Leer("Informe mensual\nNombre del reporte: Cartera\nPágina 1 de 3", false, "x.docx");
        accion.Should().Throw<DocumentoNoReconocidoException>();
    }

    [Fact]
    public void Un_documento_sin_prestamos_explica_que_se_puede_leer()
    {
        var accion = () => LectorDocumentos.Leer(
            "Resumen de Transacciones, Interés Extraído y Capital Neto\nFECHA DEPOSITO 19-12-25 37,500", false, "x.jpg");
        accion.Should().Throw<DocumentoNoReconocidoException>().WithMessage("*plantilla de Excel*");
    }
}
