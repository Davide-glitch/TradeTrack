using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;
using TradeTrack.Api.Contracts;

namespace TradeTrack.Api.Analysis;

/// <summary>
/// Daily gold averages from Gold-API (replaces the former GoldHistory Durable Object).
/// Max one upstream call per hour, 24-hour cache. Needs a server-only key; spot prices do not.
/// </summary>
public class GoldHistoryService(IHttpClientFactory http, IOptionsMonitor<AnalysisOptions> options)
{
    private readonly SemaphoreSlim _lock = new(1, 1);
    private (DateTime FetchedAt, JsonArray Rows)? _cached;
    private DateTime _nextAttempt = DateTime.MinValue;

    public async Task<JsonArray> GetAsync(CancellationToken ct)
    {
        var key = options.CurrentValue.GoldApiKey;
        if (string.IsNullOrWhiteSpace(key))
            throw new ApiError(StatusCodes.Status503ServiceUnavailable, "Gold daily history needs a server-only free API key. Spot prices do not.");
        await _lock.WaitAsync(ct); // in-flight de-duplication
        try
        {
            var now = DateTime.UtcNow;
            if (_cached is { } c && now - c.FetchedAt < TimeSpan.FromDays(1)) return c.Rows;
            if (_nextAttempt > now) throw new ApiError(StatusCodes.Status429TooManyRequests, "Gold history cooldown; try later.", _nextAttempt);
            _nextAttempt = now.AddHours(1); // at most one upstream call per hour, including failures
            var today = new DateTimeOffset(now.Date, TimeSpan.Zero).ToUnixTimeSeconds();
            var url = $"https://api.gold-api.com/history?symbol=XAU&startTimestamp={today - 45 * 86400}&endTimestamp={today - 1}&groupBy=day&aggregation=avg&orderBy=asc";
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Add("x-api-key", key);
            using var response = await http.CreateClient(MarketHistoryService.ClientName).SendAsync(request, ct);
            if (!response.IsSuccessStatusCode) throw new ApiError(StatusCodes.Status503ServiceUnavailable, "Gold daily history unavailable from provider.");
            var rows = new JsonArray();
            foreach (var node in JsonNode.Parse(await response.Content.ReadAsStringAsync(ct))!.AsArray())
            {
                var day = node?["day"]?.ToString();
                var avg = node?["avg_price"]?.GetValue<double>() ?? 0;
                if (day is null || !DateOnly.TryParse(day, out _) || !double.IsFinite(avg) || avg <= 0) throw new FormatException();
                rows.Add(new JsonObject { ["day"] = day, ["avg_price"] = avg });
            }
            _cached = (now, rows);
            return rows;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or FormatException or InvalidOperationException)
        {
            throw new ApiError(StatusCodes.Status503ServiceUnavailable, "Gold history unavailable; no replacement data generated.");
        }
        finally { _lock.Release(); }
    }
}
