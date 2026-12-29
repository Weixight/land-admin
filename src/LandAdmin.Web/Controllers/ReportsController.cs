using LandAdmin.Client;
using LandAdmin.Contracts;
using LandAdmin.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LandAdmin.Web.Controllers;

/// <summary>Money received by month and method, and how each estate stands.</summary>
[Authorize, Staff(RoleNames.EstateManager, RoleNames.Approver, RoleNames.Administrator), Route("reports")]
public sealed class ReportsController(LandAdminApiClient api, ApiSession session) : AppController(api, session)
{
    [HttpGet("")]
    public async Task<IActionResult> Index() => View(await Api.SalesReportAsync(Aborted));
}
