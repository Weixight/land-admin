using LandAdmin.Client;
using LandAdmin.Contracts;
using LandAdmin.Web.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace LandAdmin.Web.Infrastructure;

/// <summary>
/// Only staff of the current estate who hold one of these roles may open the page. Without roles, any staff may.
/// The API checks again; this is what keeps people away from pages they can't use.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class StaffAttribute(params string[] roles) : Attribute
{
    public IReadOnlyList<string> Roles { get; } = roles;
}

/// <summary>
/// Base for pages. For a signed-in person it loads the estates they work for once per request, selects the one in
/// their workspace cookie, and hands it to the layout.
/// </summary>
public abstract class AppController(LandAdminApiClient api, ApiSession session) : Controller
{
    protected LandAdminApiClient Api { get; } = api;
    protected ApiSession Session { get; } = session;
    protected IReadOnlyList<WorkspaceDto> Workspaces { get; private set; } = [];
    protected WorkWaitingDto? Work { get; private set; }

    /// <summary>A script on the page asked for this, to show it without leaving the page.</summary>
    protected bool IsPart => Request.Headers.XRequestedWith == "fetch";
    protected IActionResult PageOrPart(string view, object model) => IsPart ? PartialView(view, model) : View(view, model);
    protected CancellationToken Aborted => HttpContext.RequestAborted;

    public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (User.Identity?.IsAuthenticated == true && Session.IsSignedIn)
        {
            // This app is for private estates. A person's other workspaces belong to other apps.
            Workspaces = (await Api.WorkspacesAsync(Aborted)).Where(w => w.Tenant.Kind == "PrivateEstate" && w.Roles.Any(RoleLabels.Staff.Contains)).ToList();
            var wanted = WorkspaceCookie.Read(HttpContext);
            Session.SelectWorkspace(Workspaces.FirstOrDefault(w => w.Tenant.Slug == wanted) ?? Workspaces.FirstOrDefault());
        }

        // The counts in the menu and the bell. A script fetching a part of a page doesn't show them.
        if (Session.Workspace is not null && HttpMethods.IsGet(Request.Method) && !IsPart)
        {
            try { Work = await Api.WorkAsync(Aborted); }
            catch (ApiException e) when (e.Status != System.Net.HttpStatusCode.Unauthorized) { /* the page still works without them */ }
        }
        ViewData["Work"] = Work;
        ViewData[nameof(ApiSession)] = Session;
        ViewData["Workspaces"] = Workspaces;

        if (context.ActionDescriptor.EndpointMetadata.OfType<StaffAttribute>().LastOrDefault() is { } staff
            && !(Session.Workspace is { } ws && (staff.Roles.Count == 0 || staff.Roles.Any(ws.Roles.Contains))))
        {
            Flash("Your role in this estate doesn't open that page.", error: true);
            context.Result = RedirectToAction("Index", "Home");
            return;
        }
        await next();
    }

    protected void Flash(string message, bool error = false) => TempData[error ? "Error" : "Notice"] = message;

    protected IActionResult LocalOrHome(string? returnUrl) =>
        Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : RedirectToAction("Index", "Home");

    /// <summary>Does something and goes back to a page, with what happened written at the top of it.</summary>
    protected async Task<IActionResult> DoAsync(Func<Task> work, string done, IActionResult next)
    {
        try
        {
            await work();
            Flash(done);
        }
        catch (ApiException e) when (e.Status != System.Net.HttpStatusCode.Unauthorized)
        {
            Flash(e.Message, error: true);
        }
        return next;
    }

    protected FileContentResult Shown(DownloadedFile file) => File(file.Bytes, file.ContentType);
}
