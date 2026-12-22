using System.Net;
using System.Net.Http.Json;
using LandAdmin.Contracts;
using LandAdmin.Domain.Land;
using LandAdmin.Infrastructure.Seeding;

namespace LandAdmin.Api.Tests;

[Collection(ApiCollection.Name)]
public sealed class LandSurveyTests(ApiFactory api)
{
    private static int _site;

    private static string Ref(string prefix) => $"{prefix}-{Guid.NewGuid():N}"[..16];

    /// <summary>Each test works on its own ground, 2 km from the last, so whole lands never overlap by accident.</summary>
    private static (double Lat, double Lon) NewSite() => (7.2 + 0.02 * Interlocked.Increment(ref _site), 3.7);

    /// <summary>A rectangle of the given metres, offset east and north of the site.</summary>
    private static List<SurveyPointDto> Rect((double Lat, double Lon) site, double east, double north, double width, double depth, double accuracy = 0.012, string fix = "RtkFixed")
    {
        const double mLat = 110_580;
        var mLon = 111_320 * Math.Cos(double.DegreesToRadians(site.Lat));
        (double E, double N)[] corners = [(east, north), (east, north + depth), (east + width, north + depth), (east + width, north)];
        return corners.Select((c, i) => new SurveyPointDto($"B{i + 1}", site.Lat + c.N / mLat, site.Lon + c.E / mLon, 210, accuracy, fix, 24, 0.7, 1.0, 5, DateTimeOffset.UtcNow)).ToList();
    }

    private static SubmitSurveyRequest Rtk(List<SurveyPointDto> points) => new(Guid.NewGuid(), "RtkReceiver", "Test receiver", "caster/MOUNT", 1.8, points, points[0]);

    private async Task<HttpClient> StaffAsync(string role, string tenant = DemoData.GreenfieldSlug)
    {
        var (client, auth) = await api.NewUserAsync("Staff " + role);
        var admin = (await api.PlatformAdminAsync()).InTenant(tenant);
        (await admin.PostAsJsonAsync("/api/tenant/members", new GrantRoleRequest(auth.User.Email, role))).EnsureSuccessStatusCode();
        return client.InTenant(tenant);
    }

    private static async Task<T> Read<T>(HttpResponseMessage res)
    {
        Assert.True(res.IsSuccessStatusCode, await res.Content.ReadAsStringAsync());
        return (await res.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<LandDto> AddLandAsync(HttpClient c) =>
        await Read<LandDto>(await c.PostAsJsonAsync("/api/tenant/land", new CreateLandRequest(Ref("LAND"), "Test land")));

    private static Task<HttpResponseMessage> Allot(HttpClient c, LandDto land, double quantity, string unit) =>
        c.PostAsJsonAsync($"/api/tenant/land/{land.Id}/allotments", new CreateAllotmentRequest(Ref("PLOT"), null, new LandSizeDto(quantity, unit)));

    private static async Task<SurveyDto> SubmitAsync(HttpClient c, LandDto land, SubmitSurveyRequest req) =>
        await Read<SurveyDto>(await c.PostAsJsonAsync($"/api/tenant/land/{land.Id}/surveys", req));

    private static Task<HttpResponseMessage> Sign(HttpClient c, SurveyDto s) =>
        c.PostAsJsonAsync($"/api/tenant/surveys/{s.Id}/sign", new SignSurveyRequest("Surv. Test Person", "SURV/TEST/1", true, null));

    [Fact]
    public async Task A_whole_land_and_its_allotments_are_measured_signed_and_balanced()
    {
        var officer = await StaffAsync("SurveyOfficer");
        var site = NewSite();
        var land = await AddLandAsync(officer);
        Assert.Equal(PlotSize.Standard().SquareMetres, land.PlotSquareMetres, 1e-6);

        var whole = await SubmitAsync(officer, land, Rtk(Rect(site, 0, 0, 200, 100)));
        Assert.Equal("TitleGrade", whole.Grade);
        Assert.Empty(whole.Shortfalls);
        Assert.InRange(whole.SquareMetres, 19_900, 20_100);
        Assert.Equal(4, whole.Sides.Count);
        Assert.Equal("31N", whole.UtmZone);
        Assert.Equal("Signed", (await Read<SurveyDto>(await Sign(officer, whole))).Status);

        var acre = await Read<LandDto>(await Allot(officer, land, 1, "Acre"));
        Assert.Equal(4046.8564224, acre.AllottedSquareMetres!.Value, 1e-6);
        var plot = await Read<LandDto>(await Allot(officer, land, 2, "Plot"));
        Assert.Equal(2 * PlotSize.Standard().SquareMetres, plot.AllottedSquareMetres!.Value, 1e-6);

        await Read<SurveyDto>(await Sign(officer, await SubmitAsync(officer, plot, Rtk(Rect(site, 0, 0, 36.576, 36.576)))));

        var detail = (await officer.GetFromJsonAsync<LandDetailDto>($"/api/tenant/land/{land.Id}"))!;
        Assert.Equal(2, detail.Allotments.Count);
        var measured = detail.Allotments.Single(a => a.Id == plot.Id).SurveyedSquareMetres!.Value;
        Assert.Equal(4046.8564224 + measured, detail.AllottedSquareMetres, 1e-6);
        Assert.Equal(detail.Land.SurveyedSquareMetres!.Value - detail.AllottedSquareMetres, detail.RemainingSquareMetres!.Value, 1e-6);
        Assert.Equal(HttpStatusCode.Conflict, (await Allot(officer, land, 2, "Hectare")).StatusCode);
    }

    [Fact]
    public async Task Phone_and_practice_surveys_are_kept_as_indicative_and_cannot_be_signed()
    {
        var officer = await StaffAsync("SurveyOfficer");
        var land = await AddLandAsync(officer);
        var site = NewSite();
        // Even with receiver-like numbers, the method alone rules these out.
        foreach (var method in new[] { "PhoneGps", "Practice" })
        {
            var s = await SubmitAsync(officer, land, Rtk(Rect(site, 0, 0, 40, 40)) with { Method = method });
            Assert.Equal("Indicative", s.Grade);
            Assert.Equal(HttpStatusCode.Conflict, (await Sign(officer, s)).StatusCode);
        }
    }

    [Fact]
    public async Task A_receiver_survey_that_misses_a_limit_is_not_title_grade()
    {
        var officer = await StaffAsync("SurveyOfficer");
        var land = await AddLandAsync(officer);
        var site = NewSite();
        var good = Rect(site, 0, 0, 40, 40);

        var noCheck = await SubmitAsync(officer, land, Rtk(good) with { ClosingCheck = null });
        Assert.Contains("not measured again", Assert.Single(noCheck.Shortfalls));

        var moved = await SubmitAsync(officer, land, Rtk(good) with { ClosingCheck = Rect(site, 0.2, 0, 40, 40)[0] });
        Assert.Contains("missed the first beacon", Assert.Single(moved.Shortfalls));
        Assert.Equal(0.2, moved.Misclosure!.Value, 0.005);

        var isFloat = await SubmitAsync(officer, land, Rtk([good[0], good[1] with { Fix = "RtkFloat" }, good[2], good[3]]));
        Assert.Equal("B2: not RTK fixed.", Assert.Single(isFloat.Shortfalls));

        var stale = await SubmitAsync(officer, land, Rtk([good[0], good[1], good[2] with { CorrectionAge = 45 }, good[3]]));
        Assert.StartsWith("B3: corrections", Assert.Single(stale.Shortfalls));
    }

    [Fact]
    public async Task The_same_ground_cannot_be_signed_to_two_allotments_or_outside_the_land()
    {
        var officer = await StaffAsync("SurveyOfficer");
        var site = NewSite();
        var land = await AddLandAsync(officer);
        await Read<SurveyDto>(await Sign(officer, await SubmitAsync(officer, land, Rtk(Rect(site, 0, 0, 200, 100)))));

        async Task<SurveyDto> Plot(double east, double width = 20) =>
            await SubmitAsync(officer, await Read<LandDto>(await Allot(officer, land, 1, "Plot")), Rtk(Rect(site, east, 0, width, 30)));

        await Read<SurveyDto>(await Sign(officer, await Plot(0)));

        // A shared fence measured 4 cm differently is normal; one metre is not.
        var beside = await Plot(19.96);
        Assert.Empty(beside.Conflicts);
        await Read<SurveyDto>(await Sign(officer, beside));

        var overlapping = await Plot(10, 5);
        Assert.StartsWith("Overlaps", Assert.Single(overlapping.Conflicts));
        Assert.Equal(HttpStatusCode.Conflict, (await Sign(officer, overlapping)).StatusCode);

        var outside = await Plot(190);
        Assert.StartsWith("Goes outside", Assert.Single(outside.Conflicts));
        Assert.Equal(HttpStatusCode.Conflict, (await Sign(officer, outside)).StatusCode);

        // Shrinking the whole land so that signed allotments fall outside is refused too.
        var smaller = await SubmitAsync(officer, land, Rtk(Rect(site, 25, 0, 150, 100)));
        Assert.Equal(2, smaller.Conflicts.Count);
        Assert.Equal(HttpStatusCode.Conflict, (await Sign(officer, smaller)).StatusCode);
    }

    [Fact]
    public async Task Sending_a_survey_twice_stores_it_once_and_resurveying_supersedes()
    {
        var officer = await StaffAsync("SurveyOfficer");
        var land = await AddLandAsync(officer);
        var site = NewSite();
        var req = Rtk(Rect(site, 0, 0, 50, 50));
        var first = await SubmitAsync(officer, land, req);
        Assert.Equal(first.Id, (await SubmitAsync(officer, land, req)).Id);
        await Read<SurveyDto>(await Sign(officer, first));

        var second = await SubmitAsync(officer, land, Rtk(Rect(site, 0, 0, 51, 50)));
        await Read<SurveyDto>(await Sign(officer, second));
        var detail = (await officer.GetFromJsonAsync<LandDetailDto>($"/api/tenant/land/{land.Id}"))!;
        Assert.Equal(second.Id, detail.Land.SignedSurveyId);
        Assert.Equal(["Signed", "Superseded"], detail.Surveys.Select(s => s.Status).Order());
        Assert.Equal(HttpStatusCode.Conflict, (await Sign(officer, second)).StatusCode);
    }

    [Fact]
    public async Task Only_a_survey_officer_signs_and_the_public_surveyor_role_sees_nothing()
    {
        var manager = await StaffAsync("EstateManager");
        var land = await AddLandAsync(manager);
        var s = await SubmitAsync(manager, land, Rtk(Rect(NewSite(), 0, 0, 40, 40)));
        Assert.Equal(HttpStatusCode.Forbidden, (await Sign(manager, s)).StatusCode);

        var (anyone, _) = await api.NewUserAsync();
        anyone.InTenant(DemoData.GreenfieldSlug);
        (await anyone.PostAsJsonAsync("/api/tenant/join", new JoinTenantRequest("Surveyor"))).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await anyone.GetAsync("/api/tenant/land")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Sign(anyone, s)).StatusCode);

        // Another ministry's officer can't reach it at all.
        var other = await StaffAsync("SurveyOfficer", DemoData.OyoSlug);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/tenant/surveys/{s.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Sign(other, s)).StatusCode);

        var officer = await StaffAsync("SurveyOfficer");
        var returned = await Read<SurveyDto>(await officer.PostAsJsonAsync($"/api/tenant/surveys/{s.Id}/return", new ReturnSurveyRequest("Beacon 2 is missing")));
        Assert.Equal(("Returned", "Beacon 2 is missing"), (returned.Status, returned.Remarks));
    }

    [Fact]
    public async Task Bad_boundaries_are_refused()
    {
        var officer = await StaffAsync("SurveyOfficer");
        var land = await AddLandAsync(officer);
        var p = Rect(NewSite(), 0, 0, 40, 40);
        async Task<HttpStatusCode> Send(List<SurveyPointDto> pts) =>
            (await officer.PostAsJsonAsync($"/api/tenant/land/{land.Id}/surveys", Rtk(pts))).StatusCode;

        Assert.Equal(HttpStatusCode.BadRequest, await Send([p[0], p[1]]));
        Assert.Equal(HttpStatusCode.BadRequest, await Send([p[0], p[2], p[1], p[3]])); // bow tie
        Assert.Equal(HttpStatusCode.BadRequest, await Send([p[0], p[1], p[2] with { Latitude = 12 }]));
        Assert.Equal(HttpStatusCode.BadRequest, await Send([p[0], p[1], p[2] with { Fix = "Perfect" }]));
    }

    [Fact]
    public async Task Each_estate_sets_its_own_plot_sizes_and_allots_from_them()
    {
        // A new estate starts with 60 ft by 120 ft and its own list.
        var (estate, auth) = await api.NewUserAsync("Estate Admin");
        var slug = $"estate-{Guid.NewGuid():N}"[..20];
        (await (await api.PlatformAdminAsync()).PostAsJsonAsync("/api/tenants", new CreateTenantRequest(slug, "Sizes Estate", "PrivateEstate",
            new BrandingDto("SIZES", null, "Sizes Ltd", "SE", "Test", "#123456"), DemoData.OyoSlug, auth.User.Email))).EnsureSuccessStatusCode();
        estate.InTenant(slug);
        var first = Assert.Single((await estate.GetFromJsonAsync<List<PlotSizeDto>>("/api/tenant/plot-sizes"))!);
        Assert.Equal(("60 × 120 ft", 60, 120, true), (first.Name, first.WidthFeet, first.DepthFeet, first.IsStandard));

        async Task<PlotSizeDto> Add(SavePlotSizeRequest req, string name) =>
            (await Read<List<PlotSizeDto>>(await estate.PostAsJsonAsync("/api/tenant/plot-sizes", req))).Single(p => p.Name == name);
        var half = await Add(new(null, 50, 100, null), "50 × 100 ft");
        Assert.Equal(464.5152, half.SquareMetres, 1e-9);
        var corner = await Add(new("Corner piece", null, null, 900), "Corner piece");

        var land = await AddLandAsync(estate);
        async Task<LandDto> AllotSize(Guid? size) => await Read<LandDto>(await estate.PostAsJsonAsync($"/api/tenant/land/{land.Id}/allotments",
            new CreateAllotmentRequest(Ref("PLOT"), null, new LandSizeDto(2, "Plot"), size)));
        var standard = await AllotSize(null);
        Assert.Equal(1337.803776, standard.AllottedSquareMetres!.Value, 1e-6);
        var chosen = await AllotSize(corner.Id);
        Assert.Equal(("Corner piece", 1800), (chosen.PlotSizeName, chosen.AllottedSquareMetres));

        // Changing sizes moves the whole land's "one plot" but not allotments already made.
        await Read<List<PlotSizeDto>>(await estate.PostAsync($"/api/tenant/plot-sizes/{half.Id}/standard", null));
        await Read<List<PlotSizeDto>>(await estate.PutAsJsonAsync($"/api/tenant/plot-sizes/{corner.Id}", new SavePlotSizeRequest("Corner piece", null, null, 1000)));
        await Read<List<PlotSizeDto>>(await estate.DeleteAsync($"/api/tenant/plot-sizes/{first.Id}"));
        var detail = (await estate.GetFromJsonAsync<LandDetailDto>($"/api/tenant/land/{land.Id}"))!;
        Assert.Equal(("50 × 100 ft", 464.5152), (detail.Land.PlotSizeName, Math.Round(detail.Land.PlotSquareMetres, 6)));
        Assert.Equal([1337.803776, 1800], detail.Allotments.Select(a => Math.Round(a.AllottedSquareMetres!.Value, 6)).Order());

        // The standard can't be removed, names can't repeat, and nonsense is refused.
        Assert.Equal(HttpStatusCode.Conflict, (await estate.DeleteAsync($"/api/tenant/plot-sizes/{half.Id}")).StatusCode);
        foreach (var bad in new SavePlotSizeRequest[] { new("corner PIECE", null, null, 500), new(null, 50, null, 500), new(null, null, null, null), new(null, null, null, 1), new(null, -60, -120, null) })
            Assert.Equal(HttpStatusCode.BadRequest, (await estate.PostAsJsonAsync("/api/tenant/plot-sizes", bad)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await estate.PostAsJsonAsync($"/api/tenant/land/{land.Id}/allotments",
            new CreateAllotmentRequest(Ref("PLOT"), null, new LandSizeDto(1, "Plot"), first.Id))).StatusCode);

        // Other estates are untouched, and can't reach these sizes; staff who are not administrators can only read them.
        var officer = await StaffAsync("SurveyOfficer");
        Assert.DoesNotContain((await officer.GetFromJsonAsync<List<PlotSizeDto>>("/api/tenant/plot-sizes"))!, p => p.Name == "Corner piece");
        Assert.Equal(HttpStatusCode.Forbidden, (await officer.PostAsJsonAsync("/api/tenant/plot-sizes", new SavePlotSizeRequest(null, 50, 100, null))).StatusCode);
        var otherAdmin = (await api.PlatformAdminAsync()).InTenant(DemoData.GreenfieldSlug);
        Assert.Equal(HttpStatusCode.NotFound, (await otherAdmin.DeleteAsync($"/api/tenant/plot-sizes/{corner.Id}")).StatusCode);
    }
}
