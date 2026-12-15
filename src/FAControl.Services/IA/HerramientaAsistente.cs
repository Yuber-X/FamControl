using System.Globalization;
using System.Text.Json;
using FAControl.Common;

namespace FAControl.Services.IA;

/// <summary>
/// Una herramienta que el asistente de Claude puede invocar. Es un envoltorio de
/// un Service: el modelo nunca toca la base ni ejecuta SQL. Cada herramienta
/// valida el permiso por su cuenta (defensa en profundidad) además de lo que ya
/// hace el Service; si falta permiso lanza y el registro lo traduce a
/// "ACCESO_DENEGADO", que el modelo comunica con naturalidad sin ver el dato.
/// </summary>
/// <param name="Nombre">Nombre de la herramienta (el que usa la API).</param>
/// <param name="Descripcion">Qué hace, para que el modelo sepa cuándo usarla.</param>
/// <param name="EsquemaEntrada">JSON Schema de los argumentos (objeto serializable).</param>
/// <param name="Modos">Modos de la suite donde la herramienta tiene sentido. Vacío = todos.</param>
/// <param name="Ejecutar">Ejecuta la herramienta y devuelve el resultado como texto.</param>
public record HerramientaAsistente(
    string Nombre,
    string Descripcion,
    object EsquemaEntrada,
    IReadOnlyList<ModoApp> Modos,
    Func<JsonElement, CancellationToken, Task<string>> Ejecutar)
{
    /// <summary>True si la herramienta aplica al modo dado (vacío = todos).</summary>
    public bool AplicaA(ModoApp modo) => Modos.Count == 0 || Modos.Contains(modo);
}

/// <summary>
/// Catálogo de herramientas de solo lectura del asistente. Cada una llama a un
/// Service existente, heredando su aislamiento por modo, y comprueba el permiso
/// efectivo de la sesión. No hay ninguna herramienta que preste, cobre, anule,
/// borre o edite: esas operaciones pasan siempre por el flujo normal con
/// confirmación humana.
/// </summary>
public class RegistroHerramientas
{
    private static readonly CultureInfo CulturaDo = CultureInfo.GetCultureInfo("es-DO");

    private readonly DashboardService _dashboard;
    private readonly ClienteService _clientes;
    private readonly PrestamoService _prestamos;

    private readonly Dictionary<string, HerramientaAsistente> _porNombre;

    public RegistroHerramientas(DashboardService dashboard, ClienteService clientes,
        PrestamoService prestamos)
    {
        _dashboard = dashboard;
        _clientes = clientes;
        _prestamos = prestamos;

        Herramientas = Construir();
        _porNombre = Herramientas.ToDictionary(h => h.Nombre);
    }

    public IReadOnlyList<HerramientaAsistente> Herramientas { get; }

    /// <summary>Las herramientas que aplican al modo activo (las que verá el modelo).</summary>
    public IReadOnlyList<HerramientaAsistente> ParaModo(ModoApp modo) =>
        Herramientas.Where(h => h.AplicaA(modo)).ToList();

    /// <summary>Ejecuta una herramienta por nombre. Nunca lanza: todo error se
    /// devuelve como texto para que el modelo lo comunique.</summary>
    public async Task<string> EjecutarAsync(string nombre, JsonElement entrada, CancellationToken ct = default)
    {
        if (!_porNombre.TryGetValue(nombre, out var h))
            return $"(herramienta desconocida: {nombre})";
        try
        {
            return await h.Ejecutar(entrada, ct);
        }
        catch (InvalidOperationException ex)
        {
            // Típicamente, negación por permisos.
            return $"ACCESO_DENEGADO: {ex.Message}";
        }
        catch (Exception ex)
        {
            return $"ERROR: no se pudo completar la consulta ({ex.Message}).";
        }
    }

    private static string Moneda(decimal v) => $"RD$ {v.ToString("N2", CulturaDo)}";

    /// <summary>Exige un permiso; si falta, lanza (se traduce a ACCESO_DENEGADO).</summary>
    private static void Exigir(string permiso)
    {
        if (!SesionActual.TienePermiso(permiso))
            throw new InvalidOperationException(
                "esta persona no tiene permiso para ver esa información.");
    }

    private static readonly ModoApp[] Credito = [ModoApp.PrestControl, ModoApp.AutoControl];
    private static readonly ModoApp[] CreditoYDealer =
        [ModoApp.PrestControl, ModoApp.AutoControl, ModoApp.DealerControl];

    private List<HerramientaAsistente> Construir()
    {
        object sinArgs = new { type = "object", properties = new { } };
        object argCliente = new
        {
            type = "object",
            properties = new
            {
                cliente = new { type = "string", description = "Nombre, apellido o cédula del cliente a buscar." }
            },
            required = new[] { "cliente" }
        };

        return
        [
            new HerramientaAsistente(
                "resumen_cartera",
                "Devuelve los indicadores de la cartera de préstamos: capital colocado, cobros " +
                "del mes, clientes y préstamos activos, y morosidad. Requiere permiso de Panel; " +
                "si el usuario no lo tiene, se le dirá.",
                sinArgs,
                Credito,
                ResumenCarteraAsync),

            new HerramientaAsistente(
                "buscar_cliente",
                "Busca clientes por nombre, apellido o cédula y devuelve su saldo pendiente y " +
                "cuántos contratos abiertos tiene. Úsala cuando pregunten por un cliente o cuánto debe. " +
                "Requiere permiso de Clientes.",
                argCliente,
                CreditoYDealer,
                BuscarClienteAsync),

            new HerramientaAsistente(
                "prestamos_del_cliente",
                "Lista los préstamos de un cliente (por nombre o cédula) con su estado, total a " +
                "pagar, total pagado, saldo pendiente y próximo vencimiento. Requiere permiso de Préstamos.",
                argCliente,
                Credito,
                PrestamosDelClienteAsync)
        ];
    }

    private async Task<string> ResumenCarteraAsync(JsonElement entrada, CancellationToken ct)
    {
        Exigir(Permisos.Panel);
        var d = await _dashboard.ObtenerAsync(ct);
        return JsonSerializer.Serialize(new
        {
            capital_colocado = Moneda(d.CapitalColocado),
            cobros_del_mes = Moneda(d.CobrosDelMes),
            cobros_mes_anterior = Moneda(d.CobrosMesAnterior),
            clientes_activos = d.ClientesActivos,
            prestamos_activos = d.PrestamosActivos,
            morosidad = Moneda(d.Morosidad),
            cuotas_en_alerta = d.Alertas.Count
        });
    }

    private async Task<string> BuscarClienteAsync(JsonElement entrada, CancellationToken ct)
    {
        Exigir(Permisos.Clientes);
        var texto = LeerTexto(entrada, "cliente");
        if (texto.Length == 0) return "Indica el nombre o la cédula del cliente a buscar.";

        var todos = await _clientes.ObtenerResumenesAsync(ct);
        var hallados = Filtrar(todos, texto).Take(8).Select(c => new
        {
            cliente = c.NombreCompleto,
            cedula = c.Cedula,
            telefono = c.Telefono ?? "—",
            contratos_abiertos = c.ContratosAbiertos,
            saldo_pendiente = Moneda(c.SaldoPendiente)
        }).ToList();

        if (hallados.Count == 0)
            return $"No encontré ningún cliente que coincida con \"{texto}\".";
        return JsonSerializer.Serialize(hallados);
    }

    private async Task<string> PrestamosDelClienteAsync(JsonElement entrada, CancellationToken ct)
    {
        Exigir(Permisos.Prestamos);
        var texto = LeerTexto(entrada, "cliente");
        if (texto.Length == 0) return "Indica el nombre o la cédula del cliente.";

        // Clientes exige su propio permiso; aquí ya validamos Préstamos, que es el
        // que gobierna ver la cartera del cliente.
        var clientes = await _clientes.ObtenerResumenesAsync(ct);
        var cliente = Filtrar(clientes, texto).FirstOrDefault();
        if (cliente is null)
            return $"No encontré ningún cliente que coincida con \"{texto}\".";

        var prestamos = await _prestamos.ObtenerResumenesDelClienteAsync(cliente.Id, ct);
        if (prestamos.Count == 0)
            return $"{cliente.NombreCompleto} no tiene préstamos registrados en esta estancia.";

        var filas = prestamos.Take(20).Select(p => new
        {
            codigo = p.Codigo,
            estado = p.Estado.ToString(),
            total_a_pagar = Moneda(p.TotalAPagar),
            total_pagado = Moneda(p.TotalPagado),
            saldo_pendiente = Moneda(p.SaldoPendiente),
            cuotas_pagadas = $"{p.CuotasPagadas} de {p.PlazoCuotas}",
            proximo_vencimiento = p.ProximoVencimiento?.ToString("yyyy-MM-dd") ?? "—"
        });
        return JsonSerializer.Serialize(new { cliente = cliente.NombreCompleto, prestamos = filas });
    }

    private static string LeerTexto(JsonElement entrada, string propiedad) =>
        entrada.ValueKind == JsonValueKind.Object
        && entrada.TryGetProperty(propiedad, out var t)
        && t.ValueKind == JsonValueKind.String
            ? (t.GetString() ?? "").Trim()
            : "";

    private static IEnumerable<Models.ClienteResumen> Filtrar(
        IEnumerable<Models.ClienteResumen> clientes, string texto) =>
        clientes.Where(c =>
            c.NombreCompleto.Contains(texto, StringComparison.OrdinalIgnoreCase)
            || c.Cedula.Contains(texto, StringComparison.OrdinalIgnoreCase));
}
