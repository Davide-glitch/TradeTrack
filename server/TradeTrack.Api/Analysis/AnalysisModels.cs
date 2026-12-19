using System.Text.Json.Serialization;

namespace TradeTrack.Api.Analysis;

/// <summary>One AI server that speaks the OpenAI-compatible chat API: Groq in the cloud, or a local model server such as Ollama.</summary>
public class AiProvider
{
    public string Endpoint { get; set; } = "";
    public string Model { get; set; } = "";
    /// <summary>Cloud providers need Analysis:GroqApiKey. A local model server does not, and the key is never sent to it.</summary>
    public bool NeedsKey { get; set; } = true;
    /// <summary>"low", "medium" or "high" for models that support it (gpt-oss on Groq). Empty = not sent.</summary>
    public string ReasoningEffort { get; set; } = "";
    /// <summary>A local model on a laptop is much slower than Groq, so each provider has its own time limit.</summary>
    public int TimeoutSeconds { get; set; } = 25;
}

public class AnalysisOptions
{
    /// <summary>Groq API key. Never committed: set with user-secrets (Analysis:GroqApiKey) or the environment variable Analysis__GroqApiKey.</summary>
    public string GroqApiKey { get; set; } = "";
    /// <summary>Which AI answers: a name from Providers ("Groq" or "Local"). Switching the AI = changing this one word in appsettings.json.</summary>
    public string Provider { get; set; } = "Groq";
    public Dictionary<string, AiProvider> Providers { get; set; } = new();
    /// <summary>The AI server in use. Without a Providers section (for example in unit tests) it is Groq.</summary>
    public AiProvider Active => Providers.FirstOrDefault(p => string.Equals(p.Key, Provider, StringComparison.OrdinalIgnoreCase)).Value
        ?? new AiProvider { Endpoint = GroqClient.Endpoint, Model = "openai/gpt-oss-20b", ReasoningEffort = "low" };
    public string Model => Active.Model;

    /// <summary>The provider the user picked in the app, or the default one. Unknown names are refused.</summary>
    public (string Name, AiProvider Provider) Resolve(string? requested)
    {
        if (string.IsNullOrWhiteSpace(requested)) return (Provider, Active);
        var match = Providers.FirstOrDefault(p => string.Equals(p.Key, requested, StringComparison.OrdinalIgnoreCase));
        if (match.Value is not null) return (match.Key, match.Value);
        if (Providers.Count == 0 && string.Equals(requested, "Groq", StringComparison.OrdinalIgnoreCase)) return ("Groq", Active);
        throw TradeTrack.Api.Contracts.ApiError.BadRequest("Unknown AI provider.");
    }
    /// <summary>Model calls allowed per UTC day for ALL users together (protects the free AI tier).</summary>
    public int GlobalDailyLimit { get; set; } = 20;
    /// <summary>Model calls allowed per user per UTC day.</summary>
    public int UserDailyLimit { get; set; } = 5;
    /// <summary>Seconds a user must wait between model calls.</summary>
    public int UserCooldownSeconds { get; set; } = 60;
    /// <summary>Optional Gold-API key for daily gold history. Spot prices never need it.</summary>
    public string GoldApiKey { get; set; } = "";
}

/// <summary>Markets that may be analysed. Same allow-list as the app's services/analysisContract.ts.</summary>
public static class Markets
{
    public static readonly IReadOnlyDictionary<string, string[]> Allowed = new Dictionary<string, string[]>
    {
        ["binance"] = ["BTC/USDT", "ETH/USDT"],
        ["kraken"] = ["BTC/USD", "ETH/USD"],
        ["frankfurter"] = ["EUR/USD", "USD/EUR", "GBP/USD", "USD/JPY"],
        ["gold"] = ["XAU/USD"],
    };

    public static bool IsAllowed(string? source, string? pair) =>
        source is not null && pair is not null && Allowed.TryGetValue(source, out var pairs) && pairs.Contains(pair);
}

public record AnalysisMarket([property: JsonPropertyName("source")] string Source, [property: JsonPropertyName("pair")] string Pair);

/// <summary>Validated price history used for one analysis.</summary>
public record AnalysisData(AnalysisMarket Market, string Interval, string ObservationKind, string? DerivedFrom,
    double[] Values, long DataAsOf, long FetchedAt);

public record Macd(
    [property: JsonPropertyName("line")] double Line,
    [property: JsonPropertyName("signal")] double Signal,
    [property: JsonPropertyName("histogram")] double Histogram,
    [property: JsonPropertyName("fast")] int Fast = 12,
    [property: JsonPropertyName("slow")] int Slow = 26,
    [property: JsonPropertyName("signalPeriod")] int SignalPeriod = 9);

public record IndicatorSet(
    [property: JsonPropertyName("rsi14")] double Rsi14,
    [property: JsonPropertyName("sma20")] double Sma20,
    [property: JsonPropertyName("sma50")] double Sma50,
    [property: JsonPropertyName("ema20")] double Ema20,
    [property: JsonPropertyName("ema50")] double Ema50,
    [property: JsonPropertyName("macd")] Macd Macd);

/// <summary>The part of the answer that comes from the language model (then fact-checked by the server).</summary>
public record ModelProposal(string Action, string Explanation, string[] ConflictingSignals, string Uncertainty,
    string UncertaintyExplanation, string[] Risks);

/// <summary>Full analysis returned to the app. Shape must match parseAnalysisProposal in services/analysisContract.ts.</summary>
public record AnalysisProposal(
    [property: JsonPropertyName("version")] int Version,
    [property: JsonPropertyName("market")] AnalysisMarket Market,
    [property: JsonPropertyName("provider")] string Provider,
    [property: JsonPropertyName("model")] string Model,
    [property: JsonPropertyName("providerRequestId")] string ProviderRequestId,
    [property: JsonPropertyName("generatedAt")] long GeneratedAt,
    [property: JsonPropertyName("expiresAt")] long ExpiresAt,
    [property: JsonPropertyName("dataAsOf")] long DataAsOf,
    [property: JsonPropertyName("fetchedAt")] long FetchedAt,
    [property: JsonPropertyName("interval")] string Interval,
    [property: JsonPropertyName("observationKind")] string ObservationKind,
    [property: JsonPropertyName("derivedFrom"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? DerivedFrom,
    [property: JsonPropertyName("observations")] int Observations,
    [property: JsonPropertyName("lastValue")] double LastValue,
    [property: JsonPropertyName("indicators")] IndicatorSet Indicators,
    [property: JsonPropertyName("action")] string Action,
    [property: JsonPropertyName("explanation")] string Explanation,
    [property: JsonPropertyName("conflictingSignals")] string[] ConflictingSignals,
    [property: JsonPropertyName("uncertainty")] string Uncertainty,
    [property: JsonPropertyName("uncertaintyExplanation")] string UncertaintyExplanation,
    [property: JsonPropertyName("risks")] string[] Risks);

public record AnalysisRequest([property: JsonPropertyName("source")] string? Source, [property: JsonPropertyName("pair")] string? Pair,
    [property: JsonPropertyName("provider")] string? Provider = null);
public record AnalysisResponse([property: JsonPropertyName("proposal")] AnalysisProposal Proposal, [property: JsonPropertyName("cached")] bool Cached);
