using LandAdmin.Domain.Tenancy;

namespace LandAdmin.Application.Common.Interfaces;

/// <summary>Who is calling, and the roles they hold in the request's tenant. Filled in by the API per request.</summary>
public interface ICurrentUser
{
    Guid? UserId { get; }
    bool IsPlatformAdmin { get; }
    IReadOnlySet<TenantRole> Roles { get; }

    bool IsAuthenticated => UserId is not null;
    bool HasAnyRole(params TenantRole[] roles) => roles.Any(Roles.Contains);
}
