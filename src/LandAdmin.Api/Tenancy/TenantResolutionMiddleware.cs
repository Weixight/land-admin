using LandAdmin.Api.Common;
using LandAdmin.Contracts;
using LandAdmin.Infrastructure.Persistence;
using LandAdmin.Infrastructure.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace LandAdmin.Api.Tenancy;

/// <summary>
/// Reads the X-Tenant header, checks the tenant exists and is active, sets it for the request,
/// and loads the caller's roles in that tenant. Runs after authentication.
/// </summary>
internal sealed class TenantResolutionMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext http, LandAdminDbContext db, TenantContext tenant, CurrentUser user)
    {
        user.SetPrincipal(http.User);

        var slug = http.Request.Headers[TenantHeader.Name].ToString().Trim().ToLowerInvariant();
        if (slug.Length > 0)
        {
            var found = await db.Tenants.AsNoTracking()
                .Where(t => t.Slug == slug && t.IsActive)
                .Select(t => new { t.Id, t.Slug })
                .FirstOrDefaultAsync(http.RequestAborted);

            if (found is null)
            {
                await Problems.NotFound($"No active tenant '{slug}'.").ExecuteAsync(http);
                return;
            }

            tenant.Set(found.Id, found.Slug);

            if (user.UserId is { } userId)
            {
                var roles = await db.TenantMemberships.AsNoTracking()
                    .Where(m => m.UserId == userId)
                    .Select(m => m.Role)
                    .ToListAsync(http.RequestAborted);
                user.SetRoles(roles);
            }
        }

        await next(http);
    }
}
