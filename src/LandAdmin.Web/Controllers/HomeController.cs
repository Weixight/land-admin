using LandAdmin.Client;
using LandAdmin.Contracts;
using LandAdmin.Web.Infrastructure;
using LandAdmin.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LandAdmin.Web.Controllers;

public sealed class HomeController(LandAdminApiClient api, ApiSession session) : AppController(api, session)
{
    /// <summary>Staff see their estate's land. A subscriber sees their own.</summary>
    [Authorize]
    public async Task<IActionResult> Index()
    {
        if (Session.Workspace is null)
        {
            TempData.Keep();
            return RedirectToAction("Index", "MyLand");
        }

        var details = await Task.WhenAll((await Api.LandsAsync(Aborted)).Select(async l =>
        {
            var (detail, map) = (Api.LandAsync(l.Id, Aborted), Api.MapAsync(l.Id, Aborted));
            return new EstateCard(await detail, MapData.Of(await map, (await detail).Allotments));
        }));
        var sees = Session.SeesSales();
        return View(new EstatesModel(details, sees ? await Api.SalesSummaryAsync(ct: Aborted) : null, sees ? await Api.PaymentsAsync(take: 6, ct: Aborted) : []));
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
