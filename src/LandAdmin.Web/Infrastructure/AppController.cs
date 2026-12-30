using LandAdmin.Client;
using LandAdmin.Contracts;
using LandAdmin.Web.Controllers;
using LandAdmin.Web.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace LandAdmin.Web.Infrastructure;

/// <summary>
/// Only staff who hold one of these roles may open the page. Without roles, any staff may.
/// The API checks again; this is what keeps people away from pages they can't use.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class StaffAttribute(params string[] roles) : Attribute
{
    public IReadOnlyList<string> Roles { get; } = roles;
}

/// <summary>
/// Base for pages. Loads the company once per request, with the signed-in person's roles in it, and hands them to the
/// layout. Until the app is set up, every page leads to the setup page.
/// </summary>
public abstract class AppController(LandAdminApiClient api, ApiSession session) : Controller
{
    protected LandAdminApiClient Api { get; } = api;
    protected ApiSession Session { get; } = session;
    protected SetupStateDto? Setup { get; private set; }
    protected WorkWaitingDto? Work { get; private set; }

    /// <summary>A script on the page asked for this, to show it without leaving the page.</summary>
    protected bool IsPart => Request.Headers.XRequestedWith == "fetch";
    protected IActionResult PageOrPart(string view, object model) => IsPart ? PartialView(view, model) : View(view, model);
    protected CancellationToken Aborted => HttpContext.RequestAborted;

    public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (User.Identity?.IsAuthenticated == true && Session.IsSignedIn)
        {
            var here = await Api.WorkspaceAsync(Aborted);
            ViewData["Company"] = here.Company.Name;
            // Someone without a staff role is a subscriber: they see their own land and nothing else.
            Session.SelectWorkspace(here.Roles.Any(RoleLabels.Staff.Contains) ? here : null);
        }
        else
        {
            Setup = await Api.SetupStateAsync(Aborted);
            ViewData["Company"] = Setup.CompanyName;
            if (!Setup.Done && this is not SetupController)
            {
                context.Result = RedirectToAction("Index", "Setup");
                return;
            }
        }

        // The counts in the menu and the bell. A script fetching a part of a page doesn't show them.
        if (Session.Workspace is not null && HttpMethods.IsGet(Request.Method) && !IsPart)
        {
            try { Work = await Api.WorkAsync(Aborted); }
            catch (ApiException e) when (e.Status != System.Net.HttpStatusCode.Unauthorized) { /* the page still works without them */ }
        }
        ViewData["Work"] = Work;
        ViewData[nameof(ApiSession)] = Session;

        if (context.ActionDescriptor.EndpointMetadata.OfType<StaffAttribute>().LastOrDefault() is { } staff
            && !(Session.Workspace is { } ws && (staff.Roles.Count == 0 || staff.Roles.Any(ws.Roles.Contains))))
        {
            Flash("Your role doesn't open that page.", error: true);
            context.Result = RedirectToAction("Index", "Home");
            return;
        }
        await next();
    }

    protected void Flash(string message, bool error = false) => TempData[error ? "Error" : "Notice"] = message;

    /// <summary>Puts what the API said is wrong next to the fields it is about. They have the same names there and on the form.</summary>
    protected void ShowErrors(ApiException e, object form)
    {
        foreach (var (field, messages) in e.Errors)
        {
            var name = form.GetType().GetProperties().FirstOrDefault(p => p.Name.Equals(field, StringComparison.OrdinalIgnoreCase))?.Name ?? "";
            foreach (var m in messages) ModelState.AddModelError(name, m);
        }
        if (e.Errors.Count == 0) ModelState.AddModelError("", e.Message);
    }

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
