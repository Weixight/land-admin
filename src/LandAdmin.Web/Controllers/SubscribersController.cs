using LandAdmin.Client;
using LandAdmin.Contracts;
using LandAdmin.Web.Infrastructure;
using LandAdmin.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LandAdmin.Web.Controllers;

[Authorize, Staff(RoleNames.EstateManager, RoleNames.Approver, RoleNames.Administrator), Route("subscribers")]
public sealed class SubscribersController(LandAdminApiClient api, ApiSession session) : AppController(api, session)
{
    private const int ListSize = 50;

    [HttpGet("{id:guid?}")]
    public async Task<IActionResult> Index(Guid? id, Guid? allocation, string? search)
    {
        var list = await Api.SubscribersAsync(search, ListSize + 1, Aborted);
        id ??= list.FirstOrDefault()?.Id;
        var open = id is { } wanted ? await Api.SubscriberAsync(wanted, Aborted) : null;
        var held = open?.Allocations.Where(a => a.Status != "Cancelled").ToList() ?? [];
        var chosen = held.Find(a => a.Id == allocation) ?? held.FirstOrDefault();
        return View(new SubscribersModel(search, list.Take(ListSize).ToList(), list.Count > ListSize, open,
            chosen is null ? null : await Api.AllocationAsync(chosen.Id, Aborted),
            chosen is null ? null : MapData.Plain(await Api.MapAsync(chosen.Parcels[0].EstateId, Aborted), [])));
    }

    [HttpGet("new"), Staff(RoleNames.EstateManager, RoleNames.Administrator)]
    public IActionResult New() => View("Edit", new SubscriberForm());

    [HttpGet("{id:guid}/edit"), Staff(RoleNames.EstateManager, RoleNames.Administrator)]
    public async Task<IActionResult> Edit(Guid id) => View(SubscriberForm.Of((await Api.SubscriberAsync(id, Aborted)).Subscriber));

    [HttpPost("save"), Staff(RoleNames.EstateManager, RoleNames.Administrator)]
    public async Task<IActionResult> Save(SubscriberForm form)
    {
        try
        {
            var saved = form.Id is { } id ? await Api.ChangeSubscriberAsync(id, form.ToRequest(), Aborted) : await Api.AddSubscriberAsync(form.ToRequest(), Aborted);
            return RedirectToAction(nameof(Index), new { id = saved.Id });
        }
        catch (ApiException e) when (e.Status != System.Net.HttpStatusCode.Unauthorized)
        {
            ModelState.AddModelError("", e.Message);
            return View("Edit", form);
        }
    }
}
