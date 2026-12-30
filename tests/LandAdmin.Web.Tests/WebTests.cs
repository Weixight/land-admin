using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using LandAdmin.Api.Tests;
using LandAdmin.Client;
using LandAdmin.Contracts;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace LandAdmin.Web.Tests;

[Collection(WebCollection.Name)]
public sealed class WebTests(WebFactory web)
{
    private static int _site;

    [Theory]
    [InlineData("/")]
    [InlineData("/team")]
    [InlineData("/payments")]
    [InlineData("/my-land")]
    public async Task Pages_that_need_sign_in_send_visitors_to_sign_in(string page)
    {
        var res = await web.Browser().GetAsync(page);
        Assert.Equal("/account/login", At(res));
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

        Assert.Equal("/my-land", At(res));
        Assert.Contains("No subscriber has the number", html);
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
    public async Task An_administrator_gives_a_role_and_the_activity_log_shows_it()
    {
        var browser = await SignInAsync(ApiFactory.AdminEmail, ApiFactory.AdminPassword);
        var home = await browser.GetStringAsync("/");
        Assert.Contains("Greenfield Estate", home);

        var (_, staff) = await web.Api.NewUserAsync("Estate Manager");
        var team = await TextAsync(await browser.SubmitAsync("/team", "/team/grant", new() { ["Grant.Email"] = staff.User.Email, ["Grant.Role"] = "EstateManager" }));
        Assert.Contains($"Estate manager granted to {staff.User.Email}", team);

        var activity = WebUtility.HtmlDecode(await browser.GetStringAsync("/activity"));
        Assert.Contains("Activity log", activity);
        Assert.Contains("gave someone the Estate manager role", activity);
        Assert.Contains("Demo administrator", activity);
    }

    [Fact]
    public async Task Each_person_opens_only_the_pages_their_role_allows()
    {
        var (_, someone) = await web.Api.NewUserAsync("Plain Person");
        var browser = await SignInAsync(someone.User.Email);
        Assert.Equal("/my-land", At(await browser.GetAsync("/activity")));
        Assert.Equal("/my-land", At(await browser.GetAsync("/payments")));

        var surveyor = await StaffAsync("SurveyOfficer");
        var home = await surveyor.GetStringAsync("/");
        Assert.DoesNotContain("Allot land", home);
        Assert.DoesNotContain("Payments", home);
        var refused = await surveyor.GetAsync("/payments");
        Assert.Equal("/", At(refused));
        Assert.Contains("Your role doesn't open that page.", await TextAsync(refused));
        Assert.Equal("/plans/new", At(await surveyor.GetAsync("/plans/new")));

        var owner = await StaffAsync("Approver");
        Assert.Equal("/payments", At(await owner.GetAsync("/payments")));
        Assert.Equal("/", At(await owner.GetAsync("/allot")));
    }

    [Theory]
    [InlineData("EstateManager", "/ /everything /estates /surveys /plans /account /search /allocations /overdue /reports /payments /subscribers /subscribers/new /realtors /realtors/new", "/realtors/terms /team /activity /company")]
    [InlineData("Approver", "/ /everything /estates /surveys /plans /account /search /allocations /overdue /reports /payments /subscribers /realtors /activity", "/realtors/new /team /payments/new")]
    [InlineData("SurveyOfficer", "/ /everything /estates /surveys /plans /account /search", "/allocations /overdue /reports /subscribers /realtors /activity")]
    public async Task Every_page_in_the_menu_opens_for_the_roles_that_have_it(string role, string open, string closed)
    {
        var browser = await StaffAsync(role);
        foreach (var page in open.Split(' ')) Assert.Equal(page, At(await browser.GetAsync(page)));
        foreach (var page in closed.Split(' ')) Assert.Equal("/", At(await browser.GetAsync(page)));
        // The page that lists everything must not lead anyone to a page they can't open.
        foreach (System.Text.RegularExpressions.Match link in System.Text.RegularExpressions.Regex.Matches(await browser.GetStringAsync("/everything"), "href=\"(/[^\"]*)\""))
        {
            var to = link.Groups[1].Value;
            if (to == "/" || to.Contains("/css/") || to.Contains("/lib/") || to.EndsWith(".svg", StringComparison.Ordinal) || to.EndsWith(".ico", StringComparison.Ordinal)) continue;
            Assert.DoesNotContain("Your role doesn't open that page.", await TextAsync(await browser.GetAsync(WebUtility.HtmlDecode(to))));
        }
    }

    [Fact]
    public async Task Land_goes_from_a_paper_plan_to_a_subscriber_who_sees_it()
    {
        var manager = await StaffAsync("EstateManager");
        var reference = "W" + Guid.NewGuid().ToString("N")[..8];

        // A scan of new land, typed in and saved as its boundary.
        var res = await PostAsync(manager, "/plans/new", "/plans/new", new() { ["NewName"] = "Test Court", ["NewReference"] = reference }, "Scan");
        var plan = At(res);
        Assert.StartsWith("/plans/", plan);
        Assert.Equal("image/png", (await manager.GetAsync(plan + "/file")).Content.Headers.ContentType!.MediaType);
        double e = 550_000, n = 1_000_000 + 5_000 * Interlocked.Increment(ref _site);
        var boundary = new DigitizePlanRequest("Coordinates", "Wgs84Utm31", Corners: [new("P1", e, n), new("P2", e, n + 200), new("P3", e + 250, n + 200), new("P4", e + 250, n)]);
        Assert.Equal(50_000, (await (await JsonAsync(manager, plan, plan + "/preview", boundary)).ReadAsync<PlanDto>()).SquareMetres!.Value, 1e-3);
        var saved = await JsonAsync(manager, plan, plan + "/save", new { title = new PlanTitleDto("P/1", "A Surveyor", null, null), boundary, adopt = true });
        var estate = (await saved.ReadAsync<JsonElement>()).GetProperty("url").GetString()!;
        Assert.Contains("Test Court", await manager.GetStringAsync(estate));

        // Divided into plots.
        var layout = new DivideLandRequest(60, 120, 30);
        var preview = await (await JsonAsync(manager, estate + "/divide", estate + "/divide/preview", layout)).ReadAsync<DividedLandDto>();
        Assert.True(preview.Plots.Count > 40);
        var tooSmall = await JsonAsync(manager, estate + "/divide", estate + "/divide/preview", layout with { PlotWidthFeet = 0 });
        Assert.Equal(HttpStatusCode.BadRequest, tooSmall.StatusCode);
        var page = await TextAsync(await manager.SubmitAsync(estate + "/divide", estate + "/divide", new() { ["PlotWidthFeet"] = "60", ["PlotDepthFeet"] = "120", ["RoadFeet"] = "30" }));
        Assert.Contains("The layout is saved.", page);

        // Two plots to a new subscriber, in monthly payments. A mistake keeps what was entered.
        var land = estate.Split('/')[^1];
        var admin = await web.Api.AdminAsync();
        var plots = (await admin.GetFromJsonAsync<LandDetailDto>($"/api/land/{land}"))!.Allotments;
        var (_, buyer) = await web.Api.NewUserAsync("Buyer Person");
        var phone = buyer.User.PhoneNumber!;
        var form = new Dictionary<string, string>
        {
            ["Estate"] = land, ["By"] = "Plots", ["Plots[0]"] = plots[0].Id.ToString(), ["Plots[1]"] = plots[1].Id.ToString(), ["Kind"] = "Individual", ["Name"] = "Buyer Person",
            ["Phone"] = phone, ["Price"] = "", ["Pay"] = "Monthly", ["FirstPayment"] = "1,000,000", ["Months"] = "10",
        };
        var again = await TextAsync(await manager.SubmitAsync("/allot?estate=" + land, "/allot", form));
        Assert.Contains("Enter the agreed price.", again);
        Assert.Contains("Buyer Person", again);
        form["Price"] = "6,000,001";
        res = await manager.SubmitAsync("/allot?estate=" + land, "/allot", form);
        var allocation = At(res);
        Assert.StartsWith("/allocations/", allocation);
        var letter = await TextAsync(res);
        Assert.Contains("Letter of reservation", letter);
        Assert.Contains("₦6,000,001", letter);

        // It isn't paid for, so allotting it takes a clear yes.
        var refused = await TextAsync(await manager.SubmitAsync(allocation, allocation + "/confirm", []));
        Assert.Contains("Letter of reservation", refused);
        Assert.Contains("Letter of allocation", await TextAsync(await manager.SubmitAsync(allocation, allocation + "/confirm", new() { ["despiteBalance"] = "true" })));

        // Someone else pays part of it, with a receipt.
        var payFor = "/payments/new?allocation=" + allocation.Split('/')[^1];
        res = await PostAsync(manager, payFor, "/payments/new", new()
        {
            ["Id"] = Guid.CreateVersion7().ToString(), ["Allocation"] = allocation.Split('/')[^1], ["Who"] = "Other", ["PayerName"] = "Payer Person", ["Relationship"] = "Brother",
            ["Amount"] = "1,000,000", ["PaidOn"] = DateTime.UtcNow.ToString("yyyy-MM-dd"), ["Method"] = "BankTransfer", ["Reference"] = reference,
        }, "Proof");
        var payment = At(res);
        var receipt = await TextAsync(res);
        Assert.Contains("Recorded ₦1,000,000 from Payer Person.", receipt);
        Assert.Contains("₦5,000,001", receipt);
        Assert.Equal("image/png", (await manager.GetAsync(payment + "/proof")).Content.Headers.ContentType!.MediaType);

        // Its receipt, and the pages that gather it all.
        var printed = await TextAsync(await manager.GetAsync(payment + "/receipt"));
        Assert.Contains("₦1,000,000", printed);
        Assert.Contains("Received from <b>Payer Person</b>", printed);
        Assert.Contains("Buyer Person", await TextAsync(await manager.GetAsync("/allocations?state=Allotted&search=Buyer")));
        Assert.Contains("Test Court", await manager.GetStringAsync("/reports"));
        Assert.Contains("Test Court", await manager.GetStringAsync("/estates"));
        Assert.Contains("Nothing matches", await manager.GetStringAsync("/search?q=" + Guid.NewGuid()));
        var asked = new HttpRequestMessage(HttpMethod.Get, "/search?q=" + reference) { Headers = { { "X-Requested-With", "fetch" } } };
        var hits = await (await manager.SendAsync(asked)).Content.ReadAsStringAsync();
        Assert.Contains(payment, hits);
        Assert.DoesNotContain("<html", hits); // only the list, for the box at the top of the page

        // The subscriber sees it once their number is confirmed, and nobody else's.
        var subscriber = await SignInAsync(buyer.User.Email);
        Assert.Contains("Confirm your phone number", await subscriber.GetStringAsync("/my-land"));
        await subscriber.SubmitAsync("/account/verify-phone", "/account/verify-phone", new() { ["Code"] = web.Api.Sms.LastCodeFor(phone) });
        var mine = WebUtility.HtmlDecode(await subscriber.GetStringAsync("/my-land"));
        Assert.Contains("Test Court", mine);
        Assert.Contains("₦5,000,001", mine);
        Assert.Contains(reference, mine);

        // Only the owner's side can cancel a payment.
        Assert.Equal("/", At(await manager.SubmitAsync("/payments", payment + "/cancel", new() { ["reason"] = "Wrong" })));
        var owner = await StaffAsync("Approver");
        Assert.Contains("The payment is cancelled.", await TextAsync(await owner.SubmitAsync("/payments", payment + "/cancel", new() { ["reason"] = "Bounced" })));
        Assert.Contains("Buyer Person", await manager.GetStringAsync("/subscribers?search=" + phone[1..]));
    }

    [Fact]
    public async Task A_farm_is_cut_to_the_acre_when_it_is_allotted()
    {
        var manager = await StaffAsync("EstateManager");
        var res = await PostAsync(manager, "/plans/new", "/plans/new", new() { ["NewName"] = "Test Farm", ["NewReference"] = "F" + Guid.NewGuid().ToString("N")[..8] }, "Scan");
        double e = 580_000, n = 1_000_000 + 5_000 * Interlocked.Increment(ref _site);
        var boundary = new DigitizePlanRequest("Coordinates", "Wgs84Utm31", Corners: [new(null, e, n), new(null, e, n + 1500), new(null, e + 2000, n + 1500), new(null, e + 2000, n)]);
        var saved = await JsonAsync(manager, At(res), At(res) + "/save", new { title = new PlanTitleDto(null, null, null, null), boundary, adopt = true });
        var land = (await saved.ReadAsync<JsonElement>()).GetProperty("url").GetString()!.Split('/')[^1];

        var cut = await (await JsonAsync(manager, "/allot?estate=" + land, "/allot/cut/" + land, new LandSizeDto(300, "Acre"))).ReadAsync<CutPreviewDto>();
        Assert.Equal(300 * 4046.8564224, cut.SquareMetres, 1.0);
        var letter = await TextAsync(await manager.SubmitAsync("/allot?estate=" + land, "/allot", new()
        {
            ["Estate"] = land, ["By"] = "Area", ["Quantity"] = "300", ["Unit"] = "Acre", ["UsedFor"] = "Oil palm", ["Kind"] = "Organisation", ["Name"] = "Test Cooperative", ["Phone"] = "08091112222",
            ["Price"] = "255000000", ["Pay"] = "Once", ["AllotNow"] = "true",
        }));
        Assert.Contains("300 acres", letter);
        Assert.Contains("₦255,000,000", letter);
    }

    [Fact]
    public async Task A_realtor_is_added_named_on_a_sale_and_paid()
    {
        var manager = await StaffAsync("EstateManager");
        var admin = await web.Api.AdminAsync();
        var land = await (await admin.PostAsJsonAsync("/api/land", new CreateLandRequest("R" + Guid.NewGuid().ToString("N")[..8], "Realtor Court"))).ReadAsync<LandDto>();
        var plots = await (await admin.PostAsJsonAsync($"/api/land/{land.Id}/layout", new SetOutLayoutRequest("A", 1, 1, new LandSizeDto(1, "Plot")))).ReadAsync<List<LandDto>>();

        var form = new Dictionary<string, string> { ["Name"] = "Rita Realtor", ["Phone"] = "08095556666", ["Rate"] = "lots", ["Bank"] = "Test Bank", ["AccountNumber"] = "0123456789" };
        var again = await TextAsync(await manager.SubmitAsync("/realtors/new", "/realtors/save", form));
        Assert.Contains("Enter the commission as a percentage", again);
        Assert.Contains("Rita Realtor", again);
        form["Rate"] = "7.5%";
        var res = await manager.SubmitAsync("/realtors/new", "/realtors/save", form);
        var realtor = At(res);
        Assert.Contains("7.5%", await TextAsync(res));

        // Chosen while allotting, at the rate agreed for this buyer.
        var id = realtor.Split('/')[^1];
        res = await manager.SubmitAsync("/allot?estate=" + land.Id, "/allot", new()
        {
            ["Estate"] = land.Id.ToString(), ["By"] = "Plots", ["Plots[0]"] = plots[0].Id.ToString(), ["Kind"] = "Individual", ["Name"] = "Realtor Buyer", ["Phone"] = "08097778888",
            ["Price"] = "2,000,000", ["Pay"] = "Once", ["RealtorId"] = id, ["CommissionRate"] = "5",
        });
        var allocation = At(res);
        Assert.Contains("5%, ₦100,000 in all", await TextAsync(res));
        Assert.Contains("6%, ₦120,000 in all", await TextAsync(await manager.SubmitAsync(allocation, allocation + "/realtor", new() { ["realtor"] = id, ["rate"] = "6" })));
        var sale = Guid.Parse(allocation.Split('/')[^1]);
        await (await admin.PostAsJsonAsync($"/api/allocations/{sale}/payments", new RecordPaymentRequest(Guid.NewGuid(), 1_000_000, DateOnly.FromDateTime(DateTime.UtcNow), "Cash", null, new PayerDto("Realtor Buyer")))).ReadAsync<PaymentDto>();

        // What is owed is filled in already. An advance takes a clear yes.
        Assert.Contains("value=\"60,000\"", await manager.GetStringAsync(realtor + "/pay"));
        var payout = new Dictionary<string, string>
        {
            ["Id"] = Guid.CreateVersion7().ToString(), ["Parts[0].Sale"] = sale.ToString(), ["Parts[0].Amount"] = "70,000", ["PaidOn"] = DateTime.UtcNow.ToString("yyyy-MM-dd"), ["Method"] = "BankTransfer", ["Reference"] = "WEB-" + sale,
        };
        Assert.Contains("is more than the ₦60,000.00 owed", await TextAsync(await manager.SubmitAsync(realtor + "/pay", realtor + "/pay", payout)));
        payout["Parts[0].Amount"] = "60,000";
        var page = await TextAsync(await manager.SubmitAsync(realtor + "/pay", realtor + "/pay", payout));
        Assert.Contains("Recorded ₦60,000 of commission.", page);
        Assert.Contains("WEB-" + sale, page);
        Assert.DoesNotContain("Cancel this payout", page);

        var owner = await StaffAsync("Approver");
        var cancel = System.Text.RegularExpressions.Regex.Match(await owner.GetStringAsync(realtor), "/realtors/[0-9a-f-]{36}/payouts/[0-9a-f-]{36}/cancel").Value;
        Assert.Contains("The payout is cancelled.", await TextAsync(await owner.SubmitAsync(realtor, cancel, new() { ["reason"] = "Returned" })));
        Assert.Contains("cancelled a commission payout of ₦60,000.00 to Rita Realtor: Returned", await TextAsync(await owner.GetAsync("/activity")));
        Assert.Contains(realtor, await manager.GetStringAsync("/search?q=Rita"));
    }

    [Fact]
    public async Task An_administrator_sets_the_usual_commission()
    {
        var browser = await SignInAsync(ApiFactory.AdminEmail, ApiFactory.AdminPassword);
        Assert.Contains("0 to 100", await TextAsync(await browser.SubmitAsync("/realtors/terms", "/realtors/terms", new() { ["Rate"] = "120", ["Timing"] = "AsPaid" })));
        var page = await TextAsync(await browser.SubmitAsync("/realtors/terms", "/realtors/terms", new() { ["Rate"] = "8", ["Timing"] = "WhenPaidUp" }));
        await browser.SubmitAsync("/realtors/terms", "/realtors/terms", new() { ["Rate"] = "10", ["Timing"] = "AsPaid" }); // the other tests share this company
        Assert.Contains("<b>8%</b> of the price, earned when the land is fully paid for", page);
    }

    [Fact]
    public async Task An_administrator_manages_the_plot_sizes()
    {
        var browser = web.Browser();
        await browser.SubmitAsync("/account/login", "/account/login", new() { ["Email"] = ApiFactory.AdminEmail, ["Password"] = ApiFactory.AdminPassword });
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
    }

    [Fact]
    public async Task A_new_installation_opens_on_the_setup_page_and_then_belongs_to_one_company()
    {
        using var api = web.Api.NewInstallation("open-sesame");
        using var site = web.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddHttpClient<LandAdminApiClient>().ConfigurePrimaryHttpMessageHandler(() => api.Server.CreateHandler())));
        HttpClient Browser() => site.CreateClient(new() { AllowAutoRedirect = true, HandleCookies = true });
        var browser = Browser();
        foreach (var page in new[] { "/", "/account/login", "/account/register", "/payments" }) Assert.Equal("/setup", At(await browser.GetAsync(page)));

        var form = new Dictionary<string, string>
        {
            ["CompanyName"] = "Ọlá Homes", ["LegalName"] = "Ọlá Homes and Land Ltd", ["FullName"] = "Ola Owner", ["Email"] = "ola@test.local", ["PhoneNumber"] = "08030000001", ["Password"] = "Password123", ["Code"] = "guess",
        };
        var refused = await TextAsync(await browser.SubmitAsync("/setup", "/setup", form));
        Assert.Contains("That setup code is not right.", refused);
        Assert.Contains("Ọlá Homes and Land Ltd", refused); // what they typed is still there
        form["Code"] = "open-sesame";
        var res = await browser.SubmitAsync("/setup", "/setup", form);
        Assert.Equal("/", At(res));
        Assert.Contains("Ọlá Homes is ready.", await TextAsync(res));
        Assert.Equal("/team", At(await browser.GetAsync("/team")));

        // It can't be done twice, and everyone sees the company's name before they sign in.
        var visitor = Browser();
        Assert.Equal("/account/login", At(await visitor.GetAsync("/setup")));
        Assert.Contains("Ọlá Homes", await TextAsync(await visitor.GetAsync("/account/login")));

        var renamed = await TextAsync(await browser.SubmitAsync("/company", "/company", new() { ["Name"] = "Ola Estates", ["LegalName"] = "" }));
        Assert.Contains("The company's details are saved.", renamed);
        Assert.Contains("Ola Estates", await TextAsync(await visitor.GetAsync("/account/login")));
        Assert.Contains("changed the company's name to Ola Estates", await TextAsync(await browser.GetAsync("/activity")));
    }

    private static string At(HttpResponseMessage res) => res.RequestMessage!.RequestUri!.AbsolutePath;
    private static async Task<string> TextAsync(HttpResponseMessage res) => WebUtility.HtmlDecode(await res.Content.ReadAsStringAsync());

    private async Task<HttpClient> SignInAsync(string email, string password = "Password123")
    {
        var browser = web.Browser();
        await browser.SubmitAsync("/account/login", "/account/login", new() { ["Email"] = email, ["Password"] = password });
        return browser;
    }

    private async Task<HttpClient> StaffAsync(string role)
    {
        var (_, person) = await web.Api.NewUserAsync("Staff " + role);
        var admin = await web.Api.AdminAsync();
        (await admin.PostAsJsonAsync("/api/members", new GrantRoleRequest(person.User.Email, role))).EnsureSuccessStatusCode();
        return await SignInAsync(person.User.Email);
    }

    /// <summary>Sends JSON as the page's script does, with the token in a header.</summary>
    private static async Task<HttpResponseMessage> JsonAsync(HttpClient browser, string page, string action, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, action) { Content = JsonContent.Create(body) };
        request.Headers.Add("RequestVerificationToken", WebFactory.AntiForgeryToken(await browser.GetStringAsync(page)));
        request.Headers.Accept.Add(new("application/json"));
        return await browser.SendAsync(request);
    }

    /// <summary>Sends a form that has a file on it.</summary>
    private static async Task<HttpResponseMessage> PostAsync(HttpClient browser, string page, string action, Dictionary<string, string> fields, string file)
    {
        var form = new MultipartFormDataContent { { new StringContent(WebFactory.AntiForgeryToken(await browser.GetStringAsync(page))), "__RequestVerificationToken" } };
        foreach (var (name, value) in fields) form.Add(new StringContent(value), name);
        var scan = new ByteArrayContent(Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg=="));
        scan.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(scan, file, "scan.png");
        return await browser.PostAsync(action, form);
    }
}
