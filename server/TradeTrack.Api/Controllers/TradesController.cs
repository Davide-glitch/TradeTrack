using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TradeTrack.Api.Auth;
using TradeTrack.Api.Contracts;
using TradeTrack.Api.Data;
using TradeTrack.Api.Services;

namespace TradeTrack.Api.Controllers;

/// <summary>The trading journal. Every query is filtered by the signed-in user's id from the JWT.</summary>
[ApiController]
[Authorize]
[Route("api/trades")]
public class TradesController(TradeTrackDbContext db) : ControllerBase
{
    /// <summary>All the user's trades (real + demo), newest first. The app filters real vs demo.</summary>
    [HttpGet]
    public async Task<List<TradeDto>> GetAll()
    {
        var userId = User.UserId();
        var rows = await db.Trades.AsNoTracking().Where(t => t.UserId == userId)
            .OrderByDescending(t => t.TradeDate).ThenByDescending(t => t.Timestamp).ThenByDescending(t => t.Id)
            .ToListAsync();
        return rows.Select(TradeDto.From).ToList();
    }

    /// <summary>Record a trade in the user's ACTIVE personal session.</summary>
    [HttpPost]
    public async Task<ActionResult<TradeDto>> Create(TradeInput input)
    {
        JournalRules.ValidateTrade(input);
        if (input.IsDemo == 1) throw ApiError.BadRequest("Demo examples are read-only. Switch to My trades to add a trade.");
        var userId = User.UserId();
        var active = await db.Sessions.SingleOrDefaultAsync(s => s.UserId == userId && s.Status == SessionStatus.Active)
            ?? throw ApiError.Conflict("Start a personal session before adding a trade.");
        var timestamp = DateTime.UtcNow;
        if (input.Timestamp is not null && !Time.TryParseUtc(input.Timestamp, out timestamp))
            throw ApiError.BadRequest("Enter a valid date and time that is not in the future.");
        JournalRules.ValidateTimestamp(timestamp, active);

        var trade = new Trade { UserId = userId, SessionId = active.Id, Timestamp = timestamp, MarketSession = "", IsDemo = false };
        JournalRules.Apply(trade, input);
        db.Trades.Add(trade);
        await db.SaveChangesAsync();
        return Created($"/api/trades/{trade.Id}", TradeDto.From(trade));
    }

    /// <summary>Edit a trade. It keeps its original session, even if that session has ended.</summary>
    [HttpPut("{id:int}")]
    public async Task<ActionResult<TradeDto>> Update(int id, TradeInput input)
    {
        JournalRules.ValidateTrade(input);
        var userId = User.UserId();
        var trade = await db.Trades.Include(t => t.TradingSession).SingleOrDefaultAsync(t => t.Id == id && t.UserId == userId)
            ?? throw ApiError.NotFound("This trade no longer exists.");
        if (trade.IsDemo || input.IsDemo == 1) throw ApiError.BadRequest("Demo examples are read-only.");
        if (input.Timestamp is null)
        {
            if (trade.SessionId is not null) throw ApiError.BadRequest("A session trade needs a date and time.");
            trade.Timestamp = null;
        }
        else
        {
            if (!Time.TryParseUtc(input.Timestamp, out var timestamp)) throw ApiError.BadRequest("Enter a valid date and time that is not in the future.");
            JournalRules.ValidateTimestamp(timestamp, trade.TradingSession);
            trade.Timestamp = timestamp;
        }
        JournalRules.Apply(trade, input);
        await db.SaveChangesAsync();
        return TradeDto.From(trade);
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var userId = User.UserId();
        var trade = await db.Trades.SingleOrDefaultAsync(t => t.Id == id && t.UserId == userId)
            ?? throw ApiError.NotFound("This trade no longer exists.");
        if (trade.IsDemo) throw ApiError.BadRequest("Demo examples are read-only.");
        db.Trades.Remove(trade);
        await db.SaveChangesAsync();
        return NoContent();
    }

    /// <summary>Replace the 30 demo examples (the user's own trades are untouched). One transaction.</summary>
    [HttpPost("demo/reset")]
    public async Task<IActionResult> ResetDemo()
    {
        var userId = User.UserId();
        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.Trades.Where(t => t.UserId == userId && t.IsDemo).ExecuteDeleteAsync();
        db.Trades.AddRange(DemoTrades.Create(userId, DateOnly.FromDateTime(DateTime.Now)));
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return NoContent();
    }
}
