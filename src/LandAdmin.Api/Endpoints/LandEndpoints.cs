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
    private static readonly TenantRole[] CanAdopt = [TenantRole.SurveyOfficer, TenantRole.EstateManager, TenantRole.Administrator];
    private static readonly TenantRole[] CanView = [.. CanMeasure, TenantRole.Approver];

    public static void MapLandEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/tenant").WithTags("Land, surveys and paper plans").RequireAuthorization();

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

        api.MapPost("/land/{id:guid}/layout", async (Guid id, SetOutLayoutRequest req, LandRegister land, CancellationToken ct) =>
            (await land.SetOutAsync(id, req, ct)).ToHttp()).RequireTenant(CanMeasure);
        api.MapGet("/land/{id:guid}/map", async (Guid id, EstateMaps maps, CancellationToken ct) =>
            (await maps.GetAsync(id, ct)).ToHttp()).RequireTenant(CanView);
        api.MapGet("/land/{id:guid}/corners", async (Guid id, EstateMaps maps, CancellationToken ct) =>
            (await maps.CornersAsync(id, ct)).ToHttp()).RequireTenant(CanView);
        api.MapPost("/land/{id:guid}/divide/preview", async (Guid id, DivideLandRequest req, EstateMaps maps, CancellationToken ct) =>
            (await maps.PreviewDivideAsync(id, req, ct)).ToHttp()).RequireTenant(CanMeasure);
        api.MapPost("/land/{id:guid}/divide", async (Guid id, DivideLandRequest req, EstateMaps maps, CancellationToken ct) =>
            (await maps.SaveDivideAsync(id, req, ct)).ToHttp()).RequireTenant(CanMeasure);
        api.MapPost("/land/{id:guid}/cut/preview", async (Guid id, CutLandRequest req, EstateMaps maps, CancellationToken ct) =>
            (await maps.PreviewCutAsync(id, req, ct)).ToHttp()).RequireTenant(CanMeasure);
        api.MapPost("/land/{id:guid}/cut", async (Guid id, CutLandRequest req, EstateMaps maps, CancellationToken ct) =>
            (await maps.SaveCutAsync(id, req, ct)).ToHttp(l => Results.Created($"/api/tenant/land/{l.Id}", l))).RequireTenant(CanMeasure);
        api.MapGet("/survey-records", (int? take, EstateMaps maps, CancellationToken ct) => maps.RecordsAsync(take, ct)).RequireTenant(CanView);
        api.MapDelete("/land/{id:guid}", async (Guid id, LandRegister land, CancellationToken ct) =>
            (await land.RemoveAsync(id, ct)).ToHttp(Results.NoContent())).RequireTenant(TenantRole.EstateManager, TenantRole.Administrator);

        api.MapPost("/land/{id:guid}/plans", async (Guid id, ImportPlanRequest req, PaperPlans plans, CancellationToken ct) =>
            (await plans.ImportAsync(id, req, ct)).ToHttp(p => Results.Created($"/api/tenant/plans/{p.Id}", p))).RequireTenant(CanMeasure);
        api.MapGet("/plans/{id:guid}", async (Guid id, PaperPlans plans, CancellationToken ct) =>
            (await plans.GetAsync(id, ct)).ToHttp()).RequireTenant(CanView);
        api.MapGet("/plans/{id:guid}/file", async (Guid id, PaperPlans plans, CancellationToken ct) =>
            (await plans.FileAsync(id, ct)).ToHttp(f => f.ToDownload())).RequireTenant(CanView);
        api.MapPut("/plans/{id:guid}/title", async (Guid id, PlanTitleDto req, PaperPlans plans, CancellationToken ct) =>
            (await plans.DescribeAsync(id, req, ct)).ToHttp()).RequireTenant(CanMeasure);
        api.MapPut("/plans/{id:guid}/boundary", async (Guid id, DigitizePlanRequest req, PaperPlans plans, CancellationToken ct) =>
            (await plans.DigitizeAsync(id, req, ct)).ToHttp()).RequireTenant(CanMeasure);
        api.MapPost("/plans/{id:guid}/boundary/preview", async (Guid id, DigitizePlanRequest req, PaperPlans plans, CancellationToken ct) =>
            (await plans.PreviewAsync(id, req, ct)).ToHttp()).RequireTenant(CanMeasure);
        api.MapPost("/plans/{id:guid}/adopt", async (Guid id, PaperPlans plans, CancellationToken ct) =>
            (await plans.AdoptAsync(id, ct)).ToHttp()).RequireTenant(CanAdopt);
        api.MapPost("/plans/{id:guid}/reopen", async (Guid id, PaperPlans plans, CancellationToken ct) =>
            (await plans.ReopenAsync(id, ct)).ToHttp()).RequireTenant(CanAdopt);
        api.MapDelete("/plans/{id:guid}", async (Guid id, PaperPlans plans, CancellationToken ct) =>
            (await plans.RemoveAsync(id, ct)).ToHttp(Results.NoContent())).RequireTenant(CanMeasure);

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
