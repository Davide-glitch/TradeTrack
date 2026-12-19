using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Caching.Memory;
using TradeTrack.Api.Contracts;

namespace TradeTrack.Api.Analysis;

/// <summary>
/// Downloads and strictly validates 100–200 price observations for analysis
/// (ported from backend/analysisData.ts + historyCache.ts). Results are cached in memory, and a failing
/// provider gets an exponential back-off so we never hammer an exchange.
/// </summary>
public class MarketHistoryService(IHttpClientFactory http, IMemoryCache cache, TimeProvider clock)
{
    public const string ClientName = "market-history";
    private const long Hour = 3_600_000, Day = 86_400_000;
    private readonly ConcurrentDictionary<string, (int Failures, DateTime RetryAt, ApiError Error)> _backoff = new();

    public async Task<AnalysisData> GetAsync(AnalysisMarket market, CancellationToken ct)
    {
        var now = clock.GetUtcNow().ToUnixTimeMilliseconds();
        var key = $"history:{market.Source}:{market.Pair}";
        if (cache.TryGetValue(key, out AnalysisData? cached) && cached is not null && Reusable(cached, now)) return cached;

        if (_backoff.TryGetValue(market.Source, out var state) && state.RetryAt > DateTime.UtcNow)
            throw new ApiError(state.Error.Status, state.Error.Message, state.RetryAt);
        try
        {
            var data = await FetchAsync(market, now, ct);
            cache.Set(key, data, TimeSpan.FromHours(1));
            _backoff.TryRemove(market.Source, out _);
            return data;
        }
        catch (Exception e) when (e is ApiError or HttpRequestException or TaskCanceledException or FormatException)
        {
            var failures = Math.Min(6, (_backoff.TryGetValue(market.Source, out var s) ? s.Failures : 0) + 1);
            var error = e as ApiError ?? new ApiError(StatusCodes.Status503ServiceUnavailable,
                "Cannot retrieve valid market history. No indicators or AI proposal were generated.");
            var retryAt = DateTime.UtcNow + TimeSpan.FromMilliseconds(Math.Min(Hour, 60_000 * Math.Pow(2, failures - 1)));
            if (error.RetryAt > retryAt) retryAt = error.RetryAt.Value;
            _backoff[market.Source] = (failures, retryAt, error);
            throw new ApiError(error.Status, error.Message, retryAt);
        }
    }

    private static bool Reusable(AnalysisData d, long now) => d.Interval == "1d"
        ? now - d.FetchedAt < Hour && now - d.DataAsOf <= 5 * Day
        // Hourly data: refresh after each hourly close.
        : now - d.FetchedAt < 5 * 60_000 && d.DataAsOf == now / Hour * Hour;

    private async Task<AnalysisData> FetchAsync(AnalysisMarket market, long now, CancellationToken ct)
    {
        string url;
        if (market.Source == "binance")
            url = $"https://data-api.binance.vision/api/v3/klines?symbol={market.Pair.Replace("/", "")}&interval=1h&limit=201";
        else if (market.Source is "kraken" or "gold")
            // Gold: Kraken's PAXG/USD (a token backed by one troy ounce of gold) has hourly prices, unlike the free gold APIs.
            url = $"https://api.kraken.com/0/public/OHLC?pair={(market.Source == "gold" ? "PAXGUSD" : market.Pair.StartsWith("BTC") ? "XBTUSD" : "ETHUSD")}&interval=60";
        else
        {
            var parts = (market.Pair == "USD/EUR" ? "EUR/USD" : market.Pair).Split('/');
            var from = DateTimeOffset.FromUnixTimeMilliseconds(now - 180 * Day).ToString("yyyy-MM-dd");
            var to = DateTimeOffset.FromUnixTimeMilliseconds(now).ToString("yyyy-MM-dd");
            url = $"https://api.frankfurter.dev/v2/rates?base={parts[0]}&quotes={parts[1]}&from={from}&to={to}";
        }
        using var response = await http.CreateClient(ClientName).GetAsync(url, ct);
        if (!response.IsSuccessStatusCode)
        {
            var code = (int)response.StatusCode;
            if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.UnavailableForLegalReasons || code == 418)
                throw new ApiError(StatusCodes.Status503ServiceUnavailable,
                    $"{(market.Source == "binance" ? "Binance" : "Market")} history is blocked from this server (HTTP {code}). No other exchange was substituted.",
                    DateTime.UtcNow + (code == 403 ? TimeSpan.FromMinutes(15) : TimeSpan.FromHours(1)));
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
                throw new ApiError(StatusCodes.Status429TooManyRequests, "Market history is rate limited. Retry later.",
                    DateTime.UtcNow + (response.Headers.RetryAfter?.Delta ?? TimeSpan.FromMinutes(1)));
            throw new ApiError(StatusCodes.Status503ServiceUnavailable, $"Market history is unavailable from the provider (HTTP {code}).");
        }
        var raw = JsonNode.Parse(await response.Content.ReadAsStringAsync(ct));
        return market.Source == "frankfurter" ? ParseForex(raw, market, now) : ParseCrypto(raw, market, now);
    }

    private static double Positive(JsonNode? v)
    {
        var s = v?.GetValue<string>();
        if (s is null || !double.TryParse(s, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var n) || !double.IsFinite(n) || n <= 0)
            throw new ApiError(StatusCodes.Status422UnprocessableEntity, "Invalid exchange closing price.");
        return n;
    }

    /// <summary>Hourly closed candles from Binance or Kraken (strict: no gaps, no duplicates, no future, not stale).</summary>
    public static AnalysisData ParseCrypto(JsonNode? raw, AnalysisMarket market, long now)
    {
        JsonArray rows;
        var kraken = market.Source is "kraken" or "gold";
        if (kraken)
        {
            var envelope = raw as JsonObject ?? throw new ApiError(503, "Kraken returned an invalid history envelope.");
            if (envelope["error"] is not JsonArray errors) throw new ApiError(503, "Kraken returned an invalid history envelope.");
            if (errors.Count > 0)
            {
                var messages = errors.Select(e => e?.ToString() ?? "").ToList();
                if (messages.Any(m => m.Contains("rate limit", StringComparison.OrdinalIgnoreCase) || m.Contains("throttl", StringComparison.OrdinalIgnoreCase)))
                    throw new ApiError(429, "Kraken public history is rate limited. Retry later.", DateTime.UtcNow.AddMinutes(1));
                throw new ApiError(503, "Kraken history unavailable.");
            }
            string[] aliases = market.Source == "gold" ? ["PAXGUSD"] : market.Pair == "BTC/USD" ? ["XXBTZUSD", "XBTUSD"] : ["XETHZUSD", "ETHUSD"];
            var result = envelope["result"] as JsonObject;
            var key = result?.Select(p => p.Key).FirstOrDefault(aliases.Contains);
            rows = key is not null && result![key] is JsonArray arr ? arr : throw new ApiError(422, "Kraken returned history for a different market.");
        }
        else rows = raw as JsonArray ?? throw new ApiError(422, "Invalid Binance history.");

        if (rows.Count is < 101 or > 1000) throw new ApiError(422, "Insufficient historical candles for analysis.");
        var parsed = new List<(long Time, double Close)>();
        foreach (var node in rows)
        {
            if (node is not JsonArray row || row.Count != (kraken ? 8 : 12)) throw new ApiError(422, "Malformed exchange history.");
            var start = kraken ? row[0]!.GetValue<long>() * 1000 : row[0]!.GetValue<long>();
            if (start <= 0 || start % Hour != 0 || (market.Source == "binance" && row[6]!.GetValue<long>() != start + Hour - 1))
                throw new ApiError(422, "Invalid candle timestamps.");
            parsed.Add((start + Hour, Positive(row[4])));
        }
        for (var i = 1; i < parsed.Count; i++)
            if (parsed[i].Time - parsed[i - 1].Time != Hour) throw new ApiError(422, "Historical candles have gaps or duplicate intervals.");
        if (parsed.Any(r => r.Time > now / Hour * Hour + Hour)) throw new ApiError(422, "Future candle timestamps.");
        var closed = parsed.Where(r => r.Time <= now).TakeLast(200).ToList();
        if (closed.Count < 100 || now - closed[^1].Time > 2 * Hour) throw new ApiError(422, "Insufficient or stale closed-candle history.");
        return new AnalysisData(market, "1h", "closed-candle", market.Source == "gold" ? "PAXG/USD" : null, closed.Select(r => r.Close).ToArray(), closed[^1].Time, now);
    }

    /// <summary>Daily reference rates from Frankfurter; USD/EUR is derived as 1 / EUR/USD and labelled as such.</summary>
    public static AnalysisData ParseForex(JsonNode? raw, AnalysisMarket market, long now)
    {
        if (raw is not JsonArray rows || rows.Count > 400) throw new ApiError(422, "Invalid daily reference history.");
        var parts = (market.Pair == "USD/EUR" ? "EUR/USD" : market.Pair).Split('/');
        var points = new List<(string Date, double Value)>();
        foreach (var node in rows)
        {
            var row = node as JsonObject ?? throw new ApiError(422, "Invalid daily reference history.");
            if (row["base"]?.ToString() != parts[0] || row["quote"]?.ToString() != parts[1])
                throw new ApiError(422, "Forex response belongs to a different pair.");
            var date = row["date"]?.ToString();
            if (date is null || !DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
                throw new ApiError(422, "Invalid observation date.");
            var rate = row["rate"]?.GetValue<double>() ?? 0;
            if (!double.IsFinite(rate) || rate <= 0) throw new ApiError(422, "Invalid market price.");
            points.Add((date, market.Pair == "USD/EUR" ? 1 / rate : rate));
        }
        points.Sort((a, b) => string.CompareOrdinal(a.Date, b.Date));
        var today = DateTimeOffset.FromUnixTimeMilliseconds(now).ToString("yyyy-MM-dd");
        for (var i = 0; i < points.Count; i++)
        {
            if (string.CompareOrdinal(points[i].Date, today) > 0 || (i > 0 && points[i].Date == points[i - 1].Date)
                || (i > 0 && DateOnly.Parse(points[i].Date).DayNumber - DateOnly.Parse(points[i - 1].Date).DayNumber > 7))
                throw new ApiError(422, "Daily reference dates are invalid, duplicated, or have long gaps.");
        }
        var recent = points.TakeLast(200).ToList();
        var dataAsOf = recent.Count == 0 ? 0 : new DateTimeOffset(DateOnly.Parse(recent[^1].Date).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).ToUnixTimeMilliseconds();
        if (recent.Count < 100 || now - dataAsOf > 5 * Day)
            throw new ApiError(422, "Insufficient or stale daily reference history. At least 100 observations are required.");
        return new AnalysisData(market, "1d", "daily-reference", market.Pair == "USD/EUR" ? "EUR/USD" : null,
            recent.Select(p => p.Value).ToArray(), dataAsOf, now);
    }
}
