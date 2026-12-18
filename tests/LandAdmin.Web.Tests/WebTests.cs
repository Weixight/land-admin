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
    }
}
