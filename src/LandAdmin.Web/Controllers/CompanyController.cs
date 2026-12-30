using LandAdmin.Client;
using LandAdmin.Contracts;
using LandAdmin.Web.Infrastructure;
using LandAdmin.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LandAdmin.Web.Controllers;

/// <summary>The first page of a new installation. Once the company is set up it only leads to signing in.</summary>
[Route("setup")]
public sealed class SetupController(LandAdminApiClient api, ApiSession session) : AppController(api, session)
{
    [HttpGet("")]
    public IActionResult Index() => Setup is { Done: false } ? Page(new SetupForm()) : RedirectToAction("Index", "Home");

    [HttpPost("")]
    public async Task<IActionResult> Index(SetupForm form)
    {
        if (Setup is not { Done: false }) return RedirectToAction("Index", "Home");
        if (!ModelState.IsValid) return Page(form);
        try
        {
            var auth = await Api.SetUpAsync(new SetUpRequest(form.CompanyName, form.LegalName, form.FullName.Trim(), form.Email.Trim(), form.PhoneNumber.Trim(), form.Password, form.Code), Aborted);
            await WebSession.SignInAsync(HttpContext, auth);
            Flash($"{form.CompanyName.Trim()} is ready. Add your first land, or give your staff their roles under Team and roles.");
            return RedirectToAction("Index", "Home");
        }
        catch (ApiException e)
        {
            ShowErrors(e, form);
            form.Password = "";
            return Page(form);
        }
    }

    private ViewResult Page(SetupForm form)
    {
        ViewData["NeedsCode"] = Setup!.NeedsCode;
        return View("Index", form);
    }
}

/// <summary>The company's name, on the screens and on what is printed.</summary>
[Authorize, Staff(RoleNames.Administrator), Route("company")]
public sealed class CompanyController(LandAdminApiClient api, ApiSession session) : AppController(api, session)
{
    [HttpGet("")]
    public IActionResult Index() => View(new CompanyForm { Name = Session.Workspace!.Company.Name, LegalName = Session.Workspace.Company.LegalName });

    [HttpPost("")]
    public async Task<IActionResult> Index(CompanyForm form)
    {
        if (!ModelState.IsValid) return View(form);
        try
        {
            await Api.RenameCompanyAsync(new SaveCompanyRequest(form.Name, form.LegalName), Aborted);
            Flash("The company's details are saved.");
            return RedirectToAction(nameof(Index));
        }
        catch (ApiException e) when (e.Status != System.Net.HttpStatusCode.Unauthorized)
        {
            ShowErrors(e, form);
            return View(form);
        }
    }
}
