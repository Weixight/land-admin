using LandAdmin.Client;
using LandAdmin.Contracts;
using LandAdmin.Web.Infrastructure;
using LandAdmin.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LandAdmin.Web.Controllers;

/// <summary>For a tenant administrator: staff and the roles they hold in the current ministry or estate.</summary>
[Authorize, Route("team")]
public sealed class TeamController(LandAdminApiClient api, ApiSession session) : AppController(api, session)
{
    [HttpGet("")]
    public async Task<IActionResult> Index()
    {
        if (Session.Workspace is not { } ws || !Session.HasRole(RoleNames.Administrator))
        {
            Flash("Only an administrator of this ministry or estate can manage its team.", error: true);
            return RedirectToAction("Index", "Home");
        }
        return View(new TeamViewModel { Workspace = ws, Members = await Api.MembersAsync(HttpContext.RequestAborted) });
    }

    [HttpPost("grant")]
    public async Task<IActionResult> Grant([Bind(Prefix = "Grant")] GrantRoleForm form)
    {
        if (!ModelState.IsValid)
        {
            Flash(ModelState.Values.SelectMany(v => v.Errors).First().ErrorMessage, error: true);
            return RedirectToAction(nameof(Index));
        }
        try
        {
            await Api.GrantRoleAsync(form.Email.Trim(), form.Role, HttpContext.RequestAborted);
            Flash($"{RoleLabels.For(form.Role)} granted to {form.Email.Trim()}.");
        }
        catch (ApiException e) when (e.Status != System.Net.HttpStatusCode.Unauthorized)
        {
            Flash(e.Message, error: true);
        }
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("revoke")]
    public async Task<IActionResult> Revoke(Guid userId, string role)
    {
        try
        {
            await Api.RevokeRoleAsync(userId, role, HttpContext.RequestAborted);
            Flash($"{RoleLabels.For(role)} removed.");
        }
        catch (ApiException e) when (e.Status != System.Net.HttpStatusCode.Unauthorized)
        {
            Flash(e.Message, error: true);
        }
        return RedirectToAction(nameof(Index));
    }
}
