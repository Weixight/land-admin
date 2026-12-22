using System.Security.Claims;
using LandAdmin.Application.Common.Interfaces;
using LandAdmin.Application.Common.Security;
using LandAdmin.Domain.Tenancy;

namespace LandAdmin.Api.Tenancy;

/// <summary>The API's ICurrentUser: read from the access token, with roles loaded by TenantResolutionMiddleware.</summary>
internal sealed class CurrentUser : ICurrentUser
{
    public Guid? UserId { get; private set; }
    public bool IsPlatformAdmin { get; private set; }
    public IReadOnlySet<TenantRole> Roles { get; private set; } = new HashSet<TenantRole>();

    public bool HasAnyRole(params TenantRole[] roles) => roles.Any(Roles.Contains);

    internal void SetPrincipal(ClaimsPrincipal principal)
    {
        if (Guid.TryParse(principal.FindFirstValue(AppClaims.Subject), out var id))
        {
            UserId = id;
            IsPlatformAdmin = principal.HasClaim(AppClaims.PlatformAdmin, "true");
        }
    }

    internal void SetRoles(IEnumerable<TenantRole> roles) => Roles = roles.ToHashSet();
}
