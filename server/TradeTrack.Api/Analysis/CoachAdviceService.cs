using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TradeTrack.Api.Contracts;
using TradeTrack.Api.Data;

namespace TradeTrack.Api.Analysis;

/// <summary>Body of POST /api/coach/ai-advice. Provider: "Groq" or "Local". Focus: "overall", "performance" or "sessions".</summary>
public record CoachAdviceRequest(
    [property: JsonPropertyName("provider")] string? Provider = null,
    [property: JsonPropertyName("focus")] string? Focus = null);

/// <summary>Numbers calculated by the server from the user's journal (never by the AI).</summary>
public record CoachStats(
    [property: JsonPropertyName("trades")] int Trades,
    [property: JsonPropertyName("wins")] int Wins,
    [property: JsonPropertyName("losses")] int Losses,
    [property: JsonPropertyName("netProfit")] decimal NetProfit,
    [property: JsonPropertyName("winRate")] double WinRate,
    [property: JsonPropertyName("longestLossStreak")] int LongestLossStreak,
    [property: JsonPropertyName("sessions")] int Sessions);

public record CoachAdvice(
    [property: JsonPropertyName("provider")] string Provider,
    [property: JsonPropertyName("model")] string Model,
    [property: JsonPropertyName("generatedAt")] long GeneratedAt,
    [property: JsonPropertyName("stats")] CoachStats Stats,
    [property: JsonPropertyName("summary")] string Summary,
    [property: JsonPropertyName("strengths")] string[] Strengths,
    [property: JsonPropertyName("watchOut")] string[] WatchOut,
    [property: JsonPropertyName("advice")] string[] Advice,
    [property: JsonPropertyName("encouragement")] string Encouragement);

/// <summary>
/// AI coach: the server summarises the user's OWN journal (results, emotions, strategies, check-ins, sessions)
/// and asks the chosen AI model for friendly habit and mindset advice. Never buy/sell advice.
/// </summary>
public class CoachAdviceService(TradeTrackDbContext db, GroqClient ai, AnalysisService analysis, IOptionsMonitor<AnalysisOptions> options)
{
    private static readonly string[] Keys = ["summary", "strengths", "watchOut", "advice", "encouragement"];

    private const string SystemPrompt = "You are a friendly trading-psychology coach inside a trading journal app (adult university demo). " +
        "Use ONLY the statistics supplied by the server. Talk about habits, emotions, discipline, rest and routine. " +
        "Never recommend buying or selling, specific markets, position sizes, leverage or price targets, and never promise profit. " +
        "Do not invent numbers; repeat numbers only exactly as supplied. Be warm, specific and short, in plain text without markdown. " +
        "summary and encouragement: one or two sentences. strengths, watchOut and advice: one to three items each, each under 250 characters.";

    public async Task<CoachAdvice> AdviseAsync(int userId, CoachAdviceRequest request, CancellationToken ct)
    {
        var settings = options.CurrentValue;
        var (providerName, provider) = settings.Resolve(request.Provider);
        var focus = request.Focus is "performance" or "sessions" ? request.Focus : "overall";

        var trades = await db.Trades.AsNoTracking().Where(t => t.UserId == userId && !t.IsDemo).OrderBy(t => t.Id).ToListAsync(ct);
        if (trades.Count < 3)
            throw new ApiError(StatusCodes.Status422UnprocessableEntity, "Record at least 3 of your own trades first. The AI coach only reads your real journal, not the demo examples.");
        var sessions = await db.Sessions.AsNoTracking().Where(s => s.UserId == userId && s.Status == "completed").ToListAsync(ct);
        var sessionIds = sessions.Select(s => s.Id).ToList();
        var checkIns = await db.CheckIns.AsNoTracking().Where(c => sessionIds.Contains(c.SessionId)).ToListAsync(ct);
        var prefs = await db.CoachPreferences.AsNoTracking().SingleOrDefaultAsync(p => p.UserId == userId, ct) ?? new CoachPreferences();

        // Facts, calculated here (the AI only explains them).
        int wins = trades.Count(t => t.Pnl > 0), losses = trades.Count(t => t.Pnl < 0), streak = 0, longest = 0;
        foreach (var t in trades) { streak = t.Pnl < 0 ? streak + 1 : 0; longest = Math.Max(longest, streak); }
        var stats = new CoachStats(trades.Count, wins, losses, trades.Sum(t => t.Pnl), Math.Round(100.0 * wins / trades.Count, 1), longest, sessions.Count);
        static JsonArray Groups(IEnumerable<IGrouping<string, Trade>> groups) => new(groups.Select(g => (JsonNode)new JsonObject
        {
            ["name"] = g.Key, ["trades"] = g.Count(), ["wins"] = g.Count(t => t.Pnl > 0), ["losses"] = g.Count(t => t.Pnl < 0), ["net"] = g.Sum(t => t.Pnl),
        }).ToArray());
        var pairs = sessions.Select(s => (Before: checkIns.FirstOrDefault(c => c.SessionId == s.Id && c.Phase == "before"),
                                          After: checkIns.FirstOrDefault(c => c.SessionId == s.Id && c.Phase == "after")))
            .Where(p => p.Before is not null || p.After is not null)
            .Select(p => (JsonNode)new JsonObject
            {
                ["before"] = p.Before is null ? null : $"{p.Before.Mood}, stress {p.Before.Stress}/5",
                ["after"] = p.After is null ? null : $"{p.After.Mood}, stress {p.After.Stress}/5",
            }).ToArray();

        var user = new JsonObject
        {
            ["focus"] = focus switch
            {
                "performance" => "Focus on results: which emotions and strategies go with wins or with losses.",
                "sessions" => "Focus on sessions: mood and stress before and after, session length, rest and routine.",
                _ => "Give an overall, friendly coaching summary of this trader's habits and mindset.",
            },
            ["trades"] = stats.Trades, ["wins"] = stats.Wins, ["losses"] = stats.Losses, ["breakeven"] = trades.Count - wins - losses,
            ["netProfit"] = stats.NetProfit, ["winRatePercent"] = stats.WinRate, ["longestLossStreak"] = stats.LongestLossStreak,
            ["byEmotion"] = Groups(trades.GroupBy(t => t.Emotion)),
            ["byStrategy"] = Groups(trades.GroupBy(t => t.Strategy)),
            ["completedSessions"] = sessions.Count,
            ["averageSessionMinutes"] = sessions.Count == 0 ? 0 : Math.Round(sessions.Average(s => s.DurationSeconds ?? 0) / 60),
            ["checkIns"] = new JsonArray(pairs),
            ["coachLimits"] = $"{prefs.FrequentTrades} trades in {prefs.WindowMinutes} minutes, {prefs.ConsecutiveLosses} losses in a row, sessions over {prefs.LongSessionMinutes} minutes",
        };
        var strings = new JsonObject { ["type"] = "array", ["items"] = new JsonObject { ["type"] = "string" } };
        var schema = new JsonObject
        {
            ["type"] = "object", ["additionalProperties"] = false,
            ["properties"] = new JsonObject
            {
                ["summary"] = new JsonObject { ["type"] = "string" }, ["strengths"] = strings.DeepClone(), ["watchOut"] = strings.DeepClone(),
                ["advice"] = strings.DeepClone(), ["encouragement"] = new JsonObject { ["type"] = "string" },
            },
            ["required"] = new JsonArray(Keys.Select(k => (JsonNode)JsonValue.Create(k)!).ToArray()),
        };

        // Cloud calls count against the same daily AI limits as market analysis; the local model is free.
        if (provider.NeedsKey)
        {
            if (string.IsNullOrWhiteSpace(settings.GroqApiKey))
                throw new ApiError(StatusCodes.Status503ServiceUnavailable, "AI is not configured on the server (Analysis:GroqApiKey is missing).");
            await analysis.ReserveCloudCallAsync(userId, settings, ct);
        }
        // A model (especially a small local one) sometimes returns malformed JSON: ask once more before giving up.
        (string Summary, string[] Strengths, string[] WatchOut, string[] Advice, string Encouragement) advice;
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                var (content, _) = await ai.ChatJsonAsync(provider, SystemPrompt, user.ToJsonString(), "coach_advice", schema, 1500, ct);
                advice = ParseAdvice(content);
                break;
            }
            catch (Exception e) when (e is not OperationCanceledException && (e is not ApiError api || api.Status == StatusCodes.Status503ServiceUnavailable))
            {
                if (attempt == 2 || (e is ApiError && !e.Message.StartsWith("AI analysis failed")))
                    throw e as ApiError ?? new ApiError(StatusCodes.Status503ServiceUnavailable, "The AI coach returned an invalid answer. Try again.");
            }
        }
        return new CoachAdvice(providerName, provider.Model, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), stats,
            advice.Summary, advice.Strengths, advice.WatchOut, advice.Advice, advice.Encouragement);
    }

    /// <summary>Validates and tidies the model's JSON: every field present, at most 3 items per list, no over-long text.</summary>
    public static (string Summary, string[] Strengths, string[] WatchOut, string[] Advice, string Encouragement) ParseAdvice(JsonNode node)
    {
        var row = node.AsObject();
        static string Text(JsonNode? value, int max)
        {
            var s = value is JsonValue v && v.TryGetValue<string>(out var text) ? text.Trim() : "";
            if (s.Length < 2) throw new FormatException("Missing coach text.");
            return s.Length <= max ? s : s[..(max - 1)].TrimEnd() + "…";
        }
        static string[] Texts(JsonNode? value)
        {
            var items = (value as JsonArray ?? throw new FormatException("Missing coach list."))
                .Select(x => x is JsonValue v && v.TryGetValue<string>(out var s) ? s.Trim() : "").Where(s => s.Length >= 2).Take(3)
                .Select(s => s.Length <= 300 ? s : s[..299].TrimEnd() + "…").ToArray();
            return items.Length > 0 ? items : throw new FormatException("Empty coach list.");
        }
        if (row.Any(p => !Keys.Contains(p.Key))) throw new FormatException("Unexpected coach field.");
        return (Text(row["summary"], 500), Texts(row["strengths"]), Texts(row["watchOut"]), Texts(row["advice"]), Text(row["encouragement"], 400));
    }
}
