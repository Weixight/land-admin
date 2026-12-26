using LandAdmin.Client;
using LandAdmin.Contracts;
using LandAdmin.Web.Infrastructure;
using LandAdmin.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LandAdmin.Web.Controllers;

/// <summary>The plot sizes the estate allots. The mobile app offers the same list.</summary>
[Authorize, Staff(RoleNames.Administrator), Route("plot-sizes")]
public sealed class PlotSizesController(LandAdminApiClient api, ApiSession session) : AppController(api, session)
{
    [HttpGet("")]
    public async Task<IActionResult> Index() => View(new PlotSizesViewModel(Session.Workspace!, await Api.PlotSizesAsync(Aborted)));

    [HttpPost("add")]
    public Task<IActionResult> Add(PlotSizeForm form) => SaveAsync(() => Api.AddPlotSizeAsync(form.ToRequest(), HttpContext.RequestAborted), "Plot size added.");

    [HttpPost("{id:guid}")]
    public Task<IActionResult> Update(Guid id, PlotSizeForm form) =>
        SaveAsync(() => Api.UpdatePlotSizeAsync(id, form.ToRequest(), HttpContext.RequestAborted), "Plot size saved. Allotments already made keep their size.");

    [HttpPost("{id:guid}/standard")]
    public Task<IActionResult> MakeStandard(Guid id) => SaveAsync(() => Api.MakePlotSizeStandardAsync(id, HttpContext.RequestAborted), "Standard plot size changed.");

    [HttpPost("{id:guid}/remove")]
    public Task<IActionResult> Remove(Guid id) => SaveAsync(() => Api.RemovePlotSizeAsync(id, HttpContext.RequestAborted), "Plot size removed.");

    private async Task<IActionResult> SaveAsync(Func<Task> save, string done)
    {
        if (ModelState.IsValid) return await DoAsync(save, done, RedirectToAction(nameof(Index)));
        Flash("Enter the sizes as numbers.", error: true);
        return RedirectToAction(nameof(Index));
    }
}
