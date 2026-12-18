using System.Security.Claims;
using LandAdmin.Domain.Tenancy;

namespace LandAdmin.Api.Tenancy;

/// <summary>Who is calling, and which roles they hold in the request's tenant. Filled in by TenantResolutionMiddleware.</summary>
internal sealed class CurrentUser
{
    public Guid? UserId { get; private set; }
    public bool IsPlatformAdmin { get; private set; }
    public IReadOnlySet<TenantRole> Roles { get; private set; } = new HashSet<TenantRole>();

    public bool IsAuthenticated => UserId is not null;
    public bool HasAnyRole(params TenantRole[] roles) => roles.Any(Roles.Contains);

    internal void SetPrincipal(ClaimsPrincipal principal)
    {
        if (Guid.TryParse(principal.FindFirstValue(Auth.AppClaims.Subject), out var id))
        {
            UserId = id;
            IsPlatformAdmin = principal.HasClaim(Auth.AppClaims.PlatformAdmin, "true");
        }
    }

    internal void SetRoles(IEnumerable<TenantRole> roles) => Roles = roles.ToHashSet();
}
