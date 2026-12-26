using System.Net;
using LandAdmin.Client;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ViewFeatures;

namespace LandAdmin.Web.Infrastructure;

/// <summary>
/// An API failure the page did not handle: an ended session goes to sign in, anything else returns
/// to Home with the API's message. A script that asked for JSON gets the message instead.
/// The API's own words are written for the person using the app.
/// </summary>
public sealed class ApiExceptionFilter(ITempDataDictionaryFactory tempData) : IAsyncExceptionFilter
{
    public async Task OnExceptionAsync(ExceptionContext context)
    {
        var wantsJson = context.HttpContext.Request.Headers.Accept.ToString().Contains("application/json");
        if (context.Exception is HttpRequestException)
        {
            if (wantsJson)
            {
                context.Result = Message("The land service cannot be reached. Try again shortly.", StatusCodes.Status503ServiceUnavailable);
                context.ExceptionHandled = true;
                return;
            }
            context.Result = new ContentResult
            {
                StatusCode = StatusCodes.Status503ServiceUnavailable,
                ContentType = "text/plain",
                Content = "The land service cannot be reached. Try again shortly.",
            };
            context.ExceptionHandled = true;
            return;
        }

        if (context.Exception is not ApiException e) return;

        if (wantsJson)
        {
            context.Result = Message(e.Message, (int)e.Status);
        }
        else if (e.Status == HttpStatusCode.Unauthorized)
        {
            await WebSession.SignOutAsync(context.HttpContext);
            context.Result = new RedirectToActionResult("Login", "Account", new { returnUrl = context.HttpContext.Request.Path.Value });
        }
        else
        {
            tempData.GetTempData(context.HttpContext)["Error"] = e.Message;
            context.Result = new RedirectToActionResult("Index", "Home", null);
        }
        context.ExceptionHandled = true;
    }

    private static JsonResult Message(string message, int status) => new(new { message }) { StatusCode = status };
}
