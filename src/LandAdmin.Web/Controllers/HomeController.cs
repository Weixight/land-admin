using LandAdmin.Client;
using LandAdmin.Contracts;
using LandAdmin.Web.Infrastructure;
using LandAdmin.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LandAdmin.Web.Controllers;

public sealed class HomeController(LandAdminApiClient api, ApiSession session) : AppController(api, session)
{
    /// <summary>Signed out: the landing page. Signed in: the dashboard for the current workspace.</summary>
    public async Task<IActionResult> Index()
    {
        var ct = HttpContext.RequestAborted;
        var tenants = await Api.TenantsAsync(ct: ct);
        if (User.Identity?.IsAuthenticated != true || !Session.IsSignedIn) return View("Landing", tenants);

        var isAdmin = Session.HasRole(RoleNames.Administrator);
        var canAudit = isAdmin || Session.HasRole(RoleNames.Approver);

        return View(new HomeViewModel
        {
            User = Session.Auth!.User,
            Workspaces = Workspaces,
            Current = Session.Workspace,
            OtherTenants = tenants.Where(t => Workspaces.All(w => w.Tenant.Id != t.Id)).ToList(),
            MemberCount = isAdmin ? (await Api.MembersAsync(ct)).Count : null,
            RecentActivity = canAudit ? await Api.RecentActivityAsync(6, ct) : null,
        });
    }

    [Authorize]
    public async Task<IActionResult> Directory() =>
        View(new DirectoryViewModel { Tenants = await Api.TenantsAsync(ct: HttpContext.RequestAborted), Workspaces = Workspaces });

    [Authorize, HttpPost]
    public IActionResult Select(string slug)
    {
        if (Workspaces.Any(w => w.Tenant.Slug == slug)) WorkspaceCookie.Write(HttpContext, slug);
        return RedirectToAction(nameof(Index));
    }

    [Authorize, HttpPost]
    public async Task<IActionResult> Join(string slug)
    {
        await Api.JoinAsync(slug, RoleNames.Citizen, HttpContext.RequestAborted);
        WorkspaceCookie.Write(HttpContext, slug);
        Flash("You have joined. You can now search its land, apply and pay.");
        return RedirectToAction(nameof(Index));
    }

    [AllowAnonymous]
    public IActionResult Error() => View();
}
