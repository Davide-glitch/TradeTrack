using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;
using TradeTrack.Api.Contracts;

namespace TradeTrack.Api.Analysis;

/// <summary>
/// Calls the active AI provider through the OpenAI-compatible chat completions API with a STRICT JSON schema,
/// then validates the answer. Groq in the cloud by default; Analysis:Provider = "Local" uses a local model (Ollama).
/// The Groq API key lives only on this server and is only sent to providers that need it.
/// </summary>
public class GroqClient(IHttpClientFactory http, IOptionsMonitor<AnalysisOptions> options)
{
    public const string ClientName = "groq";
    public const string Endpoint = "https://api.groq.com/openai/v1/chat/completions";
    private static readonly string[] Keys = ["action", "explanation", "conflictingSignals", "uncertainty", "uncertaintyExplanation", "risks"];

    private const string SystemPrompt = "You explain experimental market analysis for an adult university demo. This is not personal financial advice. Choose BUY, SELL or WAIT as a hypothetical research proposal using ONLY the supplied source observations and calculated indicators. You cannot trade. Never invent prices, indicators, news, probability of profit, or guaranteed returns. Distinguish daily reference rates from hourly closing candles; inverse-derived rates must be identified. Explain conflicting signals or explicitly say none are clear from supplied evidence. Describe material uncertainty and risk. Do not give position sizes, leverage, order prices, targets or execution instructions. Use short plain text, not markdown, and at most 5 items per array, each under 1800 characters. Give 1 or more conflictingSignals and risks. Do not repeat numeric indicator values in prose; the app displays the exact server-calculated values separately.";

    public async Task<(ModelProposal Proposal, string RequestId)> AnalyzeAsync(AnalysisData data, IndicatorSet indicators, AiProvider ai, CancellationToken ct)
    {
        var settings = options.CurrentValue;
        if (ai.NeedsKey && string.IsNullOrWhiteSpace(settings.GroqApiKey))
            throw new ApiError(StatusCodes.Status503ServiceUnavailable, "AI is not configured on the server (Analysis:GroqApiKey is missing).");
        var strings = new JsonObject { ["type"] = "array", ["items"] = new JsonObject { ["type"] = "string" } };
        var schema = new JsonObject
        {
            ["type"] = "object", ["additionalProperties"] = false,
            ["properties"] = new JsonObject
            {
                ["action"] = new JsonObject { ["type"] = "string", ["enum"] = new JsonArray("BUY", "SELL", "WAIT") },
                ["explanation"] = new JsonObject { ["type"] = "string" },
                ["conflictingSignals"] = strings.DeepClone(),
                ["uncertainty"] = new JsonObject { ["type"] = "string", ["enum"] = new JsonArray("medium", "high") },
                ["uncertaintyExplanation"] = new JsonObject { ["type"] = "string" },
                ["risks"] = strings.DeepClone(),
            },
            ["required"] = new JsonArray(Keys.Select(k => (JsonNode)JsonValue.Create(k)!).ToArray()),
        };
        var facts = ExplanationVerifier.FactualNarrative(indicators);
        var user = new JsonObject
        {
            ["market"] = JsonSerializer.SerializeToNode(data.Market),
            ["interval"] = data.Interval,
            ["observationKind"] = data.ObservationKind,
            ["derivedFrom"] = data.DerivedFrom,
            ["dataAsOf"] = DateTimeOffset.FromUnixTimeMilliseconds(data.DataAsOf).ToString("o"),
            ["fetchedAt"] = DateTimeOffset.FromUnixTimeMilliseconds(data.FetchedAt).ToString("o"),
            ["observations"] = data.Values.Length,
            ["recentValues"] = JsonSerializer.SerializeToNode(data.Values.TakeLast(12)),
            ["indicators"] = JsonSerializer.SerializeToNode(indicators),
            ["verifiedNarrative"] = new JsonObject
            {
                ["explanation"] = facts.Explanation,
                ["conflictingSignals"] = JsonSerializer.SerializeToNode(facts.ConflictingSignals),
                ["uncertainty"] = facts.Uncertainty,
                ["uncertaintyExplanation"] = facts.UncertaintyExplanation,
                ["risks"] = JsonSerializer.SerializeToNode(facts.Risks),
            },
            ["narrativeInstruction"] = "Choose the hypothetical action yourself. Copy the verifiedNarrative fields exactly; do not add, reverse or paraphrase indicator claims. The server validates these fields deterministically and replaces any unverified prose.",
            ["limitations"] = "Only historical prices and indicators are available. No order book, volume analysis, news, fundamentals, portfolio, journal, or psychological information is supplied.",
        };
        var body = new JsonObject
        {
            ["model"] = ai.Model,
            ["max_completion_tokens"] = 2048,
            ["response_format"] = new JsonObject
            {
                ["type"] = "json_schema",
                ["json_schema"] = new JsonObject { ["name"] = "market_proposal", ["strict"] = true, ["schema"] = schema },
            },
            ["messages"] = new JsonArray(
                new JsonObject { ["role"] = "system", ["content"] = SystemPrompt },
                new JsonObject { ["role"] = "user", ["content"] = user.ToJsonString() }),
        };
        if (!string.IsNullOrWhiteSpace(ai.ReasoningEffort)) body["reasoning_effort"] = ai.ReasoningEffort;

        // Each provider has its own time limit (a local model is slower than Groq).
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(Math.Max(5, ai.TimeoutSeconds)));
        HttpResponseMessage response;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, ai.Endpoint)
            {
                Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"),
            };
            if (ai.NeedsKey) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.GroqApiKey);
            response = await http.CreateClient(ClientName).SendAsync(request, timeout.Token);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            throw Failed();
        }

        using (response)
        {
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                var delay = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromHours(1);
                throw new ApiError(StatusCodes.Status429TooManyRequests,
                    "AI free quota exhausted or temporarily rate limited. No fallback proposal was generated.",
                    DateTime.UtcNow + (delay < TimeSpan.FromMinutes(1) ? TimeSpan.FromMinutes(1) : delay));
            }
            if (!response.IsSuccessStatusCode)
                throw new ApiError(StatusCodes.Status503ServiceUnavailable, response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
                    ? "AI credentials, region, or free-tier eligibility need attention on the server."
                    : "The AI model is unavailable. No paid fallback is used.");
            try
            {
                var envelope = JsonNode.Parse(await response.Content.ReadAsStringAsync(timeout.Token))!.AsObject();
                var id = envelope["id"]?.GetValue<string>();
                var choices = envelope["choices"]?.AsArray();
                if (id is null || id.Length is < 3 or > 200 || envelope["model"]?.GetValue<string>() != ai.Model || choices is not { Count: 1 })
                    throw Failed();
                var choice = choices[0]!.AsObject();
                var message = choice["message"]!.AsObject();
                var content = message["content"]?.GetValue<string>();
                if (choice["finish_reason"]?.GetValue<string>() != "stop" || message["refusal"] is JsonValue || content is null || content.Length > 16000)
                    throw Failed();
                KeepWarm(ai);
                return (ExplanationVerifier.Verify(ParseModelProposal(JsonNode.Parse(content)!), indicators), id);
            }
            catch (ApiError) { throw; }
            catch (Exception) { throw Failed(); }
        }
    }

    /// <summary>
    /// General JSON chat call (used by the AI coach): strict JSON schema, the same provider rules, time limits and checks as above.
    /// </summary>
    public async Task<(JsonNode Content, string RequestId)> ChatJsonAsync(AiProvider ai, string systemPrompt, string userContent,
        string schemaName, JsonObject schema, int maxTokens, CancellationToken ct)
    {
        var settings = options.CurrentValue;
        if (ai.NeedsKey && string.IsNullOrWhiteSpace(settings.GroqApiKey))
            throw new ApiError(StatusCodes.Status503ServiceUnavailable, "AI is not configured on the server (Analysis:GroqApiKey is missing).");
        var body = new JsonObject
        {
            ["model"] = ai.Model,
            ["max_completion_tokens"] = maxTokens,
            ["response_format"] = new JsonObject
            {
                ["type"] = "json_schema",
                ["json_schema"] = new JsonObject { ["name"] = schemaName, ["strict"] = true, ["schema"] = schema },
            },
            ["messages"] = new JsonArray(
                new JsonObject { ["role"] = "system", ["content"] = systemPrompt },
                new JsonObject { ["role"] = "user", ["content"] = userContent }),
        };
        if (!string.IsNullOrWhiteSpace(ai.ReasoningEffort)) body["reasoning_effort"] = ai.ReasoningEffort;

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(Math.Max(5, ai.TimeoutSeconds)));
        HttpResponseMessage response;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, ai.Endpoint)
            {
                Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"),
            };
            if (ai.NeedsKey) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.GroqApiKey);
            response = await http.CreateClient(ClientName).SendAsync(request, timeout.Token);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            throw Failed();
        }
        using (response)
        {
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
                throw new ApiError(StatusCodes.Status429TooManyRequests, "AI free quota exhausted or temporarily rate limited.", DateTime.UtcNow.AddMinutes(1));
            if (!response.IsSuccessStatusCode)
                throw new ApiError(StatusCodes.Status503ServiceUnavailable, response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
                    ? "AI credentials, region, or free-tier eligibility need attention on the server."
                    : "The AI model is unavailable.");
            try
            {
                var envelope = JsonNode.Parse(await response.Content.ReadAsStringAsync(timeout.Token))!.AsObject();
                var id = envelope["id"]?.GetValue<string>();
                var choices = envelope["choices"]?.AsArray();
                if (id is null || envelope["model"]?.GetValue<string>() != ai.Model || choices is not { Count: 1 }) throw Failed();
                var message = choices[0]!["message"]!.AsObject();
                var content = message["content"]?.GetValue<string>();
                if (choices[0]!["finish_reason"]?.GetValue<string>() != "stop" || content is null || content.Length > 16000) throw Failed();
                KeepWarm(ai);
                return (JsonNode.Parse(content)!, id);
            }
            catch (ApiError) { throw; }
            catch (Exception) { throw Failed(); }
        }
    }

    /// <summary>
    /// Keeps a local model loaded in memory for 2 hours (Ollama unloads idle models after 5 minutes, and loading takes seconds).
    /// Fire-and-forget; cloud providers are skipped.
    /// </summary>
    public void KeepWarm(AiProvider ai)
    {
        if (ai.NeedsKey || !Uri.TryCreate(ai.Endpoint, UriKind.Absolute, out var endpoint)) return;
        var body = new JsonObject { ["model"] = ai.Model, ["keep_alive"] = "2h" }.ToJsonString();
        _ = Task.Run(async () =>
        {
            try { await http.CreateClient(ClientName).PostAsync(new Uri(endpoint, "/api/generate"), new StringContent(body, Encoding.UTF8, "application/json")); }
            catch (Exception) { /* the model is simply loaded on the next request */ }
        });
    }

    /// <summary>Strict validation of the model's JSON (same rules as parseModelProposal in the app).</summary>
    public static ModelProposal ParseModelProposal(JsonNode node)
    {
        var row = node.AsObject();
        static bool Text(JsonNode? v) => v is JsonValue j && j.TryGetValue<string>(out var s) && s.Trim().Length >= 3 && s.Length <= 1800;
        static bool Texts(JsonNode? v) => v is JsonArray a && a.Count is >= 1 and <= 5 && a.All(Text);
        if (row.Any(p => !Keys.Contains(p.Key)) || row["action"]?.GetValue<string>() is not ("BUY" or "SELL" or "WAIT")
            || !Text(row["explanation"]) || !Texts(row["conflictingSignals"]) || row["uncertainty"]?.GetValue<string>() is not ("medium" or "high")
            || !Text(row["uncertaintyExplanation"]) || !Texts(row["risks"]))
            throw new FormatException("AI returned an invalid proposal.");
        string[] Strings(string key) => row[key]!.AsArray().Select(x => x!.GetValue<string>()).ToArray();
        return new ModelProposal(row["action"]!.GetValue<string>(), row["explanation"]!.GetValue<string>(), Strings("conflictingSignals"),
            row["uncertainty"]!.GetValue<string>(), row["uncertaintyExplanation"]!.GetValue<string>(), Strings("risks"));
    }

    private static ApiError Failed() => new(StatusCodes.Status503ServiceUnavailable,
        "AI analysis failed, timed out, was refused, or returned invalid output. No substitute recommendation was generated.");
}
