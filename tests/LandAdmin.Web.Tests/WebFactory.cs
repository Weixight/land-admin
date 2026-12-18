using System.Text.RegularExpressions;
using LandAdmin.Api.Tests;
using LandAdmin.Client;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace LandAdmin.Web.Tests;

/// <summary>Runs the web app with its API calls going to the real API (in memory) on a throwaway SQL Server.</summary>
public sealed partial class WebFactory : WebApplicationFactory<WebEntryPoint>, IAsyncLifetime
{
    public ApiFactory Api { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("Api:BaseUrl", "http://localhost/");
        builder.ConfigureServices(s => s.AddHttpClient<LandAdminApiClient>()
            .ConfigurePrimaryHttpMessageHandler(() => Api.Server.CreateHandler()));
    }

    public async Task InitializeAsync()
    {
        await Api.InitializeAsync();
        _ = Api.CreateClient(); // start the API so the database is migrated and seeded
    }

    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();
        await Api.DisposeAsync();
    }

    public HttpClient Browser() => CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = true, HandleCookies = true });

    /// <summary>Reads the anti-forgery token from a page's form, as a browser would send it back.</summary>
    public static string AntiForgeryToken(string html) =>
        TokenPattern().Match(html) is { Success: true } m ? m.Groups[1].Value : throw new InvalidOperationException("No anti-forgery token on the page.");

    [GeneratedRegex("name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"")]
    private static partial Regex TokenPattern();
}

[CollectionDefinition(Name)]
public sealed class WebCollection : ICollectionFixture<WebFactory>
{
    public const string Name = "web";
}

internal static class BrowserExtensions
{
    public static async Task<HttpResponseMessage> SubmitAsync(this HttpClient browser, string formPage, string action, Dictionary<string, string> fields)
    {
        var html = await browser.GetStringAsync(formPage);
        fields["__RequestVerificationToken"] = WebFactory.AntiForgeryToken(html);
        return await browser.PostAsync(action, new FormUrlEncodedContent(fields));
    }
}
