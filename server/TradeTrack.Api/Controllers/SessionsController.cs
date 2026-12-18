using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using TradeTrack.Api.Auth;
using TradeTrack.Api.Contracts;
using TradeTrack.Api.Data;
using TradeTrack.Api.Services;

namespace TradeTrack.Api.Controllers;

/// <summary>Personal trading sessions and the before/after feelings check-ins.</summary>
[ApiController]
[Authorize]
[Route("api")]
public class SessionsController(TradeTrackDbContext db) : ControllerBase
{
    [HttpGet("sessions")]
    public async Task<List<SessionDto>> GetSessions()
    {
        var userId = User.UserId();
        var rows = await db.Sessions.AsNoTracking().Where(s => s.UserId == userId)
            .OrderByDescending(s => s.StartTime).ThenByDescending(s => s.Id).ToListAsync();
        return rows.Select(SessionDto.From).ToList();
    }

    /// <summary>Start a session, optionally with a "before" check-in, in ONE transaction (both or nothing).</summary>
    [HttpPost("sessions")]
    public async Task<ActionResult<SessionDto>> Start(StartSessionRequest? request)
    {
        if (request?.CheckIn is { } checkIn) JournalRules.ValidateCheckIn(checkIn);
        var userId = User.UserId();
        if (await db.Sessions.AnyAsync(s => s.UserId == userId && s.Status == SessionStatus.Active))
            throw ApiError.Conflict("A session is already active. End it before starting another.");

        var now = DateTime.UtcNow;
        var session = new TradingSession { UserId = userId, StartTime = now, Status = SessionStatus.Active };
        if (request?.CheckIn is { } c)
            session.CheckIns.Add(new SessionCheckIn { Phase = "before", Mood = c.Mood!, Stress = c.Stress, Notes = (c.Notes ?? "").Trim(), RecordedAt = now });
        db.Sessions.Add(session);
        try
        {
            await db.SaveChangesAsync(); // EF wraps the session + check-in INSERTs in one transaction.
        }
        catch (DbUpdateException e) when (e.InnerException is SqlException { Number: 2601 or 2627 })
        {
            // Two simultaneous "start" taps: the filtered unique index lets only one win.
            throw ApiError.Conflict("A session is already active. End it before starting another.");
        }
        return Created($"/api/sessions/{session.Id}", SessionDto.From(session));
    }

    [HttpPost("sessions/{id:int}/end")]
    public async Task<ActionResult<SessionDto>> End(int id)
    {
        var userId = User.UserId();
        var session = await db.Sessions.SingleOrDefaultAsync(s => s.Id == id && s.UserId == userId && s.Status == SessionStatus.Active)
            ?? throw ApiError.Conflict("This session is already ended or no longer exists.");
        var end = DateTime.UtcNow;
        session.EndTime = end;
        session.DurationSeconds = Math.Max(0, (end - session.StartTime).TotalSeconds);
        session.Status = SessionStatus.Completed;
        await db.SaveChangesAsync();
        return SessionDto.From(session);
    }

    [HttpGet("checkins")]
    public async Task<List<CheckInDto>> GetCheckIns()
    {
        var userId = User.UserId();
        var rows = await db.CheckIns.AsNoTracking().Where(c => c.TradingSession!.UserId == userId)
            .OrderByDescending(c => c.RecordedAt).ToListAsync();
        return rows.Select(CheckInDto.From).ToList();
    }

    [HttpPost("sessions/{id:int}/checkins/after")]
    public async Task<ActionResult<CheckInDto>> SaveAfter(int id, CheckInInput input)
    {
        JournalRules.ValidateCheckIn(input);
        var userId = User.UserId();
        var session = await db.Sessions.SingleOrDefaultAsync(s => s.Id == id && s.UserId == userId && s.Status == SessionStatus.Completed)
            ?? throw ApiError.Conflict("End this session before adding an after-session check-in.");
        if (await db.CheckIns.AnyAsync(c => c.SessionId == session.Id && c.Phase == "after"))
            throw ApiError.Conflict("This session already has an after-session check-in.");
        var checkIn = new SessionCheckIn
        {
            SessionId = session.Id, Phase = "after", Mood = input.Mood!, Stress = input.Stress,
            Notes = (input.Notes ?? "").Trim(), RecordedAt = DateTime.UtcNow,
        };
        db.CheckIns.Add(checkIn);
        await db.SaveChangesAsync();
        return Created($"/api/checkins", CheckInDto.From(checkIn));
    }
}
