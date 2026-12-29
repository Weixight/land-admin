using LandAdmin.Client;
using LandAdmin.Contracts;
using LandAdmin.Web.Infrastructure;
using LandAdmin.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LandAdmin.Web.Controllers;

[Route("account")]
public sealed class AccountController(LandAdminApiClient api, ApiSession session) : AppController(api, session)
{
    [HttpGet("login")]
    public IActionResult Login(string? returnUrl) =>
        User.Identity?.IsAuthenticated == true ? LocalOrHome(returnUrl) : View(new LoginForm { ReturnUrl = returnUrl });

    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginForm form)
    {
        if (!ModelState.IsValid) return View(form);
        try
        {
            var auth = await Api.LoginAsync(form.Email.Trim(), form.Password, HttpContext.RequestAborted);
            await WebSession.SignInAsync(HttpContext, auth);
            return LocalOrHome(form.ReturnUrl);
        }
        catch (ApiException e)
        {
            ModelState.AddModelError("", e.Message);
            form.Password = "";
            return View(form);
        }
    }

    [HttpGet("register")]
    public IActionResult Register() => View(new RegisterForm());

    [HttpPost("register")]
    public async Task<IActionResult> Register(RegisterForm form)
    {
        if (!ModelState.IsValid) return View(form);
        try
        {
            var auth = await Api.RegisterAsync(new RegisterRequest(form.FullName.Trim(), form.Email.Trim(), form.PhoneNumber.Trim(), form.Password),
                HttpContext.RequestAborted);
            await WebSession.SignInAsync(HttpContext, auth);
            return RedirectToAction(nameof(VerifyPhone));
        }
        catch (ApiException e)
        {
            foreach (var (field, messages) in e.Errors)
                foreach (var m in messages) ModelState.AddModelError(FieldFor(field), m);
            if (e.Errors.Count == 0) ModelState.AddModelError("", e.Message);
            form.Password = "";
            return View(form);
        }
    }

    [Authorize, HttpGet("")]
    public IActionResult Index() => View(new AccountModel(Session.Auth!.User, Session.Workspace, Workspaces));

    [Authorize, HttpGet("verify-phone")]
    public IActionResult VerifyPhone() => View(new VerifyPhoneForm());

    [Authorize, HttpPost("verify-phone")]
    public async Task<IActionResult> VerifyPhone(VerifyPhoneForm form)
    {
        if (!ModelState.IsValid) return View(form);
        try
        {
            var profile = await Api.VerifyPhoneAsync(form.Code, HttpContext.RequestAborted);
            await WebSession.SignInAsync(HttpContext, Session.Auth! with { User = profile });
            Flash("Your phone number is confirmed.");
            return RedirectToAction("Index", "Home");
        }
        catch (ApiException e)
        {
            ModelState.AddModelError(nameof(form.Code), e.Message);
            return View(form);
        }
    }

    [Authorize, HttpPost("resend-code")]
    public async Task<IActionResult> ResendCode()
    {
        try
        {
            await Api.SendPhoneCodeAsync(HttpContext.RequestAborted);
            Flash("A new code is on its way.");
        }
        catch (ApiException e)
        {
            Flash(e.Message, error: true);
        }
        return RedirectToAction(nameof(VerifyPhone));
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        if (Session.IsSignedIn) await Api.LogoutAsync(HttpContext.RequestAborted);
        await WebSession.SignOutAsync(HttpContext);
        return RedirectToAction("Index", "Home");
    }

    private static string FieldFor(string apiField) => apiField switch
    {
        "fullName" => nameof(RegisterForm.FullName),
        "email" => nameof(RegisterForm.Email),
        "phoneNumber" => nameof(RegisterForm.PhoneNumber),
        "password" => nameof(RegisterForm.Password),
        _ => "",
    };
}
