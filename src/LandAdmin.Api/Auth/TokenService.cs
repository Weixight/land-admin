using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using LandAdmin.Api.Common;
using LandAdmin.Contracts;
using LandAdmin.Infrastructure.Identity;
using LandAdmin.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace LandAdmin.Api.Auth;

internal sealed class TokenService(LandAdminDbContext db, IOptions<JwtOptions> options, TimeProvider clock)
{
    private readonly JwtOptions _o = options.Value;

    public async Task<AuthResponse> IssueAsync(AppUser user, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var expires = now.AddMinutes(_o.AccessTokenMinutes);

        var claims = new List<Claim>
        {
            new(AppClaims.Subject, user.Id.ToString()),
            new(AppClaims.Email, user.Email ?? ""),
            new(AppClaims.Name, user.FullName),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
        };
        if (user.IsPlatformAdmin) claims.Add(new(AppClaims.PlatformAdmin, "true"));

        var jwt = new JwtSecurityToken(
            issuer: _o.Issuer,
            audience: _o.Audience,
            claims: claims,
            notBefore: now.UtcDateTime,
            expires: expires.UtcDateTime,
            signingCredentials: new SigningCredentials(SigningKey(_o), SecurityAlgorithms.HmacSha256));

        var refresh = NewRefreshToken(user.Id, now);
        db.RefreshTokens.Add(refresh.Entity);
        await db.SaveChangesAsync(ct);

        return new AuthResponse(new JwtSecurityTokenHandler().WriteToken(jwt), expires, refresh.Plain, user.ToProfile());
    }

    /// <summary>
    /// Swaps a refresh token for a new pair. Using a token that was already rotated is treated as
    /// theft: every refresh token of that user is revoked and they must sign in again.
    /// </summary>
    public async Task<(AppUser User, RefreshToken Old)?> RedeemAsync(string plain, CancellationToken ct)
    {
        var hash = Hash(plain);
        var token = await db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (token is null) return null;

        var now = clock.GetUtcNow();
        if (token.RevokedAt is not null)
        {
            await db.RefreshTokens.Where(t => t.UserId == token.UserId && t.RevokedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), ct);
            return null;
        }
        if (!token.IsActive(now)) return null;

        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == token.UserId, ct);
        if (user is null || (user.LockoutEnd is { } end && end > now)) return null;

        token.RevokedAt = now;
        return (user, token);
    }

    public async Task RevokeAsync(Guid userId, string plain, CancellationToken ct)
    {
        var hash = Hash(plain);
        await db.RefreshTokens.Where(t => t.UserId == userId && t.TokenHash == hash && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, clock.GetUtcNow()), ct);
    }

    private (RefreshToken Entity, string Plain) NewRefreshToken(Guid userId, DateTimeOffset now)
    {
        var plain = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48)).Replace('+', '-').Replace('/', '_').TrimEnd('=');
        return (new RefreshToken { UserId = userId, TokenHash = Hash(plain), CreatedAt = now, ExpiresAt = now.AddDays(_o.RefreshTokenDays) }, plain);
    }

    internal static string Hash(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    internal static SymmetricSecurityKey SigningKey(JwtOptions o)
    {
        if (string.IsNullOrEmpty(o.SigningKey) || o.SigningKey.Length < 32)
            throw new InvalidOperationException("Jwt:SigningKey must be set and at least 32 characters long.");
        return new SymmetricSecurityKey(Encoding.UTF8.GetBytes(o.SigningKey));
    }
}
