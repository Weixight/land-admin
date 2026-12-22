using LandAdmin.Client;
using LandAdmin.Contracts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace LandAdmin.Web.Infrastructure;

/// <summary>
/// Base for pages. For a signed-in person it loads their workspaces once per request, selects the
/// one in their workspace cookie, and hands it to the layout for the tenant's name and colour.
/// </summary>
public abstract class AppController(LandAdminApiClient api, ApiSession session) : Controller
{
    protected LandAdminApiClient Api { get; } = api;
    protected ApiSession Session { get; } = session;
    protected IReadOnlyList<WorkspaceDto> Workspaces { get; private set; } = [];

    public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (User.Identity?.IsAuthenticated == true && Session.IsSignedIn)
        {
            Workspaces = await Api.WorkspacesAsync(HttpContext.RequestAborted);
            var wanted = WorkspaceCookie.Read(HttpContext);
            Session.SelectWorkspace(Workspaces.FirstOrDefault(w => w.Tenant.Slug == wanted) ?? Workspaces.FirstOrDefault());
        }

        ViewData[nameof(ApiSession)] = Session;
        ViewData["Workspaces"] = Workspaces;
        await next();
    }

    protected void Flash(string message, bool error = false) => TempData[error ? "Error" : "Notice"] = message;

    protected IActionResult LocalOrHome(string? returnUrl) =>
        Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : RedirectToAction("Index", "Home");
}
