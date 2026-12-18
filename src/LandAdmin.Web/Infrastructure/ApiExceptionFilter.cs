using System.Net;
using LandAdmin.Client;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ViewFeatures;

namespace LandAdmin.Web.Infrastructure;

/// <summary>
/// An API failure the page did not handle: an ended session goes to sign in, anything else returns
/// to Home with the API's message. The API's own words are written for the person using the app.
/// </summary>
public sealed class ApiExceptionFilter(ITempDataDictionaryFactory tempData) : IAsyncExceptionFilter
{
    public async Task OnExceptionAsync(ExceptionContext context)
    {
        if (context.Exception is HttpRequestException)
        {
            context.Result = new ContentResult
            {
                StatusCode = StatusCodes.Status503ServiceUnavailable,
                ContentType = "text/plain",
                Content = "The land administration service cannot be reached. Try again shortly.",
            };
            context.ExceptionHandled = true;
            return;
        }

        if (context.Exception is not ApiException e) return;

        if (e.Status == HttpStatusCode.Unauthorized)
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
}
