using LandAdmin.Client;
using LandAdmin.Contracts;
using LandAdmin.Web.Infrastructure;
using LandAdmin.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LandAdmin.Web.Controllers;

/// <summary>A whole land: its map, the plots on it, and how it is divided.</summary>
[Authorize, Staff, Route("estates")]
public sealed class EstatesController(LandAdminApiClient api, ApiSession session) : AppController(api, session)
{
    [HttpGet("new"), Staff(RoleNames.EstateManager, RoleNames.SurveyOfficer, RoleNames.GisOfficer, RoleNames.Administrator)]
    public IActionResult New() => View(new LandForm());

    [HttpPost("new"), Staff(RoleNames.EstateManager, RoleNames.SurveyOfficer, RoleNames.GisOfficer, RoleNames.Administrator)]
    public async Task<IActionResult> New(LandForm form)
    {
        try
        {
            var land = await Api.AddLandAsync(form.ToRequest(), Aborted);
            return RedirectToAction(nameof(Map), new { id = land.Id });
        }
        catch (ApiException e) when (e.Status != System.Net.HttpStatusCode.Unauthorized)
        {
            ModelState.AddModelError("", e.Message);
            return View(form);
        }
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Map(Guid id, Guid? plot)
    {
        var detail = await Api.LandAsync(id, Aborted);
        if (detail.Land.ParentId is { } parent) return RedirectToAction(nameof(Map), new { id = parent, plot = id });
        var map = await Api.MapAsync(id, Aborted);
        var drawn = map.Parcels.Select(p => p.LandId).ToHashSet();
        var selected = detail.Allotments.FirstOrDefault(a => a.Id == plot);
        return View(new EstateModel(detail, MapData.Of(map, detail.Allotments), detail.Allotments.Where(a => !drawn.Contains(a.Id)).ToList(),
            Session.SeesSales() ? await Api.SalesSummaryAsync(id, Aborted) : null,
            (await Api.SurveyRecordsAsync(ct: Aborted)).Where(r => r.LandId == id).ToList(),
            selected is null ? null : await PlotAsync(selected)));
    }

    /// <summary>The panel for one plot, fetched when it is picked on the map.</summary>
    [HttpGet("plots/{id:guid}")]
    public async Task<IActionResult> Plot(Guid id) => PartialView("_Plot", await PlotAsync((await Api.LandAsync(id, Aborted)).Land));

    private async Task<PlotModel> PlotAsync(LandDto land) =>
        new(land, Session.SeesSales() && land.AllocationId is { } held ? await Api.AllocationAsync(held, Aborted) : null);

    [HttpGet("{id:guid}/divide"), Staff(RoleNames.EstateManager, RoleNames.SurveyOfficer, RoleNames.GisOfficer, RoleNames.Administrator)]
    public async Task<IActionResult> Divide(Guid id)
    {
        var detail = await Api.LandAsync(id, Aborted);
        var map = await Api.MapAsync(id, Aborted);
        if (map.Boundary.Count == 0)
        {
            Flash("This land needs a boundary before it can be divided. Digitise its paper plan, or survey it with the phone app.", error: true);
            return RedirectToAction(nameof(Map), new { id });
        }
        ViewData["Standard"] = (await Api.PlotSizesAsync(Aborted)).FirstOrDefault(s => s.IsStandard);
        return View(new EstateCard(detail, MapData.Of(map, detail.Allotments)));
    }

    [HttpPost("{id:guid}/divide/preview")]
    public async Task<IActionResult> PreviewDivide(Guid id, [FromBody] DivideLandRequest layout) => Json(await Api.PreviewDivideAsync(id, layout, Aborted));

    [HttpPost("{id:guid}/divide")]
    public Task<IActionResult> Divide(Guid id, DivideLandRequest layout) =>
        DoAsync(() => Api.DivideAsync(id, layout, Aborted), "The layout is saved. Its plots can now be allotted.", RedirectToAction(nameof(Map), new { id }));
}
