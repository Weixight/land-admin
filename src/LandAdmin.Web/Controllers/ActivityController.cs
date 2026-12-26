using LandAdmin.Client;
using LandAdmin.Contracts;
using LandAdmin.Web.Infrastructure;
using LandAdmin.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LandAdmin.Web.Controllers;

/// <summary>The current estate's audit trail.</summary>
[Authorize, Staff(RoleNames.Approver, RoleNames.Administrator), Route("activity")]
public sealed class ActivityController(LandAdminApiClient api, ApiSession session) : AppController(api, session)
{
    [HttpGet("")]
    public async Task<IActionResult> Index() => View(new ActivityViewModel(Session.Workspace!, await Api.RecentActivityAsync(200, Aborted)));
}
