using LandAdmin.Api.Common;
using LandAdmin.Application.Common.Models;
using LandAdmin.Domain.Companies;

namespace LandAdmin.Api.Access;

internal static class RoleFilter
{
    /// <summary>The caller must hold one of these roles in the company.</summary>
    public static TBuilder RequireRole<TBuilder>(this TBuilder builder, params CompanyRole[] roles)
        where TBuilder : IEndpointConventionBuilder =>
        builder.AddEndpointFilter(async (ctx, next) =>
            ctx.HttpContext.RequestServices.GetRequiredService<CurrentUser>().HasAnyRole(roles)
                ? await next(ctx)
                : Error.Forbidden($"Needs one of these roles: {string.Join(", ", roles)}.").ToProblem());
}
