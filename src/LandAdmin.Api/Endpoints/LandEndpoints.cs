using LandAdmin.Api.Common;
using LandAdmin.Api.Tenancy;
using LandAdmin.Application.Land;
using LandAdmin.Contracts;
using LandAdmin.Domain.Tenancy;

namespace LandAdmin.Api.Endpoints;

internal static class LandEndpoints
{
    // The public Surveyor role is not here: anyone can take it, so an administrator must grant Survey officer.
    private static readonly TenantRole[] CanMeasure =
        [TenantRole.SurveyOfficer, TenantRole.GisOfficer, TenantRole.EstateManager, TenantRole.Administrator];
    private static readonly TenantRole[] CanView = [.. CanMeasure, TenantRole.Approver];

    public static void MapLandEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/tenant").WithTags("Land and surveys").RequireAuthorization();

        api.MapGet("/plot-sizes", (PlotSizes sizes, CancellationToken ct) => sizes.ListAsync(ct)).RequireTenant(CanView);
        api.MapPost("/plot-sizes", async (SavePlotSizeRequest req, PlotSizes sizes, CancellationToken ct) =>
            (await sizes.AddAsync(req, ct)).ToHttp()).RequireTenant(TenantRole.Administrator);
        api.MapPut("/plot-sizes/{id:guid}", async (Guid id, SavePlotSizeRequest req, PlotSizes sizes, CancellationToken ct) =>
            (await sizes.UpdateAsync(id, req, ct)).ToHttp()).RequireTenant(TenantRole.Administrator);
        api.MapPost("/plot-sizes/{id:guid}/standard", async (Guid id, PlotSizes sizes, CancellationToken ct) =>
            (await sizes.MakeStandardAsync(id, ct)).ToHttp()).RequireTenant(TenantRole.Administrator);
        api.MapDelete("/plot-sizes/{id:guid}", async (Guid id, PlotSizes sizes, CancellationToken ct) =>
            (await sizes.RemoveAsync(id, ct)).ToHttp()).RequireTenant(TenantRole.Administrator);

        api.MapGet("/land", (LandRegister land, CancellationToken ct) => land.ListAsync(ct)).RequireTenant(CanView);
        api.MapPost("/land", async (CreateLandRequest req, LandRegister land, CancellationToken ct) =>
            (await land.AddWholeLandAsync(req, ct)).ToHttp(l => Results.Created($"/api/tenant/land/{l.Id}", l))).RequireTenant(CanMeasure);
        api.MapGet("/land/{id:guid}", async (Guid id, LandRegister land, CancellationToken ct) =>
            (await land.GetAsync(id, ct)).ToHttp()).RequireTenant(CanView);
        api.MapPost("/land/{id:guid}/allotments", async (Guid id, CreateAllotmentRequest req, LandRegister land, CancellationToken ct) =>
            (await land.AllotAsync(id, req, ct)).ToHttp(l => Results.Created($"/api/tenant/land/{l.Id}", l))).RequireTenant(CanMeasure);

        api.MapPost("/land/{id:guid}/surveys", async (Guid id, SubmitSurveyRequest req, LandSurveys surveys, CancellationToken ct) =>
            (await surveys.SubmitAsync(id, req, ct)).ToHttp()).RequireTenant(CanMeasure);
        api.MapGet("/surveys/{id:guid}", async (Guid id, LandSurveys surveys, CancellationToken ct) =>
            (await surveys.GetAsync(id, ct)).ToHttp()).RequireTenant(CanView);
        api.MapPost("/surveys/{id:guid}/sign", async (Guid id, SignSurveyRequest req, LandSurveys surveys, CancellationToken ct) =>
            (await surveys.SignAsync(id, req, ct)).ToHttp()).RequireTenant(TenantRole.SurveyOfficer);
        api.MapPost("/surveys/{id:guid}/return", async (Guid id, ReturnSurveyRequest req, LandSurveys surveys, CancellationToken ct) =>
            (await surveys.ReturnAsync(id, req, ct)).ToHttp()).RequireTenant(TenantRole.SurveyOfficer);
    }
}
