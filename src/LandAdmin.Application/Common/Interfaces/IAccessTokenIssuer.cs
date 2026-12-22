using LandAdmin.Application.Common.Models;

namespace LandAdmin.Application.Common.Interfaces;

public sealed record AccessToken(string Token, DateTimeOffset ExpiresAt);

/// <summary>Signs short-lived access tokens. JWT in Infrastructure.</summary>
public interface IAccessTokenIssuer
{
    AccessToken Issue(UserAccount user, DateTimeOffset now);

    /// <summary>How long a refresh token lasts before the person must sign in again.</summary>
    TimeSpan RefreshTokenLifetime { get; }
}
