using LandAdmin.Api.Access;
using LandAdmin.Api.Common;
using LandAdmin.Application.Companies;
using LandAdmin.Contracts;
using LandAdmin.Domain.Companies;

namespace LandAdmin.Api.Endpoints;

internal static class CompanyEndpoints
{
    public static void MapCompanyEndpoints(this IEndpointRouteBuilder app)
    {
        // Before anyone can sign in: is there a company yet, and making it.
        app.MapGet("/api/setup", (CompanyProfile company, CancellationToken ct) => company.StateAsync(ct)).WithTags("Company").AllowAnonymous();
        app.MapPost("/api/setup", async (SetUpRequest req, CompanyProfile company, CancellationToken ct) => (await company.SetUpAsync(req, ct)).ToHttp())
            .WithTags("Company").AllowAnonymous().RequireRateLimiting(AuthEndpoints.RateLimitPolicy);

        var api = app.MapGroup("/api").WithTags("Company").RequireAuthorization();

        api.MapGet("/me/workspace", async (CompanyProfile company, CancellationToken ct) => (await company.WorkspaceAsync(ct)).ToHttp());

        api.MapPut("/company", async (SaveCompanyRequest req, CompanyProfile company, CancellationToken ct) =>
            (await company.RenameAsync(req, ct)).ToHttp()).RequireRole(CompanyRole.Administrator);

        api.MapPost("/join", async (JoinRequest req, Membership members, CancellationToken ct) =>
            (await members.JoinAsync(req, ct)).ToHttp(Results.NoContent()));

        api.MapGet("/members", (Membership members, CancellationToken ct) => members.ListAsync(ct))
            .RequireRole(CompanyRole.Administrator);

        api.MapPost("/members", async (GrantRoleRequest req, Membership members, CancellationToken ct) =>
            (await members.GrantAsync(req, ct)).ToHttp(Results.NoContent())).RequireRole(CompanyRole.Administrator);

        api.MapDelete("/members/{userId:guid}/roles/{role}", async (Guid userId, string role, Membership members, CancellationToken ct) =>
            (await members.RevokeAsync(userId, role, ct)).ToHttp(Results.NoContent())).RequireRole(CompanyRole.Administrator);

        api.MapGet("/audit", (int? take, Membership members, CancellationToken ct) => members.RecentActivityAsync(take, ct))
            .RequireRole(CompanyRole.Administrator, CompanyRole.Approver);
    }
}
