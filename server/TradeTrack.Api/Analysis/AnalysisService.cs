using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TradeTrack.Api.Contracts;
using TradeTrack.Api.Data;

namespace TradeTrack.Api.Analysis;

/// <summary>
/// AI market analysis pipeline:
/// validate market → cached answer? → per-user / global quota → price history → indicators → Groq → verify → cache in SQL Server.
/// </summary>
public class AnalysisService(TradeTrackDbContext db, MarketHistoryService history, GroqClient groq, IOptionsMonitor<AnalysisOptions> options)
{
    private const long Hour = 3_600_000, Day = 86_400_000;
    /// <summary>One lock PER MARKET (not one global lock): different markets are analysed in parallel,
    /// and simultaneous requests for the same market wait and then reuse the cached answer.</summary>
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> MarketLocks = new();

    public async Task<AnalysisResponse> AnalyzeAsync(int userId, AnalysisRequest request, CancellationToken ct)
    {
        try
        {
            return await RunAsync(userId, request, ct);
        }
        catch (ApiError e) when (!e.Message.StartsWith("Analysis Unavailable"))
        {
            throw new ApiError(e.Status, $"Analysis Unavailable: {e.Message}", e.RetryAt);
        }
    }

    private async Task<AnalysisResponse> RunAsync(int userId, AnalysisRequest request, CancellationToken ct)
    {
        if (!Markets.IsAllowed(request.Source, request.Pair)) throw ApiError.BadRequest("Unsupported market or invalid request.");
        var market = new AnalysisMarket(request.Source!, request.Pair!);

        var gate = MarketLocks.GetOrAdd($"{market.Source}:{market.Pair}", _ => new SemaphoreSlim(1, 1));
        if (!await gate.WaitAsync(TimeSpan.FromSeconds(45), ct))
            throw new ApiError(StatusCodes.Status429TooManyRequests, "An analysis for this market is already running. Retry shortly.", DateTime.UtcNow.AddSeconds(30));
        try
        {
            var settings = options.CurrentValue;
            var (providerName, ai) = settings.Resolve(request.Provider);
            var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            // A saved answer is reused only if it came from the model the user chose.
            if (await ReadCacheAsync(market, now, ct) is { } cached && string.Equals(cached.Provider, providerName, StringComparison.OrdinalIgnoreCase))
                return new AnalysisResponse(cached, true);

            if (ai.NeedsKey && string.IsNullOrWhiteSpace(settings.GroqApiKey))
                throw new ApiError(StatusCodes.Status503ServiceUnavailable, "AI is not configured on the server (Analysis:GroqApiKey is missing).");
            // The daily limits protect the free cloud tier. A local model costs nothing, so it has no limit.
            var usage = ai.NeedsKey ? await CheckQuotaAsync(userId, settings, ct) : null;
            // History failures do not use up the user's AI quota.
            var data = await history.GetAsync(market, ct);
            var indicators = Indicators.Calculate(data.Values);

            // Reserve the quota BEFORE calling the model, so failed or slow model calls still count.
            if (usage is not null)
            {
                usage.Calls++;
                usage.LastCallAt = DateTime.UtcNow;
                await db.SaveChangesAsync(ct);
            }

            var (proposal, requestId) = await groq.AnalyzeAsync(data, indicators, ai, ct);
            var generatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var hourly = data.Interval == "1h";
            var result = new AnalysisProposal(1, market, providerName, ai.Model, requestId, generatedAt,
                Math.Min(generatedAt + (hourly ? 15 * 60_000 : Hour), data.DataAsOf + (hourly ? 2 * Hour : 5 * Day)),
                data.DataAsOf, data.FetchedAt, data.Interval, data.ObservationKind, data.DerivedFrom, data.Values.Length, data.Values[^1],
                indicators, proposal.Action, proposal.Explanation, proposal.ConflictingSignals, proposal.Uncertainty,
                proposal.UncertaintyExplanation, proposal.Risks);
            await WriteCacheAsync(result, ct);
            return new AnalysisResponse(result, false);
        }
        finally { gate.Release(); }
    }

    /// <summary>Counts one cloud AI call against the same daily limits (used by the AI coach).</summary>
    public async Task ReserveCloudCallAsync(int userId, AnalysisOptions settings, CancellationToken ct)
    {
        var usage = await CheckQuotaAsync(userId, settings, ct);
        usage.Calls++;
        usage.LastCallAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    private async Task<AiUsage> CheckQuotaAsync(int userId, AnalysisOptions settings, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var tomorrow = today.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var usage = await db.AiUsage.SingleOrDefaultAsync(u => u.UserId == userId && u.Day == today, ct);
        if (usage is null) db.AiUsage.Add(usage = new AiUsage { UserId = userId, Day = today, Calls = 0, LastCallAt = DateTime.MinValue });
        if (usage.Calls >= settings.UserDailyLimit)
            throw new ApiError(StatusCodes.Status429TooManyRequests, $"You have used today's {settings.UserDailyLimit} AI analyses. Try again tomorrow.", tomorrow);
        var nextAllowed = usage.LastCallAt.AddSeconds(settings.UserCooldownSeconds);
        if (nextAllowed > DateTime.UtcNow)
            throw new ApiError(StatusCodes.Status429TooManyRequests, "Please wait a moment before analyzing another market.", nextAllowed);
        var globalCalls = await db.AiUsage.Where(u => u.Day == today).SumAsync(u => u.Calls, ct);
        if (globalCalls >= settings.GlobalDailyLimit)
            throw new ApiError(StatusCodes.Status429TooManyRequests, $"Today's shared AI allowance ({settings.GlobalDailyLimit} calls) is used up. No paid fallback is available.", tomorrow);
        return usage;
    }

    private async Task<AnalysisProposal?> ReadCacheAsync(AnalysisMarket market, long now, CancellationToken ct)
    {
        var entry = await db.AnalysisCache.AsNoTracking().SingleOrDefaultAsync(a => a.Source == market.Source && a.Pair == market.Pair, ct);
        if (entry is null) return null;
        try
        {
            var proposal = JsonSerializer.Deserialize<AnalysisProposal>(entry.ProposalJson);
            if (proposal is null || proposal.ExpiresAt <= now || now - proposal.DataAsOf > (proposal.Interval == "1h" ? 2 * Hour : 5 * Day)) return null;
            // Re-check the narrative even for cached answers.
            var verified = ExplanationVerifier.Verify(new ModelProposal(proposal.Action, proposal.Explanation, proposal.ConflictingSignals,
                proposal.Uncertainty, proposal.UncertaintyExplanation, proposal.Risks), proposal.Indicators);
            return proposal with
            {
                Explanation = verified.Explanation, ConflictingSignals = verified.ConflictingSignals, Uncertainty = verified.Uncertainty,
                UncertaintyExplanation = verified.UncertaintyExplanation, Risks = verified.Risks,
            };
        }
        catch (Exception e) when (e is JsonException or ArgumentException) { return null; } // a corrupt cache never authorises a fallback
    }

    private async Task WriteCacheAsync(AnalysisProposal proposal, CancellationToken ct)
    {
        var entry = await db.AnalysisCache.SingleOrDefaultAsync(a => a.Source == proposal.Market.Source && a.Pair == proposal.Market.Pair, ct);
        if (entry is null) db.AnalysisCache.Add(entry = new AnalysisCacheEntry { Source = proposal.Market.Source, Pair = proposal.Market.Pair });
        entry.ProposalJson = JsonSerializer.Serialize(proposal);
        entry.GeneratedAt = DateTimeOffset.FromUnixTimeMilliseconds(proposal.GeneratedAt).UtcDateTime;
        entry.ExpiresAt = DateTimeOffset.FromUnixTimeMilliseconds(proposal.ExpiresAt).UtcDateTime;
        await db.SaveChangesAsync(ct);
    }
}
