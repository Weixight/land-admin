using LandAdmin.Api.Common;
using LandAdmin.Domain.Tenancy;
using LandAdmin.Infrastructure.Tenancy;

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
                return Problems.BadRequest($"This call needs the {Contracts.TenantHeader.Name} header.");

            if (roles.Length > 0 && !sp.GetRequiredService<CurrentUser>().HasAnyRole(roles))
                return Problems.Forbidden($"Needs one of these roles in this tenant: {string.Join(", ", roles)}.");

            return await next(ctx);
        });

    public static TBuilder RequirePlatformAdmin<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder =>
        builder.AddEndpointFilter(async (ctx, next) =>
            ctx.HttpContext.RequestServices.GetRequiredService<CurrentUser>().IsPlatformAdmin
                ? await next(ctx)
                : Problems.Forbidden("Only a platform administrator can do this."));
}
