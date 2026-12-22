using System.Net;
using LandAdmin.Api.Tests;

namespace LandAdmin.Web.Tests;

[Collection(WebCollection.Name)]
public sealed class WebTests(WebFactory web)
{
    [Fact]
    public async Task Signed_out_visitors_see_the_landing_page_with_the_ministries_and_estates()
    {
        var html = await web.Browser().GetStringAsync("/");
        Assert.Contains("Land services in one place", html);
        Assert.Contains("Oyo State Ministry of Lands", html);
        Assert.Contains("Greenfield Estate", html);
    }

    [Fact]
    public async Task Pages_that_need_sign_in_send_visitors_to_sign_in()
    {
        var res = await web.Browser().GetAsync("/team");
        Assert.Equal("/account/login", res.RequestMessage!.RequestUri!.AbsolutePath);
    }

    [Fact]
    public async Task Registering_asks_for_the_phone_code_and_confirming_it_reaches_home()
    {
        var browser = web.Browser();
        var phone = $"0805{Random.Shared.Next(1_000_000, 9_999_999)}";
        var res = await browser.SubmitAsync("/account/register", "/account/register", new()
        {
            ["FullName"] = "Ngozi Okafor",
            ["Email"] = $"ngozi-{Guid.NewGuid():N}@test.local",
            ["PhoneNumber"] = phone,
            ["Password"] = "Password123",
        });
        Assert.Equal("/account/verify-phone", res.RequestMessage!.RequestUri!.AbsolutePath);

        var code = web.Api.Sms.LastCodeFor("+234" + phone[1..]);
        res = await browser.SubmitAsync("/account/verify-phone", "/account/verify-phone", new() { ["Code"] = code });
        var html = await res.Content.ReadAsStringAsync();

        Assert.Equal("/", res.RequestMessage!.RequestUri!.AbsolutePath);
        Assert.Contains("Welcome, Ngozi", html);
        Assert.Contains("Your phone number is confirmed.", html);
        Assert.DoesNotContain("Confirm your phone number", html);
    }

    [Fact]
    public async Task A_wrong_password_shows_the_reason_on_the_sign_in_page()
    {
        var res = await web.Browser().SubmitAsync("/account/login", "/account/login", new()
        {
            ["Email"] = ApiFactory.AdminEmail,
            ["Password"] = "not-the-password",
        });
        var html = await res.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Contains("That email and password do not match an account.", html);
    }

    [Fact]
    public async Task An_administrator_switches_workspace_and_grants_a_role_in_that_tenant()
    {
        var browser = web.Browser();
        var res = await browser.SubmitAsync("/account/login", "/account/login", new()
        {
            ["Email"] = ApiFactory.AdminEmail,
            ["Password"] = ApiFactory.AdminPassword,
        });
        Assert.Contains("Workspace", await res.Content.ReadAsStringAsync());

        res = await browser.SubmitAsync("/", "/Home/Select", new() { ["slug"] = "greenfield-estate" });
        var home = await res.Content.ReadAsStringAsync();
        Assert.Contains("GREENFIELD", home);
        Assert.Contains("--brand: #1F5F8B", home);

        var (_, staff) = await web.Api.NewUserAsync("Estate Manager");
        res = await browser.SubmitAsync("/team", "/team/grant", new()
        {
            ["Grant.Email"] = staff.User.Email,
            ["Grant.Role"] = "EstateManager",
        });
        var team = await res.Content.ReadAsStringAsync();
        Assert.Contains("Estate manager granted to", team);
        Assert.Contains(staff.User.Email, team);

        // The grant shows on the activity log, named after the administrator who made it.
        var activity = await browser.GetStringAsync("/activity");
        Assert.Contains("Activity log", activity);
        Assert.Contains("granted the Estate manager role", activity);
        Assert.Contains("Platform administrator", activity);

        var directory = await browser.GetStringAsync("/Home/Directory");
        Assert.Contains("Ministries and estates", directory);
        Assert.Contains("Oyo State Ministry of Lands", directory);
    }

    [Fact]
    public async Task A_citizen_cannot_open_the_activity_log()
    {
        var browser = web.Browser();
        var (_, citizen) = await web.Api.NewUserAsync("Plain Citizen");
        await browser.SubmitAsync("/account/login", "/account/login", new()
        {
            ["Email"] = citizen.User.Email,
            ["Password"] = "Password123",
        });
        var res = await browser.GetAsync("/activity");
        Assert.Equal("/", res.RequestMessage!.RequestUri!.AbsolutePath);
        Assert.DoesNotContain("Activity log</h1>", await res.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task An_administrator_manages_their_estates_plot_sizes()
    {
        var browser = web.Browser();
        await browser.SubmitAsync("/account/login", "/account/login", new() { ["Email"] = ApiFactory.AdminEmail, ["Password"] = ApiFactory.AdminPassword });
        await browser.SubmitAsync("/", "/Home/Select", new() { ["slug"] = "greenfield-estate" });
        Task<string> Page(HttpResponseMessage r) => r.Content.ReadAsStringAsync();
        static string Decode(string html) => WebUtility.HtmlDecode(html);

        var html = Decode(await browser.GetStringAsync("/plot-sizes"));
        Assert.Contains("60 × 120 ft", html);
        Assert.DoesNotContain("50 × 100 ft", html);

        html = Decode(await Page(await browser.SubmitAsync("/plot-sizes", "/plot-sizes/add", new() { ["WidthFeet"] = "50", ["DepthFeet"] = "100" })));
        Assert.Contains("Plot size added.", html);
        var id = System.Text.RegularExpressions.Regex.Match(html, "/plot-sizes/([0-9a-f-]{36})/standard").Groups[1].Value;

        html = Decode(await Page(await browser.SubmitAsync("/plot-sizes", $"/plot-sizes/{id}", new() { ["Name"] = "Small plot", ["SquareMetres"] = "450.5" })));
        Assert.Contains("Small plot", html);
        Assert.Contains("450.5 m²", html);
        html = Decode(await Page(await browser.SubmitAsync("/plot-sizes", $"/plot-sizes/{id}/standard", new())));
        Assert.DoesNotContain($"/plot-sizes/{id}/remove", html);
        html = Decode(await Page(await browser.SubmitAsync("/plot-sizes", "/plot-sizes/add", new() { ["SquareMetres"] = "3" })));
        Assert.Contains("between 50 and 100,000", html);

        // Another ministry keeps its own list.
        await browser.SubmitAsync("/", "/Home/Select", new() { ["slug"] = "oyo" });
        Assert.DoesNotContain("Small plot", await browser.GetStringAsync("/plot-sizes"));
    }
}
