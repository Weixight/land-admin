using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using LandAdmin.Application.Common.Interfaces;
using LandAdmin.Application.Common.Models;
using LandAdmin.Application.Common.Security;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace LandAdmin.Infrastructure.Authentication;

internal sealed class JwtAccessTokenIssuer(IOptions<JwtOptions> options) : IAccessTokenIssuer
{
    private readonly JwtOptions _o = options.Value;

    public TimeSpan RefreshTokenLifetime => TimeSpan.FromDays(_o.RefreshTokenDays);

    public AccessToken Issue(UserAccount user, DateTimeOffset now)
    {
        var expires = now.AddMinutes(_o.AccessTokenMinutes);
        var claims = new List<Claim>
        {
            new(AppClaims.Subject, user.Id.ToString()),
            new(AppClaims.Email, user.Email),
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

        return new AccessToken(new JwtSecurityTokenHandler().WriteToken(jwt), expires);
    }

    internal static SymmetricSecurityKey SigningKey(JwtOptions o)
    {
        if (string.IsNullOrEmpty(o.SigningKey) || o.SigningKey.Length < 32)
            throw new InvalidOperationException("Jwt:SigningKey must be set and at least 32 characters long.");
        return new SymmetricSecurityKey(Encoding.UTF8.GetBytes(o.SigningKey));
    }
}
