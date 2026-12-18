using Microsoft.EntityFrameworkCore;

namespace TradeTrack.Api.Data;

/// <summary>
/// Entity Framework Core model of the TradeTrack SQL Server database.
/// Business rules are enforced by the database itself (CHECK constraints, keys, a filtered unique index),
/// not only by the API code.
/// </summary>
public class TradeTrackDbContext(DbContextOptions<TradeTrackDbContext> options) : DbContext(options)
{
    public static readonly string[] Moods = ["Calm", "Confident", "Excited", "Nervous", "Stressed", "Frustrated"];

    public DbSet<User> Users => Set<User>();
    public DbSet<TradingSession> Sessions => Set<TradingSession>();
    public DbSet<Trade> Trades => Set<Trade>();
    public DbSet<SessionCheckIn> CheckIns => Set<SessionCheckIn>();
    public DbSet<CoachPreferences> CoachPreferences => Set<CoachPreferences>();
    public DbSet<CoachSessionState> CoachSessionStates => Set<CoachSessionState>();
    public DbSet<AnalysisCacheEntry> AnalysisCache => Set<AnalysisCacheEntry>();
    public DbSet<AiUsage> AiUsage => Set<AiUsage>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<User>(e =>
        {
            e.ToTable("Users");
            e.Property(u => u.Email).HasMaxLength(254).IsRequired();
            e.Property(u => u.DisplayName).HasMaxLength(60).IsRequired();
            e.Property(u => u.PasswordHash).HasMaxLength(200).IsRequired();
            e.HasIndex(u => u.Email).IsUnique();
        });

        model.Entity<TradingSession>(e =>
        {
            e.ToTable("TradingSessions", t =>
            {
                t.HasCheckConstraint("CK_TradingSessions_Status", "[Status] IN ('active', 'completed')");
                t.HasCheckConstraint("CK_TradingSessions_State",
                    "([Status] = 'active' AND [EndTime] IS NULL AND [DurationSeconds] IS NULL) OR " +
                    "([Status] = 'completed' AND [EndTime] IS NOT NULL AND [DurationSeconds] >= 0)");
            });
            e.Property(s => s.Status).HasMaxLength(16).IsRequired();
            e.HasOne(s => s.User).WithMany(u => u.Sessions).HasForeignKey(s => s.UserId).OnDelete(DeleteBehavior.Cascade);
            // At most ONE active session per user, guaranteed by SQL Server even under simultaneous requests.
            e.HasIndex(s => s.UserId).IsUnique().HasFilter("[Status] = 'active'").HasDatabaseName("UX_TradingSessions_OneActivePerUser");
            e.HasIndex(s => new { s.UserId, s.StartTime });
        });

        model.Entity<Trade>(e =>
        {
            e.ToTable("Trades", t =>
            {
                t.HasCheckConstraint("CK_Trades_Direction", "[Direction] IN ('BUY', 'SELL')");
                t.HasCheckConstraint("CK_Trades_PositivePrices", "[EntryPrice] > 0 AND [ExitPrice] > 0 AND [PositionSize] > 0");
                t.HasCheckConstraint("CK_Trades_Duration", "[DurationMinutes] >= 0");
                t.HasCheckConstraint("CK_Trades_DemoHasNoSession", "[IsDemo] = 0 OR [SessionId] IS NULL");
            });
            e.Property(t => t.Instrument).HasMaxLength(20).IsRequired();
            e.Property(t => t.Direction).HasMaxLength(4).IsRequired();
            e.Property(t => t.EntryPrice).HasPrecision(18, 8);
            e.Property(t => t.ExitPrice).HasPrecision(18, 8);
            e.Property(t => t.PositionSize).HasPrecision(18, 8);
            e.Property(t => t.Pnl).HasPrecision(18, 2);
            e.Property(t => t.MarketSession).HasMaxLength(40);
            e.Property(t => t.Strategy).HasMaxLength(60).IsRequired();
            e.Property(t => t.Emotion).HasMaxLength(20).IsRequired();
            e.Property(t => t.TradeDate).HasMaxLength(10).IsFixedLength().IsUnicode(false).IsRequired();
            e.Property(t => t.Notes).HasMaxLength(2000);
            e.HasOne(t => t.User).WithMany(u => u.Trades).HasForeignKey(t => t.UserId).OnDelete(DeleteBehavior.Cascade);
            // NoAction: SQL Server forbids two cascade paths (User → Trades and User → Sessions → Trades).
            e.HasOne(t => t.TradingSession).WithMany(s => s.Trades).HasForeignKey(t => t.SessionId).OnDelete(DeleteBehavior.NoAction);
            e.HasIndex(t => new { t.UserId, t.IsDemo, t.TradeDate });
            e.HasIndex(t => t.SessionId);
        });

        model.Entity<SessionCheckIn>(e =>
        {
            var moods = string.Join(", ", Moods.Select(m => $"'{m}'"));
            e.ToTable("SessionCheckIns", t =>
            {
                t.HasCheckConstraint("CK_SessionCheckIns_Phase", "[Phase] IN ('before', 'after')");
                t.HasCheckConstraint("CK_SessionCheckIns_Mood", $"[Mood] IN ({moods})");
                t.HasCheckConstraint("CK_SessionCheckIns_Stress", "[Stress] BETWEEN 1 AND 5");
            });
            e.HasKey(c => new { c.SessionId, c.Phase });
            e.Property(c => c.Phase).HasMaxLength(6);
            e.Property(c => c.Mood).HasMaxLength(20).IsRequired();
            e.Property(c => c.Notes).HasMaxLength(1000);
            e.HasOne(c => c.TradingSession).WithMany(s => s.CheckIns).HasForeignKey(c => c.SessionId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<CoachPreferences>(e =>
        {
            e.ToTable("CoachPreferences", t =>
            {
                t.HasCheckConstraint("CK_CoachPreferences_Ranges",
                    "[FrequentTrades] BETWEEN 2 AND 100 AND [WindowMinutes] BETWEEN 1 AND 240 AND " +
                    "[ConsecutiveLosses] BETWEEN 2 AND 20 AND [LongSessionMinutes] BETWEEN 15 AND 720");
            });
            e.HasKey(p => p.UserId);
            e.HasOne(p => p.User).WithOne(u => u.CoachPreferences).HasForeignKey<CoachPreferences>(p => p.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<CoachSessionState>(e =>
        {
            e.ToTable("CoachSessionStates");
            e.HasKey(s => s.SessionId);
            e.Property(s => s.DismissedKey).HasMaxLength(2000);
            e.HasOne(s => s.TradingSession).WithOne(t => t.CoachState).HasForeignKey<CoachSessionState>(s => s.SessionId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<AnalysisCacheEntry>(e =>
        {
            e.ToTable("AnalysisCache");
            e.HasKey(a => new { a.Source, a.Pair });
            e.Property(a => a.Source).HasMaxLength(20);
            e.Property(a => a.Pair).HasMaxLength(20);
            e.Property(a => a.ProposalJson).IsRequired();
        });

        model.Entity<AiUsage>(e =>
        {
            e.ToTable("AiUsage", t => t.HasCheckConstraint("CK_AiUsage_Calls", "[Calls] >= 0"));
            e.HasKey(a => new { a.UserId, a.Day });
            e.HasOne(a => a.User).WithMany().HasForeignKey(a => a.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(a => a.Day);
        });
    }
}
