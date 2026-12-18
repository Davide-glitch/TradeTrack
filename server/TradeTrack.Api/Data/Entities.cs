namespace TradeTrack.Api.Data;

/// <summary>A registered TradeTrack user. Passwords are stored only as salted hashes.</summary>
public class User
{
    public int Id { get; set; }
    public string Email { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public DateTime CreatedAt { get; set; }

    public List<Trade> Trades { get; set; } = [];
    public List<TradingSession> Sessions { get; set; } = [];
    public CoachPreferences? CoachPreferences { get; set; }
}

/// <summary>A personal trading session. Only one may be active per user (filtered unique index).</summary>
public class TradingSession
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public User? User { get; set; }
    public DateTime StartTime { get; set; }
    public DateTime? EndTime { get; set; }
    /// <summary>Elapsed seconds; null while the session is active.</summary>
    public double? DurationSeconds { get; set; }
    /// <summary>"active" or "completed".</summary>
    public string Status { get; set; } = SessionStatus.Active;

    public List<Trade> Trades { get; set; } = [];
    public List<SessionCheckIn> CheckIns { get; set; } = [];
    public CoachSessionState? CoachState { get; set; }
}

public static class SessionStatus
{
    public const string Active = "active";
    public const string Completed = "completed";
}

/// <summary>One journal entry. Demo examples (IsDemo) are read-only and never belong to a session.</summary>
public class Trade
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public User? User { get; set; }
    public int? SessionId { get; set; }
    public TradingSession? TradingSession { get; set; }

    public string Instrument { get; set; } = "";
    /// <summary>"BUY" or "SELL".</summary>
    public string Direction { get; set; } = "BUY";
    public decimal EntryPrice { get; set; }
    public decimal ExitPrice { get; set; }
    public decimal PositionSize { get; set; }
    public decimal Pnl { get; set; }
    /// <summary>Legacy market-session label (e.g. "London"), kept for demo examples.</summary>
    public string MarketSession { get; set; } = "";
    public string Strategy { get; set; } = "";
    public string Emotion { get; set; } = "";
    public int DurationMinutes { get; set; }
    /// <summary>Local calendar date of the trade (YYYY-MM-DD) as recorded by the device.</summary>
    public string TradeDate { get; set; } = "";
    public string Notes { get; set; } = "";
    public bool IsDemo { get; set; }
    /// <summary>Exact UTC time of the trade; null for date-only demo examples.</summary>
    public DateTime? Timestamp { get; set; }
}

/// <summary>How the trader felt before or after a session. Primary key: (SessionId, Phase).</summary>
public class SessionCheckIn
{
    public int SessionId { get; set; }
    public TradingSession? TradingSession { get; set; }
    /// <summary>"before" or "after".</summary>
    public string Phase { get; set; } = "before";
    public string Mood { get; set; } = "";
    public int Stress { get; set; }
    public string Notes { get; set; } = "";
    public DateTime RecordedAt { get; set; }
}

/// <summary>Per-user anti-tilt coaching thresholds (one row per user).</summary>
public class CoachPreferences
{
    public int UserId { get; set; }
    public User? User { get; set; }
    public int FrequentTrades { get; set; } = 5;
    public int WindowMinutes { get; set; } = 30;
    public int ConsecutiveLosses { get; set; } = 3;
    public int LongSessionMinutes { get; set; } = 120;
}

/// <summary>Coach state for one active session: dismissed alert and break timer.</summary>
public class CoachSessionState
{
    public int SessionId { get; set; }
    public TradingSession? TradingSession { get; set; }
    public string DismissedKey { get; set; } = "";
    public DateTime? BreakUntil { get; set; }
}

/// <summary>Latest validated AI proposal per market, shared by all users until it expires.</summary>
public class AnalysisCacheEntry
{
    public string Source { get; set; } = "";
    public string Pair { get; set; } = "";
    public string ProposalJson { get; set; } = "";
    public DateTime GeneratedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
}

/// <summary>AI calls per user per UTC day: enforces the daily limits and cooldown.</summary>
public class AiUsage
{
    public int UserId { get; set; }
    public User? User { get; set; }
    public DateOnly Day { get; set; }
    public int Calls { get; set; }
    public DateTime LastCallAt { get; set; }
}
