using LandAdmin.Client;
using LandAdmin.Contracts;
using LandAdmin.Web.Infrastructure;
using LandAdmin.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LandAdmin.Web.Controllers;

/// <summary>Staff and the roles they hold in the current estate.</summary>
[Authorize, Staff(RoleNames.Administrator), Route("team")]
public sealed class TeamController(LandAdminApiClient api, ApiSession session) : AppController(api, session)
{
    [HttpGet("")]
    public async Task<IActionResult> Index() => View(new TeamViewModel { Workspace = Session.Workspace!, Members = await Api.MembersAsync(Aborted) });

    [HttpPost("grant")]
    public async Task<IActionResult> Grant([Bind(Prefix = "Grant")] GrantRoleForm form)
    {
        if (!ModelState.IsValid)
        {
            Flash(ModelState.Values.SelectMany(v => v.Errors).First().ErrorMessage, error: true);
            return RedirectToAction(nameof(Index));
        }
        return await DoAsync(() => Api.GrantRoleAsync(form.Email.Trim(), form.Role, Aborted), $"{RoleLabels.For(form.Role)} granted to {form.Email.Trim()}.", RedirectToAction(nameof(Index)));
    }

    [HttpPost("revoke")]
    public Task<IActionResult> Revoke(Guid userId, string role) =>
        DoAsync(() => Api.RevokeRoleAsync(userId, role, Aborted), $"{RoleLabels.For(role)} removed.", RedirectToAction(nameof(Index)));
}
