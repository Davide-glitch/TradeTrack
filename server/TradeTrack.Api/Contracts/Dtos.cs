using System.Globalization;
using System.Text.Json.Serialization;
using TradeTrack.Api.Data;

namespace TradeTrack.Api.Contracts;

// JSON field names match the TypeScript types the mobile app already uses
// (some are snake_case for historical reasons), so the screens did not need rewriting.

public record RegisterRequest(string Email, string Password, string DisplayName);
public record LoginRequest(string Email, string Password);
public record UserDto(int Id, string Email, string DisplayName);
public record AuthResponse(string Token, DateTime ExpiresAt, UserDto User);

public record TradeDto(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("instrument")] string Instrument,
    [property: JsonPropertyName("direction")] string Direction,
    [property: JsonPropertyName("entryPrice")] decimal EntryPrice,
    [property: JsonPropertyName("exitPrice")] decimal ExitPrice,
    [property: JsonPropertyName("positionSize")] decimal PositionSize,
    [property: JsonPropertyName("pnl")] decimal Pnl,
    [property: JsonPropertyName("session")] string Session,
    [property: JsonPropertyName("strategy")] string Strategy,
    [property: JsonPropertyName("emotion")] string Emotion,
    [property: JsonPropertyName("durationMinutes")] int DurationMinutes,
    [property: JsonPropertyName("tradeDate")] string TradeDate,
    [property: JsonPropertyName("notes")] string Notes,
    [property: JsonPropertyName("isDemo")] int IsDemo,
    [property: JsonPropertyName("session_id")] int? SessionId,
    [property: JsonPropertyName("timestamp")] string? Timestamp)
{
    public static TradeDto From(Trade t) => new(t.Id, t.Instrument, t.Direction, t.EntryPrice, t.ExitPrice, t.PositionSize, t.Pnl,
        t.MarketSession, t.Strategy, t.Emotion, t.DurationMinutes, t.TradeDate, t.Notes, t.IsDemo ? 1 : 0, t.SessionId, Time.Iso(t.Timestamp));
}

public record TradeInput(
    [property: JsonPropertyName("instrument")] string? Instrument,
    [property: JsonPropertyName("direction")] string? Direction,
    [property: JsonPropertyName("entryPrice")] decimal EntryPrice,
    [property: JsonPropertyName("exitPrice")] decimal ExitPrice,
    [property: JsonPropertyName("positionSize")] decimal PositionSize,
    [property: JsonPropertyName("pnl")] decimal Pnl,
    [property: JsonPropertyName("session")] string? Session,
    [property: JsonPropertyName("strategy")] string? Strategy,
    [property: JsonPropertyName("emotion")] string? Emotion,
    [property: JsonPropertyName("durationMinutes")] int DurationMinutes,
    /// <summary>Local calendar date on the device (YYYY-MM-DD); the server cannot know the user's time zone.</summary>
    [property: JsonPropertyName("tradeDate")] string? TradeDate,
    [property: JsonPropertyName("notes")] string? Notes,
    [property: JsonPropertyName("isDemo")] int IsDemo,
    /// <summary>ISO time of the trade. Omitted/null on create means "now" (server clock).</summary>
    [property: JsonPropertyName("timestamp")] string? Timestamp);

public record SessionDto(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("start_time")] string StartTime,
    [property: JsonPropertyName("end_time")] string? EndTime,
    [property: JsonPropertyName("duration")] double? Duration,
    [property: JsonPropertyName("status")] string Status)
{
    public static SessionDto From(TradingSession s) => new(s.Id, Time.Iso(s.StartTime)!, Time.Iso(s.EndTime), s.DurationSeconds, s.Status);
}

public record CheckInInput(
    [property: JsonPropertyName("mood")] string? Mood,
    [property: JsonPropertyName("stress")] int Stress,
    [property: JsonPropertyName("notes")] string? Notes);

public record StartSessionRequest([property: JsonPropertyName("checkIn")] CheckInInput? CheckIn);

public record CheckInDto(
    [property: JsonPropertyName("session_id")] int SessionId,
    [property: JsonPropertyName("phase")] string Phase,
    [property: JsonPropertyName("mood")] string Mood,
    [property: JsonPropertyName("stress")] int Stress,
    [property: JsonPropertyName("notes")] string Notes,
    [property: JsonPropertyName("recorded_at")] string RecordedAt)
{
    public static CheckInDto From(SessionCheckIn c) => new(c.SessionId, c.Phase, c.Mood, c.Stress, c.Notes, Time.Iso(c.RecordedAt)!);
}

public record CoachPreferencesDto(
    [property: JsonPropertyName("frequentTrades")] int FrequentTrades,
    [property: JsonPropertyName("windowMinutes")] int WindowMinutes,
    [property: JsonPropertyName("consecutiveLosses")] int ConsecutiveLosses,
    [property: JsonPropertyName("longSessionMinutes")] int LongSessionMinutes)
{
    public static CoachPreferencesDto From(CoachPreferences p) => new(p.FrequentTrades, p.WindowMinutes, p.ConsecutiveLosses, p.LongSessionMinutes);
}

public record CoachStateDto(
    [property: JsonPropertyName("session_id")] int SessionId,
    [property: JsonPropertyName("dismissed_key")] string DismissedKey,
    [property: JsonPropertyName("break_until")] string? BreakUntil)
{
    public static CoachStateDto From(CoachSessionState s) => new(s.SessionId, s.DismissedKey, Time.Iso(s.BreakUntil));
}

public record CoachStateInput(
    [property: JsonPropertyName("dismissedKey")] string? DismissedKey,
    [property: JsonPropertyName("breakUntil")] string? BreakUntil);

public static class Time
{
    /// <summary>SQL Server returns DateTime without a kind; all stored times are UTC.</summary>
    public static string? Iso(DateTime? value) => value is null ? null
        : DateTime.SpecifyKind(value.Value, DateTimeKind.Utc).ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    public static bool TryParseUtc(string? value, out DateTime utc)
    {
        utc = default;
        if (string.IsNullOrWhiteSpace(value)) return false;
        if (!DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed)) return false;
        utc = parsed.UtcDateTime;
        return true;
    }
}
