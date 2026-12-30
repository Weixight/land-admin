using System.Security.Claims;
using LandAdmin.Application.Common.Interfaces;
using LandAdmin.Application.Common.Security;
using LandAdmin.Application.Companies;
using LandAdmin.Domain.Companies;

namespace LandAdmin.Api.Access;

/// <summary>The API's ICurrentUser: read from the access token, with roles loaded by CurrentUserMiddleware.</summary>
internal sealed class CurrentUser : ICurrentUser
{
    public Guid? UserId { get; private set; }
    public IReadOnlySet<CompanyRole> Roles { get; private set; } = new HashSet<CompanyRole>();

    public bool HasAnyRole(params CompanyRole[] roles) => roles.Any(Roles.Contains);

    internal void SetPrincipal(ClaimsPrincipal principal)
    {
        if (Guid.TryParse(principal.FindFirstValue(AppClaims.Subject), out var id)) UserId = id;
    }

    internal void SetRoles(IEnumerable<CompanyRole> roles) => Roles = roles.ToHashSet();
}

/// <summary>Loads who is calling and their roles. Roles are read on every request, so taking one away works at once.</summary>
internal sealed class CurrentUserMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext http, CurrentUser user, Membership membership)
    {
        user.SetPrincipal(http.User);
        if (user.UserId is { } id) user.SetRoles(await membership.RolesOfAsync(id, http.RequestAborted));
        await next(http);
    }
}
