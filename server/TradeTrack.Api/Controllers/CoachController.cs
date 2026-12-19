using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TradeTrack.Api.Analysis;
using TradeTrack.Api.Auth;
using TradeTrack.Api.Contracts;
using TradeTrack.Api.Data;
using TradeTrack.Api.Services;

namespace TradeTrack.Api.Controllers;

/// <summary>Anti-tilt coach settings and per-session coach state (dismissed alert, 5-minute break).</summary>
[ApiController]
[Authorize]
[Route("api/coach")]
public class CoachController(TradeTrackDbContext db, CoachAdviceService coach) : ControllerBase
{
    /// <summary>Friendly AI coaching from the user's own journal. Body: { "provider": "Groq" | "Local", "focus": "overall" | "performance" | "sessions" }.</summary>
    [HttpPost("ai-advice")]
    public Task<CoachAdvice> AiAdvice(CoachAdviceRequest request, CancellationToken ct) => coach.AdviseAsync(User.UserId(), request, ct);

    [HttpGet("preferences")]
    public async Task<CoachPreferencesDto> GetPreferences()
    {
        var userId = User.UserId();
        var prefs = await db.CoachPreferences.AsNoTracking().SingleOrDefaultAsync(p => p.UserId == userId) ?? new CoachPreferences();
        return CoachPreferencesDto.From(prefs);
    }

    [HttpPut("preferences")]
    public async Task<CoachPreferencesDto> SavePreferences(CoachPreferencesDto input)
    {
        JournalRules.ValidatePreferences(input);
        var userId = User.UserId();
        var prefs = await db.CoachPreferences.SingleOrDefaultAsync(p => p.UserId == userId);
        if (prefs is null) db.CoachPreferences.Add(prefs = new CoachPreferences { UserId = userId });
        prefs.FrequentTrades = input.FrequentTrades;
        prefs.WindowMinutes = input.WindowMinutes;
        prefs.ConsecutiveLosses = input.ConsecutiveLosses;
        prefs.LongSessionMinutes = input.LongSessionMinutes;
        await db.SaveChangesAsync();
        return CoachPreferencesDto.From(prefs);
    }

    [HttpGet("states")]
    public async Task<List<CoachStateDto>> GetStates()
    {
        var userId = User.UserId();
        var rows = await db.CoachSessionStates.AsNoTracking().Where(s => s.TradingSession!.UserId == userId).ToListAsync();
        return rows.Select(CoachStateDto.From).ToList();
    }

    /// <summary>Save "observations dismissed" or start/finish a 5-minute break for the ACTIVE session.</summary>
    [HttpPut("states/{sessionId:int}")]
    public async Task<CoachStateDto> SaveState(int sessionId, CoachStateInput input)
    {
        DateTime? breakUntil = null;
        if (input.BreakUntil is not null)
        {
            if (!Time.TryParseUtc(input.BreakUntil, out var until) || until > DateTime.UtcNow.AddMinutes(6))
                throw ApiError.BadRequest("Invalid break time.");
            breakUntil = until;
        }
        if ((input.DismissedKey?.Length ?? 0) > 2000) throw ApiError.BadRequest("Invalid coaching state.");
        var userId = User.UserId();
        var active = await db.Sessions.AnyAsync(s => s.Id == sessionId && s.UserId == userId && s.Status == SessionStatus.Active);
        if (!active) throw ApiError.Conflict("This session is no longer active.");
        var state = await db.CoachSessionStates.SingleOrDefaultAsync(s => s.SessionId == sessionId);
        if (state is null) db.CoachSessionStates.Add(state = new CoachSessionState { SessionId = sessionId });
        state.DismissedKey = input.DismissedKey ?? "";
        state.BreakUntil = breakUntil;
        await db.SaveChangesAsync();
        return CoachStateDto.From(state);
    }
}
