using LandAdmin.Api.Common;
using LandAdmin.Application.Common.Models;
using LandAdmin.Application.Common.Tenancy;
using LandAdmin.Application.Tenants;
using LandAdmin.Contracts;

namespace LandAdmin.Api.Tenancy;

/// <summary>
/// Reads the X-Tenant header, checks the tenant exists and is active, sets it for the request,
/// and loads the caller's roles in that tenant. Runs after authentication.
/// </summary>
internal sealed class TenantResolutionMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext http, TenantDirectory directory, Membership membership, ITenantContext tenant, CurrentUser user)
    {
        user.SetPrincipal(http.User);

        var slug = http.Request.Headers[TenantHeader.Name].ToString().Trim().ToLowerInvariant();
        if (slug.Length > 0)
        {
            var found = await directory.FindActiveAsync(slug, http.RequestAborted);
            if (found is null)
            {
                await Error.NotFound($"No active tenant '{slug}'.").ToProblem().ExecuteAsync(http);
                return;
            }

            tenant.Set(found.Id, found.Slug);
            if (user.UserId is { } userId) user.SetRoles(await membership.RolesOfAsync(userId, http.RequestAborted));
        }

        await next(http);
    }
}
