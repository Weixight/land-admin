using LandAdmin.Domain.Companies;

namespace LandAdmin.Application.Common.Interfaces;

/// <summary>Who is calling, and the roles they hold in the company. Filled in by the API per request.</summary>
public interface ICurrentUser
{
    Guid? UserId { get; }
    IReadOnlySet<CompanyRole> Roles { get; }

    bool IsAuthenticated => UserId is not null;
    bool HasAnyRole(params CompanyRole[] roles) => roles.Any(Roles.Contains);
}
