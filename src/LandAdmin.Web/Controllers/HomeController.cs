using LandAdmin.Client;
using LandAdmin.Contracts;
using LandAdmin.Web.Infrastructure;
using LandAdmin.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LandAdmin.Web.Controllers;

public sealed class HomeController(LandAdminApiClient api, ApiSession session) : AppController(api, session)
{
    /// <summary>Staff see how the company stands and what waits for them. A subscriber sees their own land.</summary>
    [Authorize]
    public async Task<IActionResult> Index()
    {
        if (Session.Workspace is null)
        {
            TempData.Keep();
            return RedirectToAction("Index", "MyLand");
        }

        var cards = EstateCards.LoadAsync(Api, Aborted);
        var sees = Session.SeesSales();
        return View(new OverviewModel(await cards, Work ?? new WorkWaitingDto(0, [], 0, [], 0, null, 0, []), sees ? await Api.SalesSummaryAsync(ct: Aborted) : null,
            sees ? await Api.SalesReportAsync(Aborted) : null, sees ? await Api.PaymentsAsync(take: 5, ct: Aborted) : []));
    }

    /// <summary>Every part of the app by name, for someone who is new to it.</summary>
    [Authorize, Staff, HttpGet("everything")]
    public async Task<IActionResult> Everything() => View(await Api.LandsAsync(Aborted));

    /// <summary>The box at the top of each page. Pressing Enter in it shows the same results on a page of their own.</summary>
    [Authorize, Staff, HttpGet("search")]
    public async Task<IActionResult> Search(string? q)
    {
        ViewData["Query"] = q;
        return PageOrPart("Search", string.IsNullOrWhiteSpace(q) ? new List<SearchHitDto>() : await Api.SearchAsync(q, Aborted));
    }

    [Authorize, HttpPost]
    public IActionResult Select(string slug)
    {
        if (Workspaces.Any(w => w.Tenant.Slug == slug)) WorkspaceCookie.Write(HttpContext, slug);
        return RedirectToAction(nameof(Index));
    }

    [AllowAnonymous]
    public IActionResult Error() => View();
}

/// <summary>A subscriber's own land, in every estate that has their confirmed phone number.</summary>
[Authorize, Route("my-land")]
public sealed class MyLandController(LandAdminApiClient api, ApiSession session) : AppController(api, session)
{
    [HttpGet("")]
    public async Task<IActionResult> Index()
    {
        var estates = await Task.WhenAll((await Api.MyEstatesAsync(Aborted)).Select(async t => (Estate: t, Land: await Api.MyLandAsync(t.Slug, Aborted))));
        ViewData["Nav"] = "mine";
        return View(estates);
    }
}
