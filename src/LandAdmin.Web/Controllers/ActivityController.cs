using LandAdmin.Client;
using LandAdmin.Contracts;
using LandAdmin.Web.Infrastructure;
using LandAdmin.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LandAdmin.Web.Controllers;

/// <summary>The current workspace's audit trail, for its administrators and approvers.</summary>
[Authorize, Route("activity")]
public sealed class ActivityController(LandAdminApiClient api, ApiSession session) : AppController(api, session)
{
    [HttpGet("")]
    public async Task<IActionResult> Index()
    {
        if (Session.Workspace is not { } ws || !(Session.HasRole(RoleNames.Administrator) || Session.HasRole(RoleNames.Approver)))
        {
            Flash("Only an administrator or approver of this ministry or estate can see its activity log.", error: true);
            return RedirectToAction("Index", "Home");
        }
        return View(new ActivityViewModel { Workspace = ws, Entries = await Api.RecentActivityAsync(200, HttpContext.RequestAborted) });
    }
}
