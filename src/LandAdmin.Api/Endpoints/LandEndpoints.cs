using LandAdmin.Api.Common;
using LandAdmin.Api.Access;
using LandAdmin.Application.Land;
using LandAdmin.Contracts;
using LandAdmin.Domain.Companies;

namespace LandAdmin.Api.Endpoints;

internal static class LandEndpoints
{
    // The public Surveyor role is not here: anyone can take it, so an administrator must grant Survey officer.
    private static readonly CompanyRole[] CanMeasure =
        [CompanyRole.SurveyOfficer, CompanyRole.GisOfficer, CompanyRole.EstateManager, CompanyRole.Administrator];
    private static readonly CompanyRole[] CanAdopt = [CompanyRole.SurveyOfficer, CompanyRole.EstateManager, CompanyRole.Administrator];
    private static readonly CompanyRole[] CanView = [.. CanMeasure, CompanyRole.Approver];

    public static void MapLandEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api").WithTags("Land, surveys and paper plans").RequireAuthorization();

        api.MapGet("/plot-sizes", (PlotSizes sizes, CancellationToken ct) => sizes.ListAsync(ct)).RequireRole(CanView);
        api.MapPost("/plot-sizes", async (SavePlotSizeRequest req, PlotSizes sizes, CancellationToken ct) =>
            (await sizes.AddAsync(req, ct)).ToHttp()).RequireRole(CompanyRole.Administrator);
        api.MapPut("/plot-sizes/{id:guid}", async (Guid id, SavePlotSizeRequest req, PlotSizes sizes, CancellationToken ct) =>
            (await sizes.UpdateAsync(id, req, ct)).ToHttp()).RequireRole(CompanyRole.Administrator);
        api.MapPost("/plot-sizes/{id:guid}/standard", async (Guid id, PlotSizes sizes, CancellationToken ct) =>
            (await sizes.MakeStandardAsync(id, ct)).ToHttp()).RequireRole(CompanyRole.Administrator);
        api.MapDelete("/plot-sizes/{id:guid}", async (Guid id, PlotSizes sizes, CancellationToken ct) =>
            (await sizes.RemoveAsync(id, ct)).ToHttp()).RequireRole(CompanyRole.Administrator);

        api.MapGet("/land", (LandRegister land, CancellationToken ct) => land.ListAsync(ct)).RequireRole(CanView);
        api.MapPost("/land", async (CreateLandRequest req, LandRegister land, CancellationToken ct) =>
            (await land.AddWholeLandAsync(req, ct)).ToHttp(l => Results.Created($"/api/land/{l.Id}", l))).RequireRole(CanMeasure);
        api.MapGet("/land/{id:guid}", async (Guid id, LandRegister land, CancellationToken ct) =>
            (await land.GetAsync(id, ct)).ToHttp()).RequireRole(CanView);
        api.MapPost("/land/{id:guid}/allotments", async (Guid id, CreateAllotmentRequest req, LandRegister land, CancellationToken ct) =>
            (await land.AllotAsync(id, req, ct)).ToHttp(l => Results.Created($"/api/land/{l.Id}", l))).RequireRole(CanMeasure);

        api.MapPost("/land/{id:guid}/layout", async (Guid id, SetOutLayoutRequest req, LandRegister land, CancellationToken ct) =>
            (await land.SetOutAsync(id, req, ct)).ToHttp()).RequireRole(CanMeasure);
        api.MapGet("/land/{id:guid}/map", async (Guid id, EstateMaps maps, CancellationToken ct) =>
            (await maps.GetAsync(id, ct)).ToHttp()).RequireRole(CanView);
        api.MapGet("/land/{id:guid}/corners", async (Guid id, EstateMaps maps, CancellationToken ct) =>
            (await maps.CornersAsync(id, ct)).ToHttp()).RequireRole(CanView);
        api.MapPost("/land/{id:guid}/divide/preview", async (Guid id, DivideLandRequest req, EstateMaps maps, CancellationToken ct) =>
            (await maps.PreviewDivideAsync(id, req, ct)).ToHttp()).RequireRole(CanMeasure);
        api.MapPost("/land/{id:guid}/divide", async (Guid id, DivideLandRequest req, EstateMaps maps, CancellationToken ct) =>
            (await maps.SaveDivideAsync(id, req, ct)).ToHttp()).RequireRole(CanMeasure);
        api.MapPost("/land/{id:guid}/cut/preview", async (Guid id, CutLandRequest req, EstateMaps maps, CancellationToken ct) =>
            (await maps.PreviewCutAsync(id, req, ct)).ToHttp()).RequireRole(CanMeasure);
        api.MapPost("/land/{id:guid}/cut", async (Guid id, CutLandRequest req, EstateMaps maps, CancellationToken ct) =>
            (await maps.SaveCutAsync(id, req, ct)).ToHttp(l => Results.Created($"/api/land/{l.Id}", l))).RequireRole(CanMeasure);
        api.MapGet("/survey-records", (int? take, EstateMaps maps, CancellationToken ct) => maps.RecordsAsync(take, ct)).RequireRole(CanView);
        api.MapDelete("/land/{id:guid}", async (Guid id, LandRegister land, CancellationToken ct) =>
            (await land.RemoveAsync(id, ct)).ToHttp(Results.NoContent())).RequireRole(CompanyRole.EstateManager, CompanyRole.Administrator);

        api.MapPost("/land/{id:guid}/plans", async (Guid id, ImportPlanRequest req, PaperPlans plans, CancellationToken ct) =>
            (await plans.ImportAsync(id, req, ct)).ToHttp(p => Results.Created($"/api/plans/{p.Id}", p))).RequireRole(CanMeasure);
        api.MapGet("/plans/{id:guid}", async (Guid id, PaperPlans plans, CancellationToken ct) =>
            (await plans.GetAsync(id, ct)).ToHttp()).RequireRole(CanView);
        api.MapGet("/plans/{id:guid}/file", async (Guid id, PaperPlans plans, CancellationToken ct) =>
            (await plans.FileAsync(id, ct)).ToHttp(f => f.ToDownload())).RequireRole(CanView);
        api.MapPut("/plans/{id:guid}/title", async (Guid id, PlanTitleDto req, PaperPlans plans, CancellationToken ct) =>
            (await plans.DescribeAsync(id, req, ct)).ToHttp()).RequireRole(CanMeasure);
        api.MapPut("/plans/{id:guid}/boundary", async (Guid id, DigitizePlanRequest req, PaperPlans plans, CancellationToken ct) =>
            (await plans.DigitizeAsync(id, req, ct)).ToHttp()).RequireRole(CanMeasure);
        api.MapPost("/plans/{id:guid}/boundary/preview", async (Guid id, DigitizePlanRequest req, PaperPlans plans, CancellationToken ct) =>
            (await plans.PreviewAsync(id, req, ct)).ToHttp()).RequireRole(CanMeasure);
        api.MapPost("/plans/{id:guid}/adopt", async (Guid id, PaperPlans plans, CancellationToken ct) =>
            (await plans.AdoptAsync(id, ct)).ToHttp()).RequireRole(CanAdopt);
        api.MapPost("/plans/{id:guid}/reopen", async (Guid id, PaperPlans plans, CancellationToken ct) =>
            (await plans.ReopenAsync(id, ct)).ToHttp()).RequireRole(CanAdopt);
        api.MapDelete("/plans/{id:guid}", async (Guid id, PaperPlans plans, CancellationToken ct) =>
            (await plans.RemoveAsync(id, ct)).ToHttp(Results.NoContent())).RequireRole(CanMeasure);

        api.MapPost("/land/{id:guid}/surveys", async (Guid id, SubmitSurveyRequest req, LandSurveys surveys, CancellationToken ct) =>
            (await surveys.SubmitAsync(id, req, ct)).ToHttp()).RequireRole(CanMeasure);
        api.MapGet("/surveys/{id:guid}", async (Guid id, LandSurveys surveys, CancellationToken ct) =>
            (await surveys.GetAsync(id, ct)).ToHttp()).RequireRole(CanView);
        api.MapPost("/surveys/{id:guid}/sign", async (Guid id, SignSurveyRequest req, LandSurveys surveys, CancellationToken ct) =>
            (await surveys.SignAsync(id, req, ct)).ToHttp()).RequireRole(CompanyRole.SurveyOfficer);
        api.MapPost("/surveys/{id:guid}/return", async (Guid id, ReturnSurveyRequest req, LandSurveys surveys, CancellationToken ct) =>
            (await surveys.ReturnAsync(id, req, ct)).ToHttp()).RequireRole(CompanyRole.SurveyOfficer);
    }
}
