using LandAdmin.Api.Common;
using LandAdmin.Api.Tenancy;
using LandAdmin.Application.Tenants;
using LandAdmin.Contracts;
using LandAdmin.Domain.Tenancy;

namespace LandAdmin.Api.Endpoints;

internal static class TenantEndpoints
{
    public static void MapTenantEndpoints(this IEndpointRouteBuilder app)
    {
        var tenants = app.MapGroup("/api/tenants").WithTags("Tenants");

        tenants.MapGet("/", (string? kind, TenantDirectory dir, CancellationToken ct) => dir.ListAsync(kind, ct)).AllowAnonymous();

        tenants.MapGet("/{slug}", async (string slug, TenantDirectory dir, CancellationToken ct) =>
            (await dir.GetAsync(slug, ct)).ToHttp()).AllowAnonymous();

        tenants.MapPost("/", async (CreateTenantRequest req, TenantDirectory dir, CancellationToken ct) =>
                (await dir.CreateAsync(req, ct)).ToHttp(t => Results.Created($"/api/tenants/{t.Slug}", t)))
            .RequireAuthorization().RequirePlatformAdmin();

        app.MapGet("/api/me/workspaces", (TenantDirectory dir, CancellationToken ct) => dir.MyWorkspacesAsync(ct))
            .WithTags("Tenants").RequireAuthorization();

        var inTenant = app.MapGroup("/api/tenant").WithTags("Tenant members").RequireAuthorization();

        inTenant.MapPost("/join", async (JoinTenantRequest req, Membership members, CancellationToken ct) =>
            (await members.JoinAsync(req, ct)).ToHttp(Results.NoContent())).RequireTenant();

        inTenant.MapGet("/members", (Membership members, CancellationToken ct) => members.ListAsync(ct))
            .RequireTenant(TenantRole.Administrator);

        inTenant.MapPost("/members", async (GrantRoleRequest req, Membership members, CancellationToken ct) =>
            (await members.GrantAsync(req, ct)).ToHttp(Results.NoContent())).RequireTenant(TenantRole.Administrator);

        inTenant.MapDelete("/members/{userId:guid}/roles/{role}", async (Guid userId, string role, Membership members, CancellationToken ct) =>
            (await members.RevokeAsync(userId, role, ct)).ToHttp(Results.NoContent())).RequireTenant(TenantRole.Administrator);

        inTenant.MapGet("/audit", (int? take, Membership members, CancellationToken ct) => members.RecentActivityAsync(take, ct))
            .RequireTenant(TenantRole.Administrator, TenantRole.Approver);
    }
}
