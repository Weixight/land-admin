using LandAdmin.Application.Common;
using LandAdmin.Application.Common.Interfaces;
using LandAdmin.Application.Common.Models;
using LandAdmin.Application.Common.Security;
using LandAdmin.Contracts;
using LandAdmin.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace LandAdmin.Application.Auth;

/// <summary>Issues an access token with a rotating refresh token, and redeems and revokes refresh tokens.</summary>
public sealed class SessionTokens(IApplicationDbContext db, IAccessTokenIssuer issuer, IIdentityService identity, TimeProvider clock)
{
    public async Task<AuthResponse> IssueAsync(UserAccount user, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var access = issuer.Issue(user, now);

        var plain = Secrets.NewToken();
        db.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = Secrets.Hash(plain),
            CreatedAt = now,
            ExpiresAt = now + issuer.RefreshTokenLifetime,
        });
        await db.SaveChangesAsync(ct);

        return new AuthResponse(access.Token, access.ExpiresAt, plain, user.ToProfile());
    }

    /// <summary>
    /// Swaps a refresh token for its user. Using a token that was already rotated is treated as
    /// theft: every refresh token of that user is revoked and they must sign in again.
    /// </summary>
    public async Task<UserAccount?> RedeemAsync(string plain, CancellationToken ct)
    {
        var hash = Secrets.Hash(plain);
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

        var user = await identity.FindByIdAsync(token.UserId, ct);
        if (user is null || user.IsLockedOut(now)) return null;

        token.RevokedAt = now;
        return user;
    }

    public Task RevokeAsync(Guid userId, string plain, CancellationToken ct)
    {
        var hash = Secrets.Hash(plain);
        return db.RefreshTokens.Where(t => t.UserId == userId && t.TokenHash == hash && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, clock.GetUtcNow()), ct);
    }
}
