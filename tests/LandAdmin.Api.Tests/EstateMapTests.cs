using System.Net;
using System.Net.Http.Json;
using LandAdmin.Contracts;
using LandAdmin.Infrastructure.Seeding;

namespace LandAdmin.Api.Tests;

[Collection(ApiCollection.Name)]
public sealed class EstateMapTests(ApiFactory api)
{
    private static int _site;
    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.UtcNow);
    private static string Ref(string prefix) => $"{prefix}-{Guid.NewGuid():N}"[..14];
    private Task<HttpClient> StaffAsync(string role) => api.StaffAsync(role, DemoData.GreenfieldSlug);

    private sealed record Site(LandDto Land, double East, double North);

    /// <summary>A rectangle of land with an adopted paper plan, 6 km from the last.</summary>
    private static async Task<Site> AddLandAsync(HttpClient c, double width, double depth, string grid = "Wgs84Utm31")
    {
        var (e, n) = grid == "Local" ? (0d, 0d) : (650_000d, 1_000_000d + 6_000 * Interlocked.Increment(ref _site));
        var land = await (await c.PostAsJsonAsync("/api/tenant/land", new CreateLandRequest(Ref("LD"), "Test land"))).ReadAsync<LandDto>();
        await AdoptAsync(c, land, e, n, width, depth, grid);
        return new Site(land, e, n);
    }

    private static async Task AdoptAsync(HttpClient c, LandDto land, double e, double n, double width, double depth, string grid)
    {
        var file = await (await Uploads.SendAsync(c, Uploads.Png, "plan.png")).ReadAsync<StoredFileDto>();
        var plan = await (await c.PostAsJsonAsync($"/api/tenant/land/{land.Id}/plans", new ImportPlanRequest(file.Id, null))).ReadAsync<PlanDto>();
        var typed = new DigitizePlanRequest("Coordinates", grid, Corners: [new("P1", e, n), new("P2", e, n + depth), new("P3", e + width, n + depth), new("P4", e + width, n)]);

        // A preview works it out without keeping it.
        var preview = await (await c.PostAsJsonAsync($"/api/tenant/plans/{plan.Id}/boundary/preview", typed)).ReadAsync<PlanDto>();
        Assert.Equal(width * depth, preview.SquareMetres!.Value, 1e-3);
        Assert.Equal("Imported", (await c.GetFromJsonAsync<PlanDto>($"/api/tenant/plans/{plan.Id}"))!.Status);

        await (await c.PutAsJsonAsync($"/api/tenant/plans/{plan.Id}/boundary", typed)).ReadAsync<PlanDto>();
        await (await c.PostAsync($"/api/tenant/plans/{plan.Id}/adopt", null)).ReadAsync<PlanDto>();
    }

    private static async Task<EstateMapDto> MapAsync(HttpClient c, LandDto land) => (await c.GetFromJsonAsync<EstateMapDto>($"/api/tenant/land/{land.Id}/map"))!;

    private static async Task<SubscriberDto> SubscriberAsync(HttpClient c, string phone = "08031234567") =>
        await (await c.PostAsJsonAsync("/api/tenant/subscribers", new SaveSubscriberRequest("Individual", "Map Subscriber " + Ref("S"), phone))).ReadAsync<SubscriberDto>();

    [Theory]
    [InlineData("Wgs84Utm31")]
    [InlineData("Local")]
    public async Task Land_is_divided_into_plots_that_show_on_its_map(string grid)
    {
        var manager = await StaffAsync("EstateManager");
        var site = await AddLandAsync(manager, 300, 200, grid);
        var url = $"/api/tenant/land/{site.Land.Id}/divide";
        var plan = new DivideLandRequest(60, 120, 40);

        var preview = await (await manager.PostAsJsonAsync(url + "/preview", plan)).ReadAsync<DividedLandDto>();
        Assert.Equal(668.901888, preview.PlotSquareMetres, 1e-6);
        Assert.Equal(60_000, preview.PlotsSquareMetres + preview.RestSquareMetres, 1e-3);
        Assert.Empty((await MapAsync(manager, site.Land)).Parcels);

        var map = await (await manager.PostAsJsonAsync(url, plan)).ReadAsync<EstateMapDto>();
        Assert.Equal((grid, 4, preview.Plots.Count, 0), (map.Grid, map.Boundary.Count, map.Parcels.Count, map.Unplaced));
        Assert.Contains(map.Parcels, p => p.Label == "A1");
        var detail = (await manager.GetFromJsonAsync<LandDetailDto>($"/api/tenant/land/{site.Land.Id}"))!;
        Assert.Equal((map.Parcels.Count, $"{site.Land.Reference}-A-001"), (detail.Allotments.Count, detail.Allotments[0].Reference));

        // The rows are full, so dividing it again finds no room.
        Assert.Equal(HttpStatusCode.Conflict, (await manager.PostAsJsonAsync(url, plan)).StatusCode);

        var corners = (await manager.GetFromJsonAsync<LandCornersDto>($"/api/tenant/land/{map.Parcels[0].LandId}/corners"))!;
        Assert.Equal(("Layout", 4), (corners.Source, corners.Corners.Count));
        Assert.Equal(grid != "Local", corners.Corners[0].Latitude is not null);

        // A plot that isn't drawn anywhere is counted, not lost.
        await (await manager.PostAsJsonAsync($"/api/tenant/land/{site.Land.Id}/allotments", new CreateAllotmentRequest(Ref("LOOSE"), null, new LandSizeDto(1, "Plot")))).ReadAsync<LandDto>();
        Assert.Equal(1, (await MapAsync(manager, site.Land)).Unplaced);
    }

    [Fact]
    public async Task A_farm_is_cut_out_of_the_open_land_to_the_exact_acre()
    {
        var manager = await StaffAsync("EstateManager");
        var site = await AddLandAsync(manager, 1500, 1000); // about 370 acres
        var url = $"/api/tenant/land/{site.Land.Id}/cut";
        var preview = await (await manager.PostAsJsonAsync(url + "/preview", new CutLandRequest(new LandSizeDto(200, "Acre")))).ReadAsync<CutPreviewDto>();
        Assert.Equal(200 * 4046.8564224, preview.SquareMetres, 1);
        Assert.Equal(1_500_000, preview.OpenSquareMetres, 1);

        var farm = await (await manager.PostAsJsonAsync(url, new CutLandRequest(new LandSizeDto(200, "Acre"), Name: "Oil palm"))).ReadAsync<LandDto>();
        Assert.Equal((site.Land.Reference + "-F-001", "Farmland", "Available"), (farm.Reference, farm.Use, farm.Availability));
        Assert.Equal(HttpStatusCode.Conflict, (await manager.PostAsJsonAsync(url, new CutLandRequest(new LandSizeDto(200, "Acre")))).StatusCode);
        var second = await (await manager.PostAsJsonAsync(url, new CutLandRequest(new LandSizeDto(50, "Hectare")))).ReadAsync<LandDto>();
        Assert.EndsWith("-F-002", second.Reference);
        Assert.Equal(["F1", "F2"], (await MapAsync(manager, site.Land)).Parcels.Select(p => p.Label));

        // Plots go around the farms, never over them.
        var divided = await (await manager.PostAsJsonAsync($"/api/tenant/land/{site.Land.Id}/divide/preview", new DivideLandRequest(100, 200, 40))).ReadAsync<DividedLandDto>();
        var farthest = (await MapAsync(manager, site.Land)).Parcels.Single(p => p.LandId == second.Id).Corners.Max(c => c.East);
        Assert.All(divided.Plots, p => Assert.True(p.Corners.Min(c => c.East) >= farthest - 0.1));
    }

    [Fact]
    public async Task Land_without_a_boundary_cannot_be_drawn_on_and_a_new_plan_must_hold_the_layout()
    {
        var manager = await StaffAsync("EstateManager");
        var bare = await (await manager.PostAsJsonAsync("/api/tenant/land", new CreateLandRequest(Ref("BARE"), null))).ReadAsync<LandDto>();
        Assert.Null((await MapAsync(manager, bare)).Grid);
        Assert.Equal(HttpStatusCode.Conflict, (await manager.PostAsJsonAsync($"/api/tenant/land/{bare.Id}/divide", new DivideLandRequest(60, 120, 40))).StatusCode);

        var site = await AddLandAsync(manager, 300, 200);
        foreach (var bad in new DivideLandRequest[] { new(0, 120, 40), new(60, 120, -1), new(60, 120, 40, "Castle") })
            Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostAsJsonAsync($"/api/tenant/land/{site.Land.Id}/divide", bad)).StatusCode);
        await (await manager.PostAsJsonAsync($"/api/tenant/land/{site.Land.Id}/divide", new DivideLandRequest(60, 120, 40))).ReadAsync<EstateMapDto>();

        var file = await (await Uploads.SendAsync(manager, Uploads.Png, "plan.png")).ReadAsync<StoredFileDto>();
        var plan = await (await manager.PostAsJsonAsync($"/api/tenant/land/{site.Land.Id}/plans", new ImportPlanRequest(file.Id, null))).ReadAsync<PlanDto>();
        var (e, n) = (site.East, site.North);
        var small = await (await manager.PutAsJsonAsync($"/api/tenant/plans/{plan.Id}/boundary", new DigitizePlanRequest("Coordinates", "Wgs84Utm31",
            Corners: [new("1", e, n), new("2", e, n + 200), new("3", e + 150, n + 200), new("4", e + 150, n)]))).ReadAsync<PlanDto>();
        Assert.InRange(small.Conflicts.Count, 1, 6);
        Assert.Contains("outside", small.Conflicts[0]);

        var records = (await manager.GetFromJsonAsync<List<SurveyRecordDto>>("/api/tenant/survey-records?take=200"))!;
        Assert.Contains(records, r => r.Id == plan.Id && r is { Kind: "Plan", Status: "Digitized" });
    }

    [Fact]
    public async Task Late_payments_show_on_the_plot_but_not_to_survey_staff()
    {
        var manager = await StaffAsync("EstateManager");
        var site = await AddLandAsync(manager, 300, 200);
        var map = await (await manager.PostAsJsonAsync($"/api/tenant/land/{site.Land.Id}/divide", new DivideLandRequest(60, 120, 40))).ReadAsync<EstateMapDto>();
        var subscriber = await SubscriberAsync(manager);
        var plot = map.Parcels.Single(p => p.Label == "A1").LandId;
        CreateAllocationRequest Terms(int months, decimal? first) => new(subscriber.Id, [new(plot, 3_000_000)], Today.AddMonths(-2).AddDays(-2), Months: months, FirstPayment: first);
        foreach (var bad in new[] { Terms(6, null), Terms(6, 3_000_000), Terms(-1, 5), Terms(500, 5) })
            Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostAsJsonAsync("/api/tenant/allocations", bad)).StatusCode);

        var a = await (await manager.PostAsJsonAsync("/api/tenant/allocations", Terms(10, 1_000_000))).ReadAsync<AllocationDto>();
        Assert.Equal((10, 1_000_000m, 200_000m, "Overdue", 1_400_000m), (a.Months, a.FirstPayment, a.MonthlyPayment, a.Standing, a.Overdue));
        await (await manager.PostAsJsonAsync($"/api/tenant/allocations/{a.Id}/payments",
            new RecordPaymentRequest(Guid.NewGuid(), 1_250_000, Today.AddDays(-1), "Pos", Ref("POS"), new PayerDto("Payer")))).ReadAsync<PaymentDto>();
        a = (await manager.GetFromJsonAsync<AllocationDetailDto>($"/api/tenant/allocations/{a.Id}"))!.Allocation;
        Assert.Equal((150_000m, Today.AddMonths(-2).AddDays(-2).AddMonths(2), 150_000m), (a.Overdue, a.NextDueOn!.Value, a.NextDueAmount!.Value));

        var summary = (await manager.GetFromJsonAsync<SalesSummaryDto>($"/api/tenant/sales/summary?landId={site.Land.Id}"))!;
        Assert.Equal((1, 1, 3_000_000m, 1_250_000m, 150_000m), (summary.Subscribers, summary.ReservedParcels, summary.Price, summary.Paid, summary.Overdue));
        Assert.Equal(a.Id, Assert.Single(summary.MostOverdue).Id);

        async Task<LandDto> SeenBy(HttpClient c) => (await c.GetFromJsonAsync<LandDetailDto>($"/api/tenant/land/{plot}"))!.Land;
        Assert.Equal("Overdue", (await SeenBy(manager)).Standing);
        var officer = await SeenBy(await StaffAsync("SurveyOfficer"));
        Assert.Equal((null, "Reserved"), (officer.Standing, officer.Availability));

        // Everything is found by the plot, in full or as written on the map.
        var full = site.Land.Reference + "-A-001";
        Assert.Equal(subscriber.Id, Assert.Single((await manager.GetFromJsonAsync<List<SubscriberDto>>($"/api/tenant/subscribers?search={full}"))!).Id);
        Assert.Contains((await manager.GetFromJsonAsync<List<SubscriberDto>>("/api/tenant/subscribers?search=A1&take=200"))!, s => s.Id == subscriber.Id);
        var payment = Assert.Single((await manager.GetFromJsonAsync<List<PaymentDto>>($"/api/tenant/payments?search={full}&method=Pos"))!);
        Assert.Equal(payment.Id, (await manager.GetFromJsonAsync<PaymentDto>($"/api/tenant/payments/{payment.Id}"))!.Id);
        Assert.Empty((await manager.GetFromJsonAsync<List<PaymentDto>>($"/api/tenant/payments?search={full}&method=Cash"))!);
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.GetAsync("/api/tenant/payments?method=Barter")).StatusCode);
    }

    [Fact]
    public async Task A_subscriber_sees_their_own_land_once_their_phone_is_confirmed()
    {
        var manager = await StaffAsync("EstateManager");
        var site = await AddLandAsync(manager, 300, 200);
        var map = await (await manager.PostAsJsonAsync($"/api/tenant/land/{site.Land.Id}/divide", new DivideLandRequest(60, 120, 40))).ReadAsync<EstateMapDto>();
        var (owner, auth) = await api.NewUserAsync("Plot Owner");
        var subscriber = await SubscriberAsync(manager, auth.User.PhoneNumber!);
        var a = await (await manager.PostAsJsonAsync("/api/tenant/allocations", new CreateAllocationRequest(subscriber.Id, [new(map.Parcels[0].LandId, 100)]))).ReadAsync<AllocationDto>();
        await (await manager.PostAsJsonAsync($"/api/tenant/allocations/{a.Id}/payments",
            new RecordPaymentRequest(Guid.NewGuid(), 40, Today.AddDays(-1), "Cash", null, new PayerDto("Aunt"), Note: "staff only"))).ReadAsync<PaymentDto>();

        // Typing someone's number at registration proves nothing.
        Assert.Empty((await owner.GetFromJsonAsync<List<TenantDto>>("/api/me/estates"))!);
        owner.InTenant(DemoData.GreenfieldSlug);
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.GetAsync("/api/tenant/my-land")).StatusCode);

        (await owner.PostAsJsonAsync("/api/auth/phone/verify", new VerifyPhoneRequest(api.Sms.LastCodeFor(auth.User.PhoneNumber!)))).EnsureSuccessStatusCode();
        Assert.Equal(DemoData.GreenfieldSlug, Assert.Single((await owner.GetFromJsonAsync<List<TenantDto>>("/api/me/estates"))!).Slug);
        var response = await owner.GetAsync("/api/tenant/my-land");
        Assert.DoesNotContain("staff only", await response.Content.ReadAsStringAsync());
        var mine = Assert.Single((await response.ReadAsync<MyLandDto>()).Allocations);
        Assert.Equal((a.Id, 40m, 60m, 40m), (mine.Allocation.Id, mine.Allocation.Paid, mine.Allocation.Balance, Assert.Single(mine.Payments).Amount));
        Assert.Equal(map.Parcels.Count, mine.Map.Parcels.Count);

        // Being a subscriber opens nothing else, and other estates don't know them.
        foreach (var path in new[] { "land", "payments", "subscribers", $"land/{site.Land.Id}/map" })
            Assert.Equal(HttpStatusCode.Forbidden, (await owner.GetAsync("/api/tenant/" + path)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.InTenant(DemoData.DemoStateSlug).GetAsync("/api/tenant/my-land")).StatusCode);
    }
}
