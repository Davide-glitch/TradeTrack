using System.Text.Json;
using System.Text.Json.Nodes;
using TradeTrack.Api.Analysis;
using TradeTrack.Api.Contracts;

namespace TradeTrack.Api.Tests;

/// <summary>
/// The indicator maths and the verified explanation were ported from TypeScript to C#.
/// These tests prove the C# results are identical to the original TypeScript (reference values in Fixtures/ts-parity.json).
/// </summary>
public class ParityTests
{
    private static JsonObject Fixture() => JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ts-parity.json")))!.AsObject();

    [Theory]
    [InlineData("rising")]
    [InlineData("falling")]
    [InlineData("wavy")]
    public void Indicators_match_the_TypeScript_implementation(string name)
    {
        var c = Fixture()[name]!;
        var values = c["values"]!.AsArray().Select(v => v!.GetValue<double>()).ToArray();
        var expected = c["indicators"]!;
        var actual = Indicators.Calculate(values);
        void Same(double a, double e) => Assert.True(Math.Abs(a - e) <= 1e-9 * Math.Max(1, Math.Abs(e)), $"{a} != {e}");
        Same(actual.Rsi14, expected["rsi14"]!.GetValue<double>());
        Same(actual.Sma20, expected["sma20"]!.GetValue<double>());
        Same(actual.Sma50, expected["sma50"]!.GetValue<double>());
        Same(actual.Ema20, expected["ema20"]!.GetValue<double>());
        Same(actual.Ema50, expected["ema50"]!.GetValue<double>());
        Same(actual.Macd.Line, expected["macd"]!["line"]!.GetValue<double>());
        Same(actual.Macd.Signal, expected["macd"]!["signal"]!.GetValue<double>());
        Same(actual.Macd.Histogram, expected["macd"]!["histogram"]!.GetValue<double>());
    }

    [Theory]
    [InlineData("rising")]
    [InlineData("falling")]
    [InlineData("wavy")]
    public void Verified_explanation_text_matches_the_TypeScript_implementation(string name)
    {
        var c = Fixture()[name]!;
        var indicators = Indicators.Calculate(c["values"]!.AsArray().Select(v => v!.GetValue<double>()).ToArray());
        var expected = c["narrative"]!;
        var actual = ExplanationVerifier.FactualNarrative(indicators);
        Assert.Equal(expected["explanation"]!.GetValue<string>(), actual.Explanation);
        Assert.Equal(expected["conflictingSignals"]!.AsArray().Select(x => x!.GetValue<string>()), actual.ConflictingSignals);
        Assert.Equal(expected["risks"]!.AsArray().Select(x => x!.GetValue<string>()), actual.Risks);
        Assert.Equal(expected["uncertaintyExplanation"]!.GetValue<string>(), actual.UncertaintyExplanation);
    }

    [Fact]
    public void Indicators_need_at_least_100_observations() =>
        Assert.Throws<ArgumentException>(() => Indicators.Calculate(Enumerable.Range(1, 99).Select(i => (double)i).ToArray()));

    [Fact]
    public void Model_prose_is_replaced_but_its_action_is_kept()
    {
        var indicators = Indicators.Calculate(Enumerable.Range(1, 120).Select(i => 100 + i * 0.3).ToArray());
        var invented = new ModelProposal("SELL", "Guaranteed 50% profit tomorrow!", ["none"], "medium", "trust me", ["no risk"]);
        var verified = ExplanationVerifier.Verify(invented, indicators);
        Assert.Equal("SELL", verified.Action);
        Assert.StartsWith("Server-verified indicator facts", verified.Explanation);
        Assert.DoesNotContain("Guaranteed", verified.Explanation);
        Assert.Equal("high", verified.Uncertainty);
    }
}

public class ParsingTests
{
    private const long Hour = 3_600_000;

    private static JsonArray BinanceCandles(long lastOpen, int count, Func<int, string>? close = null, long gapAt = -1)
    {
        var rows = new JsonArray();
        for (var i = 0; i < count; i++)
        {
            var open = lastOpen - (count - 1 - i) * Hour + (i >= gapAt && gapAt >= 0 ? Hour : 0);
            rows.Add(new JsonArray(open, "1", "1", "1", close?.Invoke(i) ?? (100 + i).ToString(), "1", open + Hour - 1, "1", 1, "1", "1", "0"));
        }
        return rows;
    }

    [Fact]
    public void Binance_history_keeps_only_closed_candles()
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var currentHourOpen = now / Hour * Hour;
        var data = MarketHistoryService.ParseCrypto(BinanceCandles(currentHourOpen, 201), new AnalysisMarket("binance", "BTC/USDT"), now);
        Assert.Equal(200, data.Values.Length);          // the still-forming candle is excluded
        Assert.Equal(currentHourOpen, data.DataAsOf);    // last closed candle closes at the current hour
        Assert.Equal("1h", data.Interval);
    }

    [Fact]
    public void Gaps_in_candles_are_rejected()
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var error = Assert.Throws<ApiError>(() => MarketHistoryService.ParseCrypto(BinanceCandles(now / Hour * Hour - 2 * Hour, 201, gapAt: 50),
            new AnalysisMarket("binance", "BTC/USDT"), now));
        Assert.Contains("gaps", error.Message);
    }

    [Fact]
    public void Invalid_prices_are_rejected()
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        Assert.Throws<ApiError>(() => MarketHistoryService.ParseCrypto(BinanceCandles(now / Hour * Hour, 201, i => i == 10 ? "-5" : "100"),
            new AnalysisMarket("binance", "BTC/USDT"), now));
    }

    [Fact]
    public void USD_EUR_is_derived_as_the_inverse_of_EUR_USD()
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var rows = new JsonArray();
        for (var i = 129; i >= 0; i--)
            rows.Add(new JsonObject { ["date"] = today.AddDays(-i).ToString("yyyy-MM-dd"), ["base"] = "EUR", ["quote"] = "USD", ["rate"] = 1.25 });
        var data = MarketHistoryService.ParseForex(rows, new AnalysisMarket("frankfurter", "USD/EUR"), now);
        Assert.Equal("EUR/USD", data.DerivedFrom);
        Assert.All(data.Values, v => Assert.Equal(0.8, v, 12));
        Assert.Equal("1d", data.Interval);
    }

    [Fact]
    public void Forex_rows_for_another_pair_are_rejected()
    {
        var rows = new JsonArray(new JsonObject { ["date"] = "2026-11-02", ["base"] = "GBP", ["quote"] = "USD", ["rate"] = 1.3 });
        Assert.Throws<ApiError>(() => MarketHistoryService.ParseForex(rows, new AnalysisMarket("frankfurter", "EUR/USD"), DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
    }

    [Theory]
    [InlineData("""{"action":"HOLD","explanation":"abc","conflictingSignals":["abc"],"uncertainty":"high","uncertaintyExplanation":"abc","risks":["abc"]}""")]
    [InlineData("""{"action":"BUY","explanation":"abc","conflictingSignals":[],"uncertainty":"high","uncertaintyExplanation":"abc","risks":["abc"]}""")]
    [InlineData("""{"action":"BUY","explanation":"abc","conflictingSignals":["abc"],"uncertainty":"low","uncertaintyExplanation":"abc","risks":["abc"]}""")]
    [InlineData("""{"action":"BUY","explanation":"abc","conflictingSignals":["abc"],"uncertainty":"high","uncertaintyExplanation":"abc","risks":["abc"],"targetPrice":99}""")]
    public void Invalid_model_output_is_rejected(string json) =>
        Assert.Throws<FormatException>(() => GroqClient.ParseModelProposal(JsonNode.Parse(json)!));

    [Fact]
    public void Valid_model_output_is_accepted()
    {
        var p = GroqClient.ParseModelProposal(JsonNode.Parse("""{"action":"WAIT","explanation":"abc","conflictingSignals":["abc"],"uncertainty":"medium","uncertaintyExplanation":"abc","risks":["abc"]}""")!);
        Assert.Equal("WAIT", p.Action);
    }

    [Fact]
    public void Proposal_JSON_omits_derivedFrom_when_not_derived()
    {
        var i = Indicators.Calculate(Enumerable.Range(1, 120).Select(x => 100.0 + x).ToArray());
        var p = new AnalysisProposal(1, new AnalysisMarket("kraken", "BTC/USD"), "Groq", "openai/gpt-oss-20b", "req", 1, 2, 1, 1, "1h",
            "closed-candle", null, 120, 220, i, "WAIT", "e", ["c"], "high", "u", ["r"]);
        var json = JsonNode.Parse(JsonSerializer.Serialize(p))!.AsObject();
        Assert.False(json.ContainsKey("derivedFrom"));
        Assert.Equal(2, json["market"]!.AsObject().Count);
    }
}
