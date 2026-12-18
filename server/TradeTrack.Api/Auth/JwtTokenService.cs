using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;
using TradeTrack.Api.Data;

namespace TradeTrack.Api.Auth;

public class JwtOptions
{
    public string Issuer { get; set; } = "TradeTrack";
    public string Audience { get; set; } = "TradeTrackApp";
    /// <summary>HMAC-SHA256 signing key, at least 32 characters. Production: set via environment variable Jwt__SigningKey.</summary>
    public string SigningKey { get; set; } = "";
    public int ExpiryDays { get; set; } = 7;

    public SymmetricSecurityKey Key() => new(Encoding.UTF8.GetBytes(SigningKey));
}

/// <summary>Creates signed JWT access tokens. The app sends them as "Authorization: Bearer &lt;token&gt;".</summary>
public class JwtTokenService(JwtOptions options)
{
    public (string Token, DateTime ExpiresAt) Create(User user)
    {
        var expires = DateTime.UtcNow.AddDays(options.ExpiryDays);
        var token = new JwtSecurityToken(
            issuer: options.Issuer,
            audience: options.Audience,
            claims:
            [
                new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
                new Claim(JwtRegisteredClaimNames.Email, user.Email),
                new Claim("name", user.DisplayName),
            ],
            expires: expires,
            signingCredentials: new SigningCredentials(options.Key(), SecurityAlgorithms.HmacSha256));
        return (new JwtSecurityTokenHandler().WriteToken(token), expires);
    }
}

public static class ClaimsPrincipalExtensions
{
    /// <summary>The signed-in user's id, taken from the validated token (never from the request body).</summary>
    public static int UserId(this ClaimsPrincipal principal)
    {
        var value = principal.FindFirstValue(JwtRegisteredClaimNames.Sub) ?? principal.FindFirstValue(ClaimTypes.NameIdentifier);
        return int.TryParse(value, out var id) ? id : throw new UnauthorizedAccessException();
    }
}
