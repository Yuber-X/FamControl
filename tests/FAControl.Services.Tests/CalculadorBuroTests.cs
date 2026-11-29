using FAControl.Models;
using FAControl.Services;
using FluentAssertions;

namespace FAControl.Services.Tests;

/// <summary>
/// Los cortes que se prueban acá salen del instructivo de Equifax
/// ("INSTRUCTIVO PARA COMPLETAR DATA DE PRESTAMOS-V2", 2026-10-23), no de
/// una preferencia nuestra. Si alguno cambia, cambia porque el buró lo
/// cambió, y entonces hay que tocar el documento y el test juntos.
/// </summary>
public class CalculadorBuroTests
{
    private static readonly DateOnly Corte = new(2026, 11, 29);

    // -------------------------------------------------------------
    // Armadores
    // -------------------------------------------------------------

    private static CuotaParaBuro Cuota(int diasAntesDelCorte, decimal monto, decimal pagado = 0m,
        EstadoCuota estado = EstadoCuota.Pendiente, decimal? capital = null, decimal capitalPagado = 0m)
        => new(
            FechaVencimiento: Corte.AddDays(-diasAntesDelCorte),
            MontoTotal: monto,
            MontoPagado: pagado,
            Capital: capital ?? monto,
            CapitalPagado: capitalPagado,
            Estado: estado);

    private static PrestamoParaBuro Prestamo(
        IReadOnlyList<CuotaParaBuro> cuotas,
        EstadoPrestamo estado = EstadoPrestamo.Activo,
        DatosBuroCliente? buro = null,
        TipoPrestamoBuro? tipo = TipoPrestamoBuro.Consumo,
        Modalidad modalidad = Modalidad.Mensual)
        => new(
            PrestamoId: 1,
            ClienteId: 7,
            Cedula: "001-1234567-8",
            Nombre: "Dionicia",
            Apellido: "Lagares Sanchez",
            Telefono: "809-555-0100",
            Direccion: "Calle Duarte 15",
            Buro: buro ?? new DatosBuroCliente(),
            Codigo: "P-0004",
            MontoCapital: 100_000m,
            Moneda: "DOP",
            TasaInteres: 5m,
            PlazoCuotas: cuotas.Count,
            Modalidad: modalidad,
            FechaInicio: Corte.AddMonths(-6),
            FechaPrestamo: Corte.AddMonths(-6).AddDays(-3),
            Estado: estado,
            TipoBuro: tipo,
            Reestructurado: false,
            FechaUltimoPago: Corte.AddDays(-10),
            MontoUltimoPago: 8_000m,
            Cuotas: cuotas);

    // -------------------------------------------------------------
    // ESTATUS (instructivo págs. 5 y 6)
    // -------------------------------------------------------------

    [Theory]
    [InlineData(0, EstatusCuentaBuro.Normal)]      // al día
    [InlineData(1, EstatusCuentaBuro.Atraso)]      // primer día de atraso
    [InlineData(90, EstatusCuentaBuro.Atraso)]     // último día del tramo A
    [InlineData(91, EstatusCuentaBuro.Legal)]      // primer día de L
    [InlineData(120, EstatusCuentaBuro.Legal)]     // último día de L
    [InlineData(121, EstatusCuentaBuro.Castigado)] // primer día de C
    [InlineData(400, EstatusCuentaBuro.Castigado)]
    public void El_estatus_respeta_los_cortes_en_dias_del_instructivo(int dias, EstatusCuentaBuro esperado)
    {
        CalculadorBuro.Estatus(EstadoPrestamo.Activo, montoAdeudado: 50_000m, diasAtraso: dias)
            .Should().Be(esperado);
    }

    [Fact]
    public void Un_prestamo_sin_capital_pendiente_es_saldado_aunque_siga_marcado_activo()
    {
        CalculadorBuro.Estatus(EstadoPrestamo.Activo, montoAdeudado: 0m, diasAtraso: 200)
            .Should().Be(EstatusCuentaBuro.Saldado);
    }

    [Fact]
    public void Un_prestamo_cancelado_con_capital_sin_recuperar_se_reporta_castigado()
    {
        // Reportarlo "saldado" le limpiaria el historial a quien dejo de pagar.
        CalculadorBuro.Estatus(EstadoPrestamo.Cancelado, montoAdeudado: 40_000m, diasAtraso: 0)
            .Should().Be(EstatusCuentaBuro.Castigado);

        CalculadorBuro.Estatus(EstadoPrestamo.Cancelado, montoAdeudado: 0m, diasAtraso: 0)
            .Should().Be(EstatusCuentaBuro.Saldado);
    }

    // -------------------------------------------------------------
    // PERIODOS DE ATRASO (instructivo págs. 9 a 11)
    // -------------------------------------------------------------

    [Theory]
    [InlineData(0, null)]
    [InlineData(1, 1)]     // 1 a 30 días
    [InlineData(30, 1)]
    [InlineData(31, 2)]    // 31 a 60
    [InlineData(60, 2)]
    [InlineData(90, 3)]    // 61 a 90
    [InlineData(91, 4)]    // 91 a 120 → Legal
    [InlineData(120, 4)]
    [InlineData(121, 5)]   // 121 en adelante → Castigado
    [InlineData(271, 10)]
    [InlineData(300, 10)]
    [InlineData(1500, 10)] // más de 4 años sigue cayendo en la décima
    public void Cada_tramo_de_30_dias_cae_en_su_columna(int dias, int? esperado)
    {
        CalculadorBuro.Periodo(dias).Should().Be(esperado);
    }

    [Fact]
    public void El_periodo_de_atraso_concuerda_con_el_estatus_que_le_toca()
    {
        // El instructivo asigna cada columna a un estatus: 1-3 Atraso,
        // 4 Legal, 5-10 Castigado. Si los dos cálculos se desincronizaran,
        // el buró rechazaría el registro por incoherente.
        foreach (var dias in Enumerable.Range(1, 400))
        {
            var periodo = CalculadorBuro.Periodo(dias)!.Value;
            var estatus = CalculadorBuro.Estatus(EstadoPrestamo.Activo, 50_000m, dias);

            var esperado = periodo switch
            {
                <= 3 => EstatusCuentaBuro.Atraso,
                4 => EstatusCuentaBuro.Legal,
                _ => EstatusCuentaBuro.Castigado
            };
            estatus.Should().Be(esperado, $"con {dias} días de atraso el período es {periodo}");
        }
    }

    // -------------------------------------------------------------
    // DIAS EN ATRASO
    // -------------------------------------------------------------

    [Fact]
    public void Los_dias_de_atraso_se_cuentan_desde_la_cuota_impaga_mas_vieja()
    {
        var cuotas = new[]
        {
            Cuota(diasAntesDelCorte: 95, monto: 8_000m),  // la más vieja sin pagar
            Cuota(diasAntesDelCorte: 65, monto: 8_000m),
            Cuota(diasAntesDelCorte: 35, monto: 8_000m)
        };

        CalculadorBuro.DiasEnAtraso(cuotas, Corte).Should().Be(95);
    }

    [Fact]
    public void Una_cuota_vieja_ya_pagada_no_cuenta_como_atraso()
    {
        var cuotas = new[]
        {
            Cuota(200, 8_000m, pagado: 8_000m, estado: EstadoCuota.Pagada),
            Cuota(40, 8_000m)
        };

        CalculadorBuro.DiasEnAtraso(cuotas, Corte).Should().Be(40);
    }

    [Fact]
    public void Una_cuota_que_todavia_no_vence_no_genera_atraso()
    {
        var cuotas = new[] { Cuota(diasAntesDelCorte: -15, monto: 8_000m) };

        CalculadorBuro.DiasEnAtraso(cuotas, Corte).Should().Be(0);
    }

    // -------------------------------------------------------------
    // MONTOS
    // -------------------------------------------------------------

    [Fact]
    public void El_monto_adeudado_es_capital_y_no_capital_con_los_intereses_por_venir()
    {
        // Mismo criterio que el recibo desde la 2.7.3: en el P-0031 el saldo
        // con intereses decía 1,843,086 sobre un préstamo de 1,102,126.
        var cuotas = new[]
        {
            Cuota(30, monto: 9_000m, capital: 5_000m),   // 4,000 de interés
            Cuota(0, monto: 9_000m, capital: 5_000m),
            Cuota(-30, monto: 9_000m, capital: 5_000m)
        };

        CalculadorBuro.MontoAdeudado(cuotas).Should().Be(15_000m);
    }

    [Fact]
    public void El_capital_ya_abonado_baja_el_monto_adeudado()
    {
        var cuotas = new[] { Cuota(0, monto: 9_000m, capital: 5_000m, capitalPagado: 2_000m) };

        CalculadorBuro.MontoAdeudado(cuotas).Should().Be(3_000m);
    }

    [Fact]
    public void El_total_en_atraso_suma_solo_lo_vencido_y_sin_cobrar()
    {
        var cuotas = new[]
        {
            Cuota(60, monto: 9_000m),                      // vencida entera
            Cuota(30, monto: 9_000m, pagado: 4_000m),      // vencida a medias → 5,000
            Cuota(-30, monto: 9_000m)                      // no vencida: no entra
        };

        CalculadorBuro.TotalEnAtraso(cuotas, Corte).Should().Be(14_000m);
    }

    [Fact]
    public void Con_estatus_normal_el_total_en_atraso_sale_en_cero()
    {
        // El instructivo (pág. 6) lo prohíbe expresamente: "No puede poseer
        // montos en el campo TOTAL DE ATRASO Y PERIODO DE ATRASO".
        var fila = CalculadorBuro.ArmarFila(
            Prestamo([Cuota(-30, monto: 9_000m, capital: 5_000m)]), Corte);

        fila.Estatus.Should().Be(EstatusCuentaBuro.Normal);
        fila.TotalAtraso.Should().Be(0m);
        fila.PeriodoAtraso.Should().BeNull();
    }

    [Fact]
    public void Un_prestamo_saldado_no_reporta_monto_adeudado_ni_atrasos()
    {
        var cuotas = new[]
        {
            Cuota(60, 9_000m, pagado: 9_000m, estado: EstadoCuota.Pagada, capital: 5_000m, capitalPagado: 5_000m),
            Cuota(30, 9_000m, pagado: 9_000m, estado: EstadoCuota.Pagada, capital: 5_000m, capitalPagado: 5_000m)
        };

        var fila = CalculadorBuro.ArmarFila(Prestamo(cuotas, EstadoPrestamo.Pagado), Corte);

        fila.Estatus.Should().Be(EstatusCuentaBuro.Saldado);
        fila.MontoAdeudado.Should().Be(0m);
        fila.TotalAtraso.Should().Be(0m);
        fila.PeriodoAtraso.Should().BeNull();
    }

    [Fact]
    public void La_cuota_pactada_es_la_que_mas_se_repite_no_la_del_ajuste_final()
    {
        var cuotas = new[]
        {
            Cuota(60, 8_461.91m), Cuota(30, 8_461.91m), Cuota(0, 8_461.91m),
            Cuota(-30, 8_461.87m)   // última con el ajuste de centavos
        };

        CalculadorBuro.CuotaPactada(cuotas).Should().Be(8_461.91m);
    }

    // -------------------------------------------------------------
    // FORMA DE PAGO
    // -------------------------------------------------------------

    [Theory]
    [InlineData(Modalidad.Diaria, "DIARIO")]
    [InlineData(Modalidad.Semanal, "SEMANAL")]
    [InlineData(Modalidad.Quincenal, "QUINCENAL")]
    [InlineData(Modalidad.Mensual, "MENSUAL")]
    public void La_forma_de_pago_usa_las_palabras_del_instructivo(Modalidad modalidad, string esperado)
    {
        CalculadorBuro.FormaPago(modalidad).Should().Be(esperado);
    }

    // -------------------------------------------------------------
    // Empresas
    // -------------------------------------------------------------

    [Fact]
    public void Una_empresa_reporta_su_razon_social_y_deja_apellidos_en_blanco()
    {
        var buro = new DatosBuroCliente(TipoEntidad: TipoEntidadBuro.Empresa);
        var fila = CalculadorBuro.ArmarFila(Prestamo([Cuota(-30, 9_000m)], buro: buro), Corte);

        fila.TipoEntidad.Should().Be(TipoEntidadBuro.Empresa);
        fila.Apellidos.Should().BeEmpty();
        fila.Sexo.Should().Be(SexoPersona.NoIndicado);
        fila.EstadoCivil.Should().BeNull();
    }

    [Fact]
    public void A_una_empresa_no_se_le_reclaman_los_datos_de_persona_fisica()
    {
        var buro = new DatosBuroCliente(TipoEntidad: TipoEntidadBuro.Empresa);
        var faltantes = CalculadorBuro.Revisar(Prestamo([Cuota(-30, 9_000m)], buro: buro)).ToList();

        faltantes.Should().NotContain(f => f.Campo == "Sexo");
        faltantes.Should().NotContain(f => f.Campo == "Estado civil");
        faltantes.Should().NotContain(f => f.Campo == "Apellidos");
    }

    // -------------------------------------------------------------
    // Lo que falta
    // -------------------------------------------------------------

    [Fact]
    public void Sin_tipo_de_prestamo_el_registro_queda_bloqueado()
    {
        var faltantes = CalculadorBuro.Revisar(Prestamo([Cuota(-30, 9_000m)], tipo: null)).ToList();

        faltantes.Should().ContainSingle(f => f.Campo.StartsWith("Tipo de préstamo") && f.Bloqueante);
    }

    [Fact]
    public void Los_datos_demograficos_que_faltan_no_bloquean_el_reporte()
    {
        var faltantes = CalculadorBuro.Revisar(Prestamo([Cuota(-30, 9_000m)])).ToList();

        faltantes.Where(f => f.Bloqueante).Should().BeEmpty();
        faltantes.Should().Contain(f => f.Campo == "Sexo" && !f.Bloqueante);
        faltantes.Should().Contain(f => f.Campo == "Provincia" && !f.Bloqueante);
    }

    [Fact]
    public void Una_ficha_completa_no_reporta_faltantes()
    {
        var buro = new DatosBuroCliente(
            TipoEntidad: TipoEntidadBuro.Persona,
            Sexo: SexoPersona.Femenino,
            EstadoCivil: EstadoCivilBuro.Soltero,
            Ocupacion: "Comerciante",
            FechaNacimiento: new DateOnly(1985, 3, 14),
            Nacionalidad: "Dominicana",
            Sector: "Los Prados",
            CalleNumero: "15",
            Municipio: "Santo Domingo Norte",
            Ciudad: "Santo Domingo",
            Provincia: "Santo Domingo",
            Pais: "República Dominicana",
            Telefono2: "809-555-0101",
            EmpresaTrabajo: "Colmado La Esperanza",
            MonedaSalario: "DOP",
            SalarioMensual: 45_000m);

        CalculadorBuro.Revisar(Prestamo([Cuota(-30, 9_000m)], buro: buro)).Should().BeEmpty();
    }

    // -------------------------------------------------------------
    // El reporte entero
    // -------------------------------------------------------------

    [Fact]
    public void Un_cliente_con_tres_prestamos_ocupa_tres_filas()
    {
        // El buró reporta CUENTAS, no personas.
        var prestamos = new[]
        {
            Prestamo([Cuota(-30, 9_000m)]),
            Prestamo([Cuota(40, 9_000m)]),
            Prestamo([Cuota(200, 9_000m)])
        };

        var reporte = CalculadorBuro.Armar(prestamos, Corte);

        reporte.TotalFilas.Should().Be(3);
        reporte.Filas.Select(f => f.Estatus).Should().Equal(
            EstatusCuentaBuro.Normal, EstatusCuentaBuro.Atraso, EstatusCuentaBuro.Castigado);
        reporte.ClientesConFaltantes.Should().Be(1, "es el mismo cliente en las tres");
    }

    [Fact]
    public void La_fecha_de_apertura_cae_al_primer_vencimiento_cuando_no_se_cargo_la_del_desembolso()
    {
        // Los préstamos cargados antes de la migración 049 no tienen
        // fecha_prestamo y no se puede inventar.
        var p = Prestamo([Cuota(-30, 9_000m)]) with { FechaPrestamo = null };

        CalculadorBuro.ArmarFila(p, Corte).FechaApertura.Should().Be(p.FechaInicio);
    }
}
