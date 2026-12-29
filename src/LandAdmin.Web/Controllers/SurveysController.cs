using LandAdmin.Client;
using LandAdmin.Contracts;
using LandAdmin.Web.Infrastructure;
using LandAdmin.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LandAdmin.Web.Controllers;

/// <summary>Measured boundaries, and paper plans being turned into digital ones.</summary>
[Authorize, Staff]
public sealed class SurveysController(LandAdminApiClient api, ApiSession session) : AppController(api, session)
{
    [HttpGet("surveys")]
    public Task<IActionResult> Index() => PageAsync(null);

    [HttpGet("surveys/{id:guid}")]
    public Task<IActionResult> Survey(Guid id) => PageAsync(id);

    /// <summary>The list, with one survey open beside it: the one asked for, or the first that waits for a surveyor.</summary>
    private async Task<IActionResult> PageAsync(Guid? id)
    {
        var records = (await Api.SurveyRecordsAsync(ct: Aborted)).Where(r => r.Kind == "Survey").ToList();
        id ??= (records.Find(r => r.Status == "Submitted") ?? records.FirstOrDefault())?.Id;
        var open = id is { } wanted ? await Api.SurveyAsync(wanted, Aborted) : null;
        return View("Index", new SurveysModel(records, open, open is null ? null : new MapData(open.Points.Select(p => new[] { p.Easting, p.Northing }).ToList(), [])));
    }

    [HttpGet("plans")]
    public async Task<IActionResult> Plans() => View((await Api.SurveyRecordsAsync(ct: Aborted)).Where(r => r.Kind == "Plan").ToList());

    [HttpPost("surveys/{id:guid}/sign"), Staff(RoleNames.SurveyOfficer)]
    public Task<IActionResult> Sign(Guid id, SignForm form) =>
        DoAsync(() => Api.SignSurveyAsync(id, new SignSurveyRequest(form.SurveyorName ?? "", form.Licence ?? "", form.BeaconsConfirmed, form.Remarks), Aborted),
            "Signed. This survey is now the land's boundary.", RedirectToAction(nameof(Survey), new { id }));

    [HttpPost("surveys/{id:guid}/return"), Staff(RoleNames.SurveyOfficer)]
    public Task<IActionResult> Return(Guid id, string? remarks) =>
        DoAsync(() => Api.ReturnSurveyAsync(id, remarks ?? "", Aborted), "Returned for another measurement.", RedirectToAction(nameof(Survey), new { id }));

    [HttpGet("plans/new"), Staff(RoleNames.EstateManager, RoleNames.SurveyOfficer, RoleNames.GisOfficer, RoleNames.Administrator)]
    public async Task<IActionResult> NewPlan(Guid? land) => View(new ImportPlanModel(new ImportPlanForm { Land = land }, await Api.LandsAsync(Aborted), null));

    [HttpPost("plans/new"), Staff(RoleNames.EstateManager, RoleNames.SurveyOfficer, RoleNames.GisOfficer, RoleNames.Administrator)]
    [RequestSizeLimit(20 * 1024 * 1024)]
    public async Task<IActionResult> NewPlan(ImportPlanForm form)
    {
        async Task<IActionResult> Again(string error)
        {
            ModelState.Clear();
            return View(new ImportPlanModel(form, await Api.LandsAsync(Aborted), error));
        }

        if (form.Scan is not { Length: > 0 } scan) return await Again("Choose the scan or photo of the plan.");
        if (form.Land is null && string.IsNullOrWhiteSpace(form.NewReference)) return await Again("Give the new land a short reference, such as PC.");
        try
        {
            await using var content = scan.OpenReadStream();
            var file = await Api.UploadAsync(content, Path.GetFileName(scan.FileName), Aborted);
            form.Land ??= (await Api.AddLandAsync(new CreateLandRequest(form.NewReference!, form.NewName), Aborted)).Id;
            var plan = await Api.ImportPlanAsync(form.Land.Value, new ImportPlanRequest(file.Id, null), Aborted);
            return RedirectToAction(nameof(Plan), new { id = plan.Id });
        }
        catch (ApiException e) when (e.Status != System.Net.HttpStatusCode.Unauthorized)
        {
            return await Again(e.Message);
        }
    }

    [HttpGet("plans/{id:guid}")]
    public async Task<IActionResult> Plan(Guid id)
    {
        var plan = await Api.PlanAsync(id, Aborted);
        ViewData["Land"] = (await Api.LandAsync(plan.LandId, Aborted)).Land;
        return View(plan.Status == "Adopted" || !Session.CanMeasure() ? "AdoptedPlan" : "Digitise", plan);
    }

    [HttpGet("plans/{id:guid}/file")]
    public async Task<IActionResult> PlanFile(Guid id) => Shown(await Api.PlanFileAsync(id, Aborted));

    [HttpPost("plans/{id:guid}/preview")]
    public async Task<IActionResult> PreviewPlan(Guid id, [FromBody] DigitizePlanRequest boundary) => Json(await Api.PreviewPlanAsync(id, boundary, Aborted));

    [HttpPost("plans/{id:guid}/save")]
    public async Task<IActionResult> SavePlan(Guid id, [FromBody] SavePlanRequest plan)
    {
        await Api.DescribePlanAsync(id, plan.Title, Aborted);
        var saved = await Api.DigitizePlanAsync(id, plan.Boundary, Aborted);
        if (!plan.Adopt)
        {
            Flash("Saved as a draft. You can come back and correct it.");
            return Json(new { url = Url.Action(nameof(Plans)) });
        }
        await Api.AdoptPlanAsync(id, Aborted);
        Flash("The plan is digital now, and it is the land's boundary.");
        return Json(new { url = Url.Action("Map", "Estates", new { id = saved.LandId }) });
    }

    [HttpPost("plans/{id:guid}/reopen"), Staff(RoleNames.EstateManager, RoleNames.SurveyOfficer, RoleNames.Administrator)]
    public Task<IActionResult> Reopen(Guid id) =>
        DoAsync(() => Api.ReopenPlanAsync(id, Aborted), "Reopened. It is no longer the land's boundary until you save it again.", RedirectToAction(nameof(Plan), new { id }));

    [HttpPost("plans/{id:guid}/remove")]
    public Task<IActionResult> Remove(Guid id) => DoAsync(() => Api.RemovePlanAsync(id, Aborted), "The plan is removed.", RedirectToAction(nameof(Plans)));
}
