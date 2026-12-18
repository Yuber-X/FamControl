using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using FAControl.Common;

namespace FAControl.Services.IA;

/// <summary>Un turno del chat: rol "user" o "assistant", texto plano.</summary>
public record MensajeChat(string Rol, string Texto);

/// <summary>Resultado de una pregunta al asistente.</summary>
/// <param name="Texto">La respuesta final para mostrar.</param>
/// <param name="Ok">False si no se pudo (sin activar, sin saldo, error de red).</param>
public record RespuestaAsistente(string Texto, bool Ok);

/// <summary>
/// Cliente de la API de mensajes de Anthropic con bucle de herramientas
/// (tool-use). Capa OPCIONAL/ONLINE de "Aumentar inteligencia" de FAControl.
///
/// Seguridad: el modelo solo puede pedir las herramientas de <see cref="RegistroHerramientas"/>
/// (filtradas por el modo activo), que envuelven Services y validan permisos. La
/// key viaja cifrada en disco (DPAPI) y solo se descifra aquí al momento de la llamada.
///
/// Nunca lanza hacia la UI: si no hay key, no hay activación, se pasó el tope de
/// tokens o falla la red, devuelve un RespuestaAsistente con Ok=false y un texto
/// amable. FAControl sigue funcionando igual sin esto (el asistente cae al guión
/// offline).
/// </summary>
public class AsistenteClaudeService
{
    private const string Url = "https://api.anthropic.com/v1/messages";
    private const string VersionApi = "2023-06-01";
    private const int MaxTokensRespuesta = 1024;
    private const int MaxVueltasHerramientas = 6;

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(60) };

    private readonly AjustesLocales _ajustes;
    private readonly RegistroHerramientas _herramientas;

    public AsistenteClaudeService(AjustesLocales ajustes, RegistroHerramientas herramientas)
    {
        _ajustes = ajustes;
        _herramientas = herramientas;
    }

    /// <summary>True si hay key colocada y la inteligencia está activada.</summary>
    public bool EstaDisponible => _ajustes.InteligenciaDisponible;

    /// <summary>
    /// True si la inteligencia está disponible pero ya se agotó el tope de tokens
    /// del día. Chispa se pone triste (y se mantiene así) cuando esto es cierto.
    /// </summary>
    public bool TokensAgotados => EstaDisponible && !HaySaldoDeTokens();

    /// <summary>
    /// Prueba una API key haciendo una petición mínima. No guarda nada: sirve
    /// para que Yuber valide la clave al colocarla por AnyDesk.
    /// </summary>
    public async Task<(bool Ok, string Mensaje)> ProbarConexionAsync(
        string apiKey, string modeloId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
            return (false, "No hay API key.");

        var cuerpo = new JsonObject
        {
            ["model"] = CatalogoModelos.Resolver(modeloId).Id,
            ["max_tokens"] = 16,
            ["messages"] = new JsonArray(new JsonObject { ["role"] = "user", ["content"] = "Hola" })
        };

        try
        {
            using var resp = await EnviarAsync(cuerpo, apiKey, ct);
            if (resp.IsSuccessStatusCode)
                return (true, "Conexión correcta. La inteligencia quedó lista.");
            var detalle = await resp.Content.ReadAsStringAsync(ct);
            return (false, $"La API rechazó la clave ({(int)resp.StatusCode}). {Resumir(detalle)}");
        }
        catch (Exception ex)
        {
            return (false, $"No se pudo conectar: {ex.Message}");
        }
    }

    /// <summary>
    /// Pregunta al asistente con el historial del chat. Corre el bucle de
    /// herramientas internamente y devuelve la respuesta final en texto.
    /// </summary>
    public async Task<RespuestaAsistente> PreguntarAsync(
        IReadOnlyList<MensajeChat> historial, CancellationToken ct = default)
    {
        if (!EstaDisponible)
            return new RespuestaAsistente(
                "La inteligencia no está activada en este equipo. Pulsa \"Aumentar inteligencia\" " +
                "para activarla.", Ok: false);

        if (!HaySaldoDeTokens())
            return new RespuestaAsistente(
                "Se alcanzó el límite de uso de hoy. El programa sigue funcionando normal; " +
                "mañana vuelve a estar disponible.", Ok: false);

        var apiKey = _ajustes.ApiKeyClaude;
        if (string.IsNullOrWhiteSpace(apiKey))
            return new RespuestaAsistente("No se pudo leer la clave en este equipo.", Ok: false);

        var modo = SesionActual.Modo;
        var herramientas = _herramientas.ParaModo(modo);

        var mensajes = new JsonArray();
        foreach (var m in historial)
            mensajes.Add(new JsonObject { ["role"] = m.Rol, ["content"] = m.Texto });

        var cuerpo = new JsonObject
        {
            ["model"] = CatalogoModelos.Resolver(_ajustes.ModeloClaudeId).Id,
            ["max_tokens"] = MaxTokensRespuesta,
            ["system"] = PromptSistema.Construir(_ajustes.NombreNegocio, modo),
            ["tools"] = ConstruirHerramientasJson(herramientas),
            ["messages"] = mensajes
        };

        try
        {
            for (var vuelta = 0; vuelta < MaxVueltasHerramientas; vuelta++)
            {
                using var resp = await EnviarAsync(cuerpo, apiKey, ct);
                var texto = await resp.Content.ReadAsStringAsync(ct);
                if (!resp.IsSuccessStatusCode)
                    return new RespuestaAsistente(
                        "Ahora mismo no pude consultar la inteligencia. Intenta de nuevo en un momento.",
                        Ok: false);

                var raiz = JsonNode.Parse(texto)!.AsObject();
                ContarTokens(raiz);

                var contenido = raiz["content"]?.AsArray() ?? new JsonArray();
                var stop = raiz["stop_reason"]?.GetValue<string>();

                if (stop == "tool_use")
                {
                    // 1) guardar lo que dijo el assistant (incluye los tool_use)
                    mensajes.Add(new JsonObject { ["role"] = "assistant", ["content"] = contenido.DeepClone() });

                    // 2) ejecutar cada herramienta y devolver los resultados
                    var resultados = new JsonArray();
                    foreach (var bloque in contenido)
                    {
                        if (bloque?["type"]?.GetValue<string>() != "tool_use") continue;
                        var nombre = bloque["name"]!.GetValue<string>();
                        var id = bloque["id"]!.GetValue<string>();
                        var input = bloque["input"] is JsonNode n
                            ? JsonSerializer.Deserialize<JsonElement>(n.ToJsonString())
                            : default;
                        var salida = await _herramientas.EjecutarAsync(nombre, input, ct);
                        resultados.Add(new JsonObject
                        {
                            ["type"] = "tool_result",
                            ["tool_use_id"] = id,
                            ["content"] = salida
                        });
                    }
                    mensajes.Add(new JsonObject { ["role"] = "user", ["content"] = resultados });
                    continue; // otra vuelta con los resultados
                }

                // respuesta final: juntar los bloques de texto
                var sb = new StringBuilder();
                foreach (var bloque in contenido)
                    if (bloque?["type"]?.GetValue<string>() == "text")
                        sb.Append(bloque["text"]?.GetValue<string>());

                GuardarUso();
                var final = sb.ToString().Trim();
                return new RespuestaAsistente(
                    final.Length > 0 ? final : "Listo.", Ok: true);
            }

            GuardarUso();
            return new RespuestaAsistente(
                "La consulta se volvió muy larga. ¿Me lo preguntas de otra forma?", Ok: false);
        }
        catch (Exception)
        {
            return new RespuestaAsistente(
                "No pude conectar con la inteligencia (¿hay internet?). El programa funciona igual.",
                Ok: false);
        }
    }

    private static JsonArray ConstruirHerramientasJson(IReadOnlyList<HerramientaAsistente> herramientas)
    {
        var arr = new JsonArray();
        foreach (var h in herramientas)
        {
            arr.Add(new JsonObject
            {
                ["name"] = h.Nombre,
                ["description"] = h.Descripcion,
                ["input_schema"] = JsonNode.Parse(JsonSerializer.Serialize(h.EsquemaEntrada))
            });
        }
        return arr;
    }

    private static async Task<HttpResponseMessage> EnviarAsync(JsonObject cuerpo, string apiKey, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, Url)
        {
            Content = new StringContent(cuerpo.ToJsonString(), Encoding.UTF8, "application/json")
        };
        req.Headers.Add("x-api-key", apiKey);
        req.Headers.Add("anthropic-version", VersionApi);
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return await Http.SendAsync(req, ct);
    }

    // ---------- tope de gasto (tokens por día) ----------

    private bool HaySaldoDeTokens()
    {
        if (_ajustes.TopeTokensDia <= 0) return true;
        if (_ajustes.FechaTokens != FechaNegocio.Hoy) return true; // día nuevo
        return _ajustes.TokensUsadosHoy < _ajustes.TopeTokensDia;
    }

    private int _tokensVuelta;

    private void ContarTokens(JsonObject raiz)
    {
        var uso = raiz["usage"]?.AsObject();
        if (uso is null) return;
        var entrada = uso["input_tokens"]?.GetValue<int>() ?? 0;
        var salida = uso["output_tokens"]?.GetValue<int>() ?? 0;
        _tokensVuelta += entrada + salida;
    }

    private void GuardarUso()
    {
        if (_tokensVuelta <= 0) return;
        if (_ajustes.FechaTokens != FechaNegocio.Hoy)
        {
            _ajustes.FechaTokens = FechaNegocio.Hoy;
            _ajustes.TokensUsadosHoy = 0;
        }
        _ajustes.TokensUsadosHoy += _tokensVuelta;
        _tokensVuelta = 0;
        try { _ajustes.Guardar(); } catch { /* no es crítico */ }
    }

    private static string Resumir(string json)
    {
        try
        {
            var msg = JsonNode.Parse(json)?["error"]?["message"]?.GetValue<string>();
            return msg ?? "";
        }
        catch { return ""; }
    }
}
