using LandAdmin.Api.Common;
using LandAdmin.Application.Common.Models;
using LandAdmin.Application.Common.Tenancy;
using LandAdmin.Domain.Tenancy;

namespace LandAdmin.Api.Tenancy;

internal static class TenantEndpointFilters
{
    /// <summary>
    /// The endpoint works inside one tenant. With roles given, the caller must hold one of them there.
    /// Platform admins are not let in by default: they administer tenants, not their records.
    /// </summary>
    public static TBuilder RequireTenant<TBuilder>(this TBuilder builder, params TenantRole[] roles)
        where TBuilder : IEndpointConventionBuilder =>
        builder.AddEndpointFilter(async (ctx, next) =>
        {
            var sp = ctx.HttpContext.RequestServices;
            if (sp.GetRequiredService<ITenantContext>().TenantId is null)
                return Error.BadRequest($"This call needs the {Contracts.TenantHeader.Name} header.").ToProblem();

            if (roles.Length > 0 && !sp.GetRequiredService<CurrentUser>().HasAnyRole(roles))
                return Error.Forbidden($"Needs one of these roles in this tenant: {string.Join(", ", roles)}.").ToProblem();

            return await next(ctx);
        });

    public static TBuilder RequirePlatformAdmin<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder =>
        builder.AddEndpointFilter(async (ctx, next) =>
            ctx.HttpContext.RequestServices.GetRequiredService<CurrentUser>().IsPlatformAdmin
                ? await next(ctx)
                : Error.Forbidden("Only a platform administrator can do this.").ToProblem());
}
