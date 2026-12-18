namespace TradeTrack.Api.Analysis;

/// <summary>
/// Technical indicators, ported 1:1 from the app's utils/indicators.ts:
/// SMA-seeded EMA, Wilder-smoothed RSI(14), SMA/EMA(20, 50) and MACD(12, 26, 9).
/// </summary>
public static class Indicators
{
    public static List<double> EmaSeries(IReadOnlyList<double> values, int period)
    {
        if (period < 1 || values.Count < period || values.Any(v => !double.IsFinite(v)))
            throw new ArgumentException("Insufficient or invalid EMA data.");
        var current = values.Take(period).Sum() / period;
        var result = new List<double> { current };
        var alpha = 2.0 / (period + 1);
        for (var i = period; i < values.Count; i++)
        {
            current += alpha * (values[i] - current);
            result.Add(current);
        }
        return result;
    }

    public static double Rsi(IReadOnlyList<double> values, int period = 14)
    {
        if (period < 1 || values.Count <= period || values.Any(v => !double.IsFinite(v) || v <= 0))
            throw new ArgumentException("Insufficient or invalid RSI data.");
        double gain = 0, loss = 0;
        for (var i = 1; i <= period; i++)
        {
            var change = values[i] - values[i - 1];
            gain += Math.Max(0, change);
            loss += Math.Max(0, -change);
        }
        gain /= period;
        loss /= period;
        for (var i = period + 1; i < values.Count; i++)
        {
            var change = values[i] - values[i - 1];
            gain = (gain * (period - 1) + Math.Max(0, change)) / period;
            loss = (loss * (period - 1) + Math.Max(0, -change)) / period;
        }
        return gain == 0 && loss == 0 ? 50 : loss == 0 ? 100 : 100 - 100 / (1 + gain / loss);
    }

    public static IndicatorSet Calculate(IReadOnlyList<double> values)
    {
        if (values.Count < 100 || values.Any(v => !double.IsFinite(v) || v <= 0))
            throw new ArgumentException("Analysis requires at least 100 valid historical observations.");
        double Sma(int p) => values.Skip(values.Count - p).Sum() / p;
        var fast = EmaSeries(values, 12);
        var slow = EmaSeries(values, 26);
        var lines = slow.Select((value, i) => fast[i + 14] - value).ToList();
        var line = lines[^1];
        var signal = EmaSeries(lines, 9)[^1];
        var result = new IndicatorSet(Rsi(values), Sma(20), Sma(50), EmaSeries(values, 20)[^1], EmaSeries(values, 50)[^1],
            new Macd(line, signal, line - signal));
        double[] all = [result.Rsi14, result.Sma20, result.Sma50, result.Ema20, result.Ema50, line, signal, line - signal];
        if (all.Any(v => !double.IsFinite(v))) throw new ArgumentException("Indicators could not be calculated reliably.");
        return result;
    }
}
