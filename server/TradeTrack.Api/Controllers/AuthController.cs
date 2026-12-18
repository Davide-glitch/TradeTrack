using System.Net.Mail;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TradeTrack.Api.Auth;
using TradeTrack.Api.Contracts;
using TradeTrack.Api.Data;

namespace TradeTrack.Api.Controllers;

/// <summary>Register, log in, and read the current user. Passwords are hashed (PBKDF2) and never returned.</summary>
[ApiController]
[Route("api/auth")]
public class AuthController(TradeTrackDbContext db, JwtTokenService tokens, IPasswordHasher<User> hasher) : ControllerBase
{
    [HttpPost("register")]
    [AllowAnonymous]
    public async Task<ActionResult<AuthResponse>> Register(RegisterRequest request)
    {
        var email = (request.Email ?? "").Trim().ToLowerInvariant();
        var name = (request.DisplayName ?? "").Trim();
        if (!MailAddress.TryCreate(email, out _) || email.Length > 254) throw ApiError.BadRequest("Enter a valid email address.");
        if (name.Length is < 1 or > 60) throw ApiError.BadRequest("Enter a display name (1–60 characters).");
        if ((request.Password ?? "").Length is < 8 or > 128) throw ApiError.BadRequest("Password must be 8–128 characters.");
        if (await db.Users.AnyAsync(u => u.Email == email)) throw ApiError.Conflict("An account with this email already exists.");

        var user = new User { Email = email, DisplayName = name, CreatedAt = DateTime.UtcNow };
        user.PasswordHash = hasher.HashPassword(user, request.Password!);
        user.CoachPreferences = new CoachPreferences();
        // One transaction: the user, default coach settings and 30 demo examples are saved together.
        await using var transaction = await db.Database.BeginTransactionAsync();
        db.Users.Add(user);
        await db.SaveChangesAsync();
        db.Trades.AddRange(DemoTrades.Create(user.Id, DateOnly.FromDateTime(DateTime.Now)));
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        var (token, expires) = tokens.Create(user);
        return Created("/api/auth/me", new AuthResponse(token, expires, new UserDto(user.Id, user.Email, user.DisplayName)));
    }

    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<ActionResult<AuthResponse>> Login(LoginRequest request)
    {
        var email = (request.Email ?? "").Trim().ToLowerInvariant();
        var user = await db.Users.SingleOrDefaultAsync(u => u.Email == email);
        // Same message for unknown email and wrong password, so attackers cannot discover accounts.
        if (user is null || hasher.VerifyHashedPassword(user, user.PasswordHash, request.Password ?? "") == PasswordVerificationResult.Failed)
            throw new ApiError(StatusCodes.Status401Unauthorized, "Email or password is incorrect.");
        var (token, expires) = tokens.Create(user);
        return new AuthResponse(token, expires, new UserDto(user.Id, user.Email, user.DisplayName));
    }

    [HttpGet("me")]
    [Authorize]
    public async Task<ActionResult<UserDto>> Me()
    {
        var user = await db.Users.FindAsync(User.UserId()) ?? throw new ApiError(StatusCodes.Status401Unauthorized, "Account not found.");
        return new UserDto(user.Id, user.Email, user.DisplayName);
    }
}
