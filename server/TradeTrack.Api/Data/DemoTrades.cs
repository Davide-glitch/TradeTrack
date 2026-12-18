namespace TradeTrack.Api.Data;

/// <summary>The 30 read-only demo trades every new account receives (same data as the original app).</summary>
public static class DemoTrades
{
    public static List<Trade> Create(int userId, DateOnly today)
    {
        string[] instruments = ["XAU/USD", "EUR/USD", "GBP/USD", "USD/JPY", "BTC/USD"];
        string[] sessions = ["London", "New York", "Tokyo", "Sydney", "London/NY Overlap"];
        string[] strategies = ["Breakout", "Trend Following", "Support/Resistance", "Scalping", "Mean Reversion"];
        string[] emotions = ["Calm", "Confident", "Stressed", "Frustrated", "Nervous", "Excited"];
        var trades = new List<Trade>();
        for (var i = 1; i <= 30; i++)
        {
            var instrument = instruments[i % instruments.Length];
            var emotion = emotions[i % emotions.Length];
            // Realistic correlation for the demo: calm / confident trades perform better.
            var negative = emotion is "Stressed" or "Frustrated" or "Nervous";
            var win = negative ? i % 4 == 0 : i % 3 != 0;
            decimal baseAmount = instrument is "XAU/USD" or "BTC/USD" ? 140 : 85;
            var pnl = win
                ? Math.Round(baseAmount + (i * 13) % 120, 2)
                : -Math.Round(baseAmount * 0.85m + (i * 17) % 110, 2);
            trades.Add(new Trade
            {
                UserId = userId,
                Instrument = instrument,
                Direction = i % 2 == 0 ? "BUY" : "SELL",
                EntryPrice = instrument == "XAU/USD" ? 2650.5m : instrument == "BTC/USD" ? 68400m : 1.085m,
                ExitPrice = instrument == "XAU/USD" ? 2662.0m : instrument == "BTC/USD" ? 68950m : 1.089m,
                PositionSize = 1.0m,
                Pnl = pnl,
                MarketSession = sessions[i % sessions.Length],
                Strategy = strategies[i % strategies.Length],
                Emotion = emotion,
                DurationMinutes = 15 + (i * 12) % 180,
                TradeDate = today.AddDays(-(30 - i)).ToString("yyyy-MM-dd"),
                Notes = win ? "Followed trading plan rules." : "Entered too early before confirmation.",
                IsDemo = true,
            });
        }
        return trades;
    }
}
