using System.Text.RegularExpressions;
using TradeTrack.Api.Contracts;
using TradeTrack.Api.Data;

namespace TradeTrack.Api.Services;

/// <summary>
/// Server-side validation for journal data. The app validates too, but the server never trusts the client;
/// SQL Server CHECK constraints are the third and final line of defence.
/// </summary>
public static partial class JournalRules
{
    /// <summary>Device clocks may differ slightly from the server clock.</summary>
    public static readonly TimeSpan ClockTolerance = TimeSpan.FromMinutes(2);

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}$")]
    private static partial Regex DateKey();

    public static void ValidateTrade(TradeInput t)
    {
        if (t.EntryPrice <= 0 || t.ExitPrice <= 0 || t.PositionSize <= 0)
            throw ApiError.BadRequest("Prices and position size must be positive finite numbers.");
        if (t.DurationMinutes < 0)
            throw ApiError.BadRequest("Duration must be a non-negative whole number of minutes.");
        if (string.IsNullOrWhiteSpace(t.Instrument) || string.IsNullOrWhiteSpace(t.Strategy) || t.Direction is not ("BUY" or "SELL"))
            throw ApiError.BadRequest("Instrument, direction and strategy are required.");
        if (t.Instrument.Trim().Length > 20 || t.Strategy.Trim().Length > 60 || (t.Notes?.Length ?? 0) > 2000 || (t.Emotion?.Length ?? 0) > 20)
            throw ApiError.BadRequest("A text field is too long.");
        if (t.IsDemo is not (0 or 1)) throw ApiError.BadRequest("Invalid data source.");
        if (t.TradeDate is null || !DateKey().IsMatch(t.TradeDate) || !DateOnly.TryParseExact(t.TradeDate, "yyyy-MM-dd", out _))
            throw ApiError.BadRequest("Trade date must be YYYY-MM-DD.");
    }

    public static void ValidateTimestamp(DateTime utc, TradingSession? session)
    {
        if (utc > DateTime.UtcNow + ClockTolerance)
            throw ApiError.BadRequest("Enter a valid date and time that is not in the future.");
        if (session is not null && (utc < session.StartTime - ClockTolerance || (session.EndTime is { } end && utc > end + ClockTolerance)))
            throw ApiError.BadRequest("The trade time must be within its personal session.");
    }

    public static void ValidateCheckIn(CheckInInput input)
    {
        if (input.Mood is null || !TradeTrackDbContext.Moods.Contains(input.Mood) || input.Stress is < 1 or > 5)
            throw ApiError.BadRequest("Choose a mood and a stress level from 1 to 5.");
        if ((input.Notes?.Length ?? 0) > 1000) throw ApiError.BadRequest("Notes must be at most 1000 characters.");
    }

    public static void ValidatePreferences(CoachPreferencesDto p)
    {
        (string Name, int Value, int Min, int Max)[] ranges =
        [
            ("frequentTrades", p.FrequentTrades, 2, 100), ("windowMinutes", p.WindowMinutes, 1, 240),
            ("consecutiveLosses", p.ConsecutiveLosses, 2, 20), ("longSessionMinutes", p.LongSessionMinutes, 15, 720),
        ];
        foreach (var (name, value, min, max) in ranges)
            if (value < min || value > max) throw ApiError.BadRequest($"{name} must be a whole number from {min} to {max}.");
    }

    public static void Apply(Trade target, TradeInput t)
    {
        target.Instrument = t.Instrument!.Trim().ToUpperInvariant();
        target.Direction = t.Direction!;
        target.EntryPrice = t.EntryPrice;
        target.ExitPrice = t.ExitPrice;
        target.PositionSize = t.PositionSize;
        target.Pnl = Math.Round(t.Pnl, 2);
        target.Strategy = t.Strategy!.Trim();
        target.Emotion = t.Emotion ?? "";
        target.DurationMinutes = t.DurationMinutes;
        target.TradeDate = t.TradeDate!;
        target.Notes = (t.Notes ?? "").Trim();
    }
}
