using System.Net;
using System.Net.Http.Json;
using LandAdmin.Contracts;
using LandAdmin.Domain.Land;

namespace LandAdmin.Api.Tests;

[Collection(ApiCollection.Name)]
public sealed class PaperPlanTests(ApiFactory api)
{
    private static int _site;
    private static string Ref(string prefix) => $"{prefix}-{Guid.NewGuid():N}"[..16];
    private Task<HttpClient> StaffAsync(string role) => api.StaffAsync(role);

    /// <summary>Each test works on its own ground, 3 km from the last.</summary>
    private static double NewNorthing() => 1_000_000 + 3_000 * Interlocked.Increment(ref _site);

    private static async Task<LandDto> AddLandAsync(HttpClient c) =>
        await (await c.PostAsJsonAsync("/api/land", new CreateLandRequest(Ref("LAND"), null))).ReadAsync<LandDto>();

    private static async Task<LandDto> AddPlotAsync(HttpClient c, LandDto land) =>
        await (await c.PostAsJsonAsync($"/api/land/{land.Id}/allotments", new CreateAllotmentRequest(Ref("PLOT"), null, new LandSizeDto(1, "Plot")))).ReadAsync<LandDto>();

    private static async Task<PlanDto> ImportAsync(HttpClient c, LandDto land, PlanTitleDto? title = null)
    {
        var file = await (await Uploads.SendAsync(c, Uploads.Png, "plan.png")).ReadAsync<StoredFileDto>();
        return await (await c.PostAsJsonAsync($"/api/land/{land.Id}/plans", new ImportPlanRequest(file.Id, title))).ReadAsync<PlanDto>();
    }

    private static DigitizePlanRequest Rect(double east, double north, double width, double depth, string grid = "Wgs84Utm31") => new("Coordinates", grid,
        Corners: [new("P1", east, north), new("P2", east, north + depth), new("P3", east + width, north + depth), new("P4", east + width, north)]);

    private static Task<HttpResponseMessage> Digitize(HttpClient c, PlanDto p, DigitizePlanRequest req) => c.PutAsJsonAsync($"/api/plans/{p.Id}/boundary", req);
    private static Task<HttpResponseMessage> Adopt(HttpClient c, PlanDto p) => c.PostAsync($"/api/plans/{p.Id}/adopt", null);

    private static async Task<PlanDto> AdoptedAsync(HttpClient c, LandDto land, DigitizePlanRequest req)
    {
        var plan = await ImportAsync(c, land);
        await (await Digitize(c, plan, req)).ReadAsync<PlanDto>();
        return await (await Adopt(c, plan)).ReadAsync<PlanDto>();
    }

    [Fact]
    public async Task A_paper_plan_is_imported_corrected_and_adopted()
    {
        var manager = await StaffAsync("EstateManager");
        var land = await AddLandAsync(manager);
        var plan = await ImportAsync(manager, land, new PlanTitleDto("TEST/123/1998", "Surv. Test", new DateOnly(1998, 5, 1), new LandSizeDto(1, "Hectare")));
        Assert.Equal(("Imported", 10_000d, "plan.png"), (plan.Status, plan.StatedSquareMetres, plan.File.Name));
        Assert.Equal(HttpStatusCode.Conflict, (await Adopt(manager, plan)).StatusCode);

        // The third side was misread as 125 m: it is reported, and it can't be adopted.
        DigitizePlanRequest Typed(double third) => new("BearingsAndDistances", "MinnaUtm31", Traverse: new PlanTraverseDto(600_000, 800_000,
            [new("SC/A 1", "0°00'", 100), new("SC/A 2", "90°00'", 100), new("SC/A 3", "180°00'", third), new("SC/A 4", "270°00'", 100)]));
        var wrong = await (await Digitize(manager, plan, Typed(125))).ReadAsync<PlanDto>();
        Assert.Equal(25, wrong.Misclosure!.Value, 1e-6);
        Assert.NotNull(wrong.Blocker);
        Assert.Contains(wrong.Warnings, w => w.Contains("SC/A 3 to SC/A 4"));
        Assert.Equal(HttpStatusCode.Conflict, (await Adopt(manager, plan)).StatusCode);

        var right = await (await Digitize(manager, plan, Typed(100))).ReadAsync<PlanDto>();
        Assert.Equal(("Digitized", 4), (right.Status, right.Corners.Count));
        Assert.Equal(10_000, right.SquareMetres!.Value, 1e-6);
        Assert.Empty(right.Warnings);
        Assert.Equal("180°00'", right.Entry!.Traverse!.Legs[2].Bearing); // kept as typed
        Assert.Null(right.Corners[0].Latitude); // Minna is never placed on the map
        Assert.Equal((100, 90), (Math.Round(right.Sides[1].Metres, 6), Math.Round(right.Sides[1].Bearing, 6)));

        var adopted = await (await Adopt(manager, plan)).ReadAsync<PlanDto>();
        Assert.Equal(("Adopted", "Staff EstateManager"), (adopted.Status, adopted.AdoptedByName));
        var detail = (await manager.GetFromJsonAsync<LandDetailDto>($"/api/land/{land.Id}"))!;
        Assert.Equal((plan.Id, "Adopted"), (detail.Land.AdoptedPlanId!.Value, Assert.Single(detail.Plans).Status));
        Assert.Equal(10_000, detail.RemainingSquareMetres!.Value, 1e-6);

        // Adopted plans are locked until reopened.
        Assert.Equal(HttpStatusCode.Conflict, (await Digitize(manager, plan, Typed(100))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await manager.DeleteAsync($"/api/plans/{plan.Id}")).StatusCode);
        Assert.Equal("Digitized", (await (await manager.PostAsync($"/api/plans/{plan.Id}/reopen", null)).ReadAsync<PlanDto>()).Status);
        Assert.Null((await manager.GetFromJsonAsync<LandDetailDto>($"/api/land/{land.Id}"))!.Land.PlanSquareMetres);
        Assert.Equal(Uploads.Png, await manager.GetByteArrayAsync($"/api/plans/{plan.Id}/file"));
        Assert.Equal(HttpStatusCode.NoContent, (await manager.DeleteAsync($"/api/plans/{plan.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await manager.GetAsync($"/api/plans/{plan.Id}")).StatusCode);
    }

    [Fact]
    public async Task Plans_are_compared_with_the_plans_and_surveys_around_them()
    {
        var officer = await StaffAsync("SurveyOfficer");
        var land = await AddLandAsync(officer);
        var north = NewNorthing();
        await AdoptedAsync(officer, land, Rect(600_000, north, 200, 100));

        // The first plot has a signed survey, measured by GPS; the second is from paper.
        var surveyed = await AddPlotAsync(officer, land);
        var points = Rect(600_000, north, 20, 40).Corners!.Select((c, i) =>
        {
            var at = Utm.Unproject(new UtmPoint(31, true, c.Easting, c.Northing));
            return new SurveyPointDto($"B{i + 1}", at.Latitude, at.Longitude, null, 0.01, "RtkFixed", 20, 0.8, 1, 5, DateTimeOffset.UtcNow);
        }).ToList();
        var survey = await (await officer.PostAsJsonAsync($"/api/land/{surveyed.Id}/surveys",
            new SubmitSurveyRequest(Guid.NewGuid(), "RtkReceiver", null, null, null, points, points[0]))).ReadAsync<SurveyDto>();
        await (await officer.PostAsJsonAsync($"/api/surveys/{survey.Id}/sign", new SignSurveyRequest("Surv. Test", "T/1", true, null))).ReadAsync<SurveyDto>();
        var beside = await AdoptedAsync(officer, await AddPlotAsync(officer, land), Rect(600_019.8, north, 20, 40)); // 20 cm over is within what paper can show
        Assert.InRange(beside.Corners[0].Latitude!.Value, 9, 14);

        var plan = await ImportAsync(officer, await AddPlotAsync(officer, land));
        var clash = await (await Digitize(officer, plan, Rect(600_010, north, 25, 40))).ReadAsync<PlanDto>();
        Assert.Equal(2, clash.Conflicts.Count);
        Assert.All(clash.Conflicts, c => Assert.StartsWith("Overlaps", c));
        Assert.Equal(HttpStatusCode.Conflict, (await Adopt(officer, plan)).StatusCode);

        var outside = await (await Digitize(officer, plan, Rect(600_190, north, 20, 40))).ReadAsync<PlanDto>();
        Assert.StartsWith("Goes outside", Assert.Single(outside.Conflicts));

        // A plan on another grid can't be compared, so it raises nothing.
        Assert.Empty((await (await Digitize(officer, plan, Rect(600_010, north, 25, 40, "MinnaUtm31"))).ReadAsync<PlanDto>()).Conflicts);

        // Replacing the land's plan with one that leaves plots outside is refused.
        var smaller = await ImportAsync(officer, land);
        Assert.Equal(2, (await (await Digitize(officer, smaller, Rect(600_050, north, 100, 100))).ReadAsync<PlanDto>()).Conflicts.Count);
        await (await Digitize(officer, smaller, Rect(600_000, north, 210, 100))).ReadAsync<PlanDto>();
        await (await Adopt(officer, smaller)).ReadAsync<PlanDto>();
        var detail = (await officer.GetFromJsonAsync<LandDetailDto>($"/api/land/{land.Id}"))!;
        Assert.Equal(["Adopted", "Digitized"], detail.Plans.Select(p => p.Status).Order());
        Assert.Equal(21_000, detail.Land.PlanSquareMetres!.Value, 1e-6);
    }

    [Fact]
    public async Task A_mapping_officer_digitises_a_plan_but_does_not_adopt_it()
    {
        var manager = await StaffAsync("EstateManager");
        var land = await AddLandAsync(manager);
        var plan = await ImportAsync(manager, land);
        var gis = await StaffAsync("GisOfficer");
        await (await Digitize(gis, plan, Rect(600_000, NewNorthing(), 10, 10))).ReadAsync<PlanDto>();
        Assert.Equal(HttpStatusCode.Forbidden, (await Adopt(gis, plan)).StatusCode);
    }
}
