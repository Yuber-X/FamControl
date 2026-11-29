using FAControl.Models;

namespace FAControl.Services;

/// <summary>
/// Traduce un préstamo de FAControl a la fila que espera Equifax.
///
/// POR QUE ES UNA CLASE APARTE Y SIN BASE DE DATOS
/// Lo que sale de acá define si a una persona la reportan como "normal" o
/// como "castigado", y eso le cierra puertas durante años. Los cortes en días
/// no son una opinión: los fija el instructivo del buró (págs. 5, 6 y 9 a 11).
/// Separado y puro, se prueba con cuotas armadas a mano y sin MySQL delante.
///
/// Regla de oro: lo que no está cargado NO se inventa. Sale vacío y se
/// informa en <see cref="ReporteBuro.Faltantes"/> para que lo complete una
/// persona antes de mandar el archivo.
/// </summary>
public static class CalculadorBuro
{
    /// <summary>Tramo de días que abarca cada columna PERIODO DE ATRASO.</summary>
    private const int DiasPorPeriodo = 30;

    /// <summary>El instructivo define diez columnas; de ahí no se pasa.</summary>
    private const int MaxPeriodos = 10;

    /// <summary>
    /// Arma el reporte completo a una fecha de corte (normalmente hoy).
    /// Un cliente con tres préstamos ocupa tres filas: el buró reporta
    /// cuentas, no personas.
    /// </summary>
    public static ReporteBuro Armar(IEnumerable<PrestamoParaBuro> prestamos, DateOnly corte)
    {
        var filas = new List<FilaReporteBuro>();
        var faltantes = new List<FaltanteBuro>();

        foreach (var p in prestamos)
        {
            filas.Add(ArmarFila(p, corte));
            faltantes.AddRange(Revisar(p));
        }

        return new ReporteBuro(filas, faltantes, corte);
    }

    /// <summary>Una fila: un préstamo con los datos de su cliente.</summary>
    public static FilaReporteBuro ArmarFila(PrestamoParaBuro p, DateOnly corte)
    {
        var diasAtraso = DiasEnAtraso(p.Cuotas, corte);
        var montoAdeudado = MontoAdeudado(p.Cuotas);
        var estatus = Estatus(p.Estado, montoAdeudado, diasAtraso);

        // El instructivo es tajante (pág. 6): con estatus N o S, los campos de
        // atraso van vacíos o en cero. No es cosmético — un monto ahí con
        // estatus "Normal" hace que el buró rechace el registro.
        var enDefecto = estatus is EstatusCuentaBuro.Atraso
            or EstatusCuentaBuro.Legal or EstatusCuentaBuro.Castigado;

        var totalAtraso = enDefecto ? TotalEnAtraso(p.Cuotas, corte) : 0m;

        return new FilaReporteBuro
        {
            PrestamoId = p.PrestamoId,
            IdCliente = p.ClienteId,
            // ---- Datos personales ----
            TipoEntidad = p.Buro.TipoEntidad,
            Nombres = p.Nombre,
            // Una persona jurídica reporta su razón social en NOMBRES y deja
            // APELLIDOS en blanco (instructivo pág. 1).
            Apellidos = p.Buro.TipoEntidad == TipoEntidadBuro.Empresa ? string.Empty : p.Apellido,
            CedulaORnc = p.Cedula,
            Sexo = p.Buro.TipoEntidad == TipoEntidadBuro.Empresa ? SexoPersona.NoIndicado : p.Buro.Sexo,
            EstadoCivil = p.Buro.TipoEntidad == TipoEntidadBuro.Empresa ? null : p.Buro.EstadoCivil,
            Ocupacion = p.Buro.Ocupacion,
            // El instructivo prohíbe usar acá el número de préstamo: tiene que
            // identificar a la PERSONA, que puede tener varias cuentas.
            CodigoCliente = p.ClienteId.ToString(),
            FechaNacimiento = p.Buro.FechaNacimiento,
            Nacionalidad = p.Buro.Nacionalidad,

            // ---- Información demográfica ----
            Direccion = p.Direccion,
            Sector = p.Buro.Sector,
            CalleNumero = p.Buro.CalleNumero,
            Municipio = p.Buro.Municipio,
            Ciudad = p.Buro.Ciudad,
            Provincia = p.Buro.Provincia,
            Pais = p.Buro.Pais,
            Telefono1 = p.Telefono,
            Telefono2 = p.Buro.Telefono2,

            // ---- Datos laborales ----
            EmpresaTrabajo = p.Buro.EmpresaTrabajo,
            MonedaSalario = p.Buro.MonedaSalario,
            SalarioMensual = p.Buro.SalarioMensual,

            // ---- Datos de la cuenta ----
            // FAControl no modela codeudores todavía, así que todo el que
            // aparece es el deudor. Cuando existan, sale de la relación.
            RelacionTipo = 1,
            // Cuándo se entregó el dinero. FechaPrestamo es NULL en los
            // préstamos cargados antes de la migración 049; ahí el primer
            // vencimiento es lo más cercano que hay a la apertura.
            FechaApertura = p.FechaPrestamo ?? p.FechaInicio,
            FechaVencimiento = p.Cuotas.Count == 0 ? null : p.Cuotas.Max(c => c.FechaVencimiento),
            FechaUltimoPago = p.FechaUltimoPago,
            NumeroCuenta = p.Codigo,
            Estatus = estatus,
            TipoPrestamo = p.TipoBuro,
            Reestructurado = p.Reestructurado,
            Moneda = p.Moneda,
            CreditoAprobado = p.MontoCapital,
            MontoAdeudado = estatus == EstatusCuentaBuro.Saldado ? 0m : montoAdeudado,
            PagoMandatorio = CuotaPactada(p.Cuotas),
            MontoUltimoPago = p.MontoUltimoPago,
            TotalAtraso = totalAtraso,
            TasaInteres = p.TasaInteres,
            FormaPago = FormaPago(p.Modalidad),
            CantidadCuotas = p.PlazoCuotas,

            // ---- Períodos de vencimiento ----
            PeriodoAtraso = enDefecto ? Periodo(diasAtraso) : null,
            CuentaReferencia = null,
            DiasEnAtraso = diasAtraso
        };
    }

    // =============================================================
    // Las reglas del instructivo
    // =============================================================

    /// <summary>
    /// Días de atraso = los que pasaron desde el vencimiento de la cuota
    /// impaga MAS VIEJA. No es el promedio ni la última: al buró le importa
    /// hace cuánto que esta cuenta dejó de pagarse.
    /// </summary>
    public static int DiasEnAtraso(IReadOnlyList<CuotaParaBuro> cuotas, DateOnly corte)
    {
        var vencidas = cuotas
            .Where(c => c.SigueViva && c.SaldoPorCobrar > 0m && c.FechaVencimiento < corte)
            .ToList();

        if (vencidas.Count == 0)
            return 0;

        return corte.DayNumber - vencidas.Min(c => c.FechaVencimiento).DayNumber;
    }

    /// <summary>
    /// MONTO ADEUDADO: lo que falta para saldar la cuenta. Es CAPITAL, no
    /// capital más los intereses por venir. Mismo criterio que el recibo
    /// desde la 2.7.3: cobrarle al cliente interés que todavía no corrió
    /// infla la deuda y, acá, le ensucia el historial.
    /// </summary>
    public static decimal MontoAdeudado(IReadOnlyList<CuotaParaBuro> cuotas) =>
        cuotas.Sum(c => c.CapitalPendiente);

    /// <summary>
    /// TOTAL DE ATRASO: lo vencido y sin cobrar a la fecha de corte, cuota
    /// completa (capital + interés), que es lo que el cliente debía haber
    /// pagado y no pagó.
    ///
    /// Sin mora: FAControl pacta un porcentaje de mora en el acta notarial
    /// pero nunca lo devenga en las cuotas, así que no hay mora que sumar.
    /// Calcularla acá sería inventar un monto que no está en ningún recibo.
    /// </summary>
    public static decimal TotalEnAtraso(IReadOnlyList<CuotaParaBuro> cuotas, DateOnly corte) =>
        cuotas.Where(c => c.FechaVencimiento < corte).Sum(c => c.SaldoPorCobrar);

    /// <summary>
    /// ESTATUS, con los cortes del instructivo (págs. 5 y 6):
    /// N al día · S saldado · A 1-90 días · L 91-120 · C 121 en adelante.
    /// </summary>
    public static EstatusCuentaBuro Estatus(EstadoPrestamo estado, decimal montoAdeudado, int diasAtraso)
    {
        // Un préstamo cancelado es una decisión comercial: se dejó de cobrar.
        // Si quedó capital sin recuperar NO es un "saldado" —reportarlo así le
        // limpiaría el historial a quien no pagó— y la figura que le
        // corresponde en la estructura es Castigado.
        // PENDIENTE DE CONFIRMAR con Veronica y con el buró (ver TODO.md).
        if (estado == EstadoPrestamo.Cancelado)
            return montoAdeudado > 0m ? EstatusCuentaBuro.Castigado : EstatusCuentaBuro.Saldado;

        if (estado == EstadoPrestamo.Pagado || montoAdeudado <= 0m)
            return EstatusCuentaBuro.Saldado;

        return diasAtraso switch
        {
            <= 0 => EstatusCuentaBuro.Normal,
            <= 90 => EstatusCuentaBuro.Atraso,
            <= 120 => EstatusCuentaBuro.Legal,
            _ => EstatusCuentaBuro.Castigado
        };
    }

    /// <summary>
    /// Cuál de las diez columnas PERIODO DE ATRASO lleva el monto. Una sola
    /// por registro: cada una cubre un mes de 30 días (1-30, 31-60, ...) y la
    /// décima se come todo lo que pase de 271 días.
    /// </summary>
    public static int? Periodo(int diasAtraso)
    {
        if (diasAtraso <= 0)
            return null;
        var indice = (diasAtraso + DiasPorPeriodo - 1) / DiasPorPeriodo;  // techo de la división
        return Math.Min(indice, MaxPeriodos);
    }

    /// <summary>
    /// PAGO MANDATORIO O CUOTA: la cuota pactada. Se toma la que más se
    /// repite y no la primera, porque la última suele venir con centavos de
    /// ajuste y la primera puede traer un período corto.
    /// </summary>
    public static decimal CuotaPactada(IReadOnlyList<CuotaParaBuro> cuotas)
    {
        if (cuotas.Count == 0)
            return 0m;
        return cuotas.GroupBy(c => c.MontoTotal)
                     .OrderByDescending(g => g.Count())
                     .ThenByDescending(g => g.Key)
                     .First().Key;
    }

    /// <summary>FORMA DE PAGO: la frecuencia, con las palabras del instructivo.</summary>
    public static string FormaPago(Modalidad modalidad) => modalidad switch
    {
        Modalidad.Diaria => "DIARIO",
        Modalidad.Semanal => "SEMANAL",
        Modalidad.Quincenal => "QUINCENAL",
        Modalidad.Mensual => "MENSUAL",
        // El instructivo lista cuatro "por ejemplo", así que admite otras. El
        // pago único es una sola cuota en la fecha acordada.
        _ => "PAGO UNICO"
    };

    // =============================================================
    // Qué le falta a cada ficha
    // =============================================================

    /// <summary>
    /// Revisa una fila y devuelve lo que no se pudo completar. Bloqueante es
    /// lo que hace inservible el registro para el buró; el resto solo lo deja
    /// pobre, y se puede mandar igual mientras se completa.
    /// </summary>
    public static IEnumerable<FaltanteBuro> Revisar(PrestamoParaBuro p)
    {
        var nombre = $"{p.Nombre} {p.Apellido}".Trim();

        FaltanteBuro Falta(string campo, bool bloqueante) =>
            new(p.ClienteId, nombre, p.Codigo, campo, bloqueante);

        // --- Bloqueantes: sin esto el registro no identifica a nadie ---
        if (string.IsNullOrWhiteSpace(p.Cedula))
            yield return Falta("Cédula o RNC", true);
        if (string.IsNullOrWhiteSpace(p.Nombre))
            yield return Falta("Nombres", true);
        if (p.Buro.TipoEntidad == TipoEntidadBuro.Persona && string.IsNullOrWhiteSpace(p.Apellido))
            yield return Falta("Apellidos", true);
        // La finalidad del crédito no se puede deducir de los números: un
        // préstamo de 300,000 puede ser consumo o microcrédito.
        if (p.TipoBuro is null)
            yield return Falta("Tipo de préstamo (CON/VIV/COM/MIC/FIV)", true);

        // --- No bloqueantes: dejan el reporte incompleto ---
        if (p.Buro.TipoEntidad == TipoEntidadBuro.Persona)
        {
            if (p.Buro.Sexo == SexoPersona.NoIndicado)
                yield return Falta("Sexo", false);
            if (p.Buro.EstadoCivil is null)
                yield return Falta("Estado civil", false);
            if (p.Buro.FechaNacimiento is null)
                yield return Falta("Fecha de nacimiento", false);
            if (string.IsNullOrWhiteSpace(p.Buro.Nacionalidad))
                yield return Falta("Nacionalidad", false);
            if (string.IsNullOrWhiteSpace(p.Buro.Ocupacion))
                yield return Falta("Ocupación", false);
        }

        if (string.IsNullOrWhiteSpace(p.Direccion) && string.IsNullOrWhiteSpace(p.Buro.Sector))
            yield return Falta("Dirección", false);
        if (string.IsNullOrWhiteSpace(p.Telefono))
            yield return Falta("Teléfono", false);
        if (string.IsNullOrWhiteSpace(p.Buro.Provincia))
            yield return Falta("Provincia", false);
        if (string.IsNullOrWhiteSpace(p.Buro.Municipio))
            yield return Falta("Municipio", false);
    }
}
