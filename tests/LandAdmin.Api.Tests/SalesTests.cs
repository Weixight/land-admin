using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using LandAdmin.Contracts;
using LandAdmin.Infrastructure.Seeding;

namespace LandAdmin.Api.Tests;

[Collection(ApiCollection.Name)]
public sealed class SalesTests(ApiFactory api)
{
    private static readonly DateOnly Yesterday = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1));
    private static string Ref(string prefix) => $"{prefix}-{Guid.NewGuid():N}"[..16];

    private Task<HttpClient> StaffAsync(string role, string tenant = DemoData.GreenfieldSlug) => api.StaffAsync(role, tenant);

    private static async Task<LandDto> AddLandAsync(HttpClient c, LandSizeDto? stated = null) =>
        await (await c.PostAsJsonAsync("/api/tenant/land", new CreateLandRequest(Ref("LAND"), "Test land", stated))).ReadAsync<LandDto>();

    private static async Task<SubscriberDto> AddSubscriberAsync(HttpClient c) =>
        await (await c.PostAsJsonAsync("/api/tenant/subscribers", new SaveSubscriberRequest("Individual", "Test Subscriber " + Ref("S"), "08031234567", "s@test.local", "1 Test Road"))).ReadAsync<SubscriberDto>();

    private static Task<HttpResponseMessage> SetOut(HttpClient c, LandDto land, SetOutLayoutRequest req) => c.PostAsJsonAsync($"/api/tenant/land/{land.Id}/layout", req);

    private static Task<HttpResponseMessage> Reserve(HttpClient c, SubscriberDto s, params (LandDto Land, decimal Price)[] parcels) =>
        c.PostAsJsonAsync("/api/tenant/allocations", new CreateAllocationRequest(s.Id, parcels.Select(p => new ParcelPriceDto(p.Land.Id, p.Price)).ToList(), Yesterday));

    private static RecordPaymentRequest Transfer(decimal amount, string? reference) =>
        new(Guid.NewGuid(), amount, Yesterday, "BankTransfer", reference, new PayerDto("Test Payer", "08039876543", "p@test.local", "Spouse", "Test Bank", "T PAYER"), "Estate account 1");

    private static Task<HttpResponseMessage> Pay(HttpClient c, AllocationDto a, RecordPaymentRequest p) => c.PostAsJsonAsync($"/api/tenant/allocations/{a.Id}/payments", p);

    private static async Task<AllocationDetailDto> Get(HttpClient c, AllocationDto a) => (await c.GetFromJsonAsync<AllocationDetailDto>($"/api/tenant/allocations/{a.Id}"))!;

    [Fact]
    public async Task Plots_are_set_out_reserved_paid_for_and_allotted()
    {
        var manager = await StaffAsync("EstateManager");
        var land = await AddLandAsync(manager, new LandSizeDto(10, "Acre"));
        var plots = await (await SetOut(manager, land, new("A", 1, 40, new LandSizeDto(1, "Plot"), Use: "Residential"))).ReadAsync<List<LandDto>>();
        Assert.Equal(40, plots.Count);
        Assert.Equal(($"{land.Reference}-A-001", "A", "Residential", "Available"), (plots[0].Reference, plots[0].Block, plots[0].Use, plots[0].Availability));

        // The stated 10 acres is the limit until the land has a boundary, and numbers can't repeat.
        Assert.Equal(HttpStatusCode.Conflict, (await SetOut(manager, land, new("B", 1, 30, new LandSizeDto(1, "Plot")))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await SetOut(manager, land, new("A", 40, 2, new LandSizeDto(1, "Plot")))).StatusCode);
        var detail = (await manager.GetFromJsonAsync<LandDetailDto>($"/api/tenant/land/{land.Id}"))!;
        Assert.Equal(10 * 4046.8564224 - 40 * 668.901888, detail.RemainingSquareMetres!.Value, 1e-6);

        var before = (await manager.GetFromJsonAsync<SalesSummaryDto>("/api/tenant/sales/summary"))!;
        var subscriber = await AddSubscriberAsync(manager);
        Assert.Equal("+2348031234567", subscriber.Phone);
        var a = await (await Reserve(manager, subscriber, (plots[0], 2_500_000), (plots[1], 2_500_000.50m))).ReadAsync<AllocationDto>();
        Assert.Equal(("Reserved", 5_000_000.50m, 5_000_000.50m, 2), (a.Status, a.Price, a.Balance, a.Parcels.Count));
        Assert.Equal(land.Reference, a.Parcels[0].EstateReference);

        var payment = Transfer(3_000_000, Ref("TRF"));
        var stored = await (await Pay(manager, a, payment)).ReadAsync<PaymentDto>();
        Assert.Equal(new PayerDto("Test Payer", "+2348039876543", "p@test.local", "Spouse", "Test Bank", "T PAYER"), stored.Payer);
        Assert.Equal([plots[0].Reference, plots[1].Reference], stored.LandReferences);
        Assert.Equal(stored.Id, (await (await Pay(manager, a, payment)).ReadAsync<PaymentDto>()).Id); // sent twice, stored once

        Assert.Equal(HttpStatusCode.Conflict, (await manager.PostAsJsonAsync($"/api/tenant/allocations/{a.Id}/allot", new ConfirmAllocationRequest())).StatusCode);
        await (await Pay(manager, a, Transfer(2_000_000.50m, Ref("TRF")))).ReadAsync<PaymentDto>();
        var allotted = await (await manager.PostAsJsonAsync($"/api/tenant/allocations/{a.Id}/allot", new ConfirmAllocationRequest())).ReadAsync<AllocationDto>();
        Assert.Equal(("Allotted", 0m), (allotted.Status, allotted.Balance));

        detail = (await manager.GetFromJsonAsync<LandDetailDto>($"/api/tenant/land/{land.Id}"))!;
        Assert.Equal(("Allotted", subscriber.Name), (detail.Allotments[0].Availability, detail.Allotments[0].SubscriberName));
        var person = (await manager.GetFromJsonAsync<SubscriberDetailDto>($"/api/tenant/subscribers/{subscriber.Id}"))!;
        Assert.Equal((2, 5_000_000.50m, 0m), (person.Subscriber.ParcelCount, person.Subscriber.Paid, person.Subscriber.Balance));
        Assert.Single(person.Allocations);
        var after = (await manager.GetFromJsonAsync<SalesSummaryDto>("/api/tenant/sales/summary"))!;
        Assert.Equal((2, -2, 5_000_000.50m, 0m), (after.AllottedParcels - before.AllottedParcels, after.AvailableParcels - before.AvailableParcels, after.Paid - before.Paid, after.Balance - before.Balance));

        var found = (await manager.GetFromJsonAsync<List<PaymentDto>>($"/api/tenant/payments?search={payment.Reference}&from={Yesterday:yyyy-MM-dd}&to={Yesterday:yyyy-MM-dd}"))!;
        Assert.Equal(stored.Id, Assert.Single(found).Id);
        Assert.Equal(subscriber.Id, Assert.Single((await manager.GetFromJsonAsync<List<SubscriberDto>>($"/api/tenant/subscribers?search={subscriber.Name}"))!).Id);
    }

    [Fact]
    public async Task A_farm_of_hundreds_of_acres_goes_to_one_subscriber()
    {
        var manager = await StaffAsync("EstateManager");
        var land = await AddLandAsync(manager, new LandSizeDto(400, "Hectare"));
        var farm = await (await manager.PostAsJsonAsync($"/api/tenant/land/{land.Id}/allotments",
            new CreateAllotmentRequest(Ref("FARM"), "Oil palm", new LandSizeDto(500, "Acre"), Use: "Farmland"))).ReadAsync<LandDto>();
        Assert.Equal(("Farmland", 500 * 4046.8564224), (farm.Use, farm.AllottedSquareMetres));
        var a = await (await Reserve(manager, await AddSubscriberAsync(manager), (farm, 750_000_000))).ReadAsync<AllocationDto>();
        Assert.Equal(new LandSizeDto(500, "Acre"), Assert.Single(a.Parcels).Size);
        var early = await (await manager.PostAsJsonAsync($"/api/tenant/allocations/{a.Id}/allot", new ConfirmAllocationRequest(true, "Pays yearly"))).ReadAsync<AllocationDto>();
        Assert.Equal(("Allotted", 750_000_000m, "Pays yearly"), (early.Status, early.Balance, early.Remarks));
    }

    [Fact]
    public async Task Land_is_never_given_out_twice()
    {
        var manager = await StaffAsync("EstateManager");
        var land = await AddLandAsync(manager);
        var plots = await (await SetOut(manager, land, new("A", 1, 3, new LandSizeDto(1, "Plot")))).ReadAsync<List<LandDto>>();
        var road = (await (await SetOut(manager, land, new("Road", 1, 1, new LandSizeDto(900, "SquareMetre"), Use: "Reserved"))).ReadAsync<List<LandDto>>())[0];
        Assert.Equal("Kept", road.Availability);
        var (one, two) = (await AddSubscriberAsync(manager), await AddSubscriberAsync(manager));

        // Many people reserving the same plot at once: exactly one gets it.
        var tries = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => Reserve(manager, i % 2 == 0 ? one : two, (plots[0], 1_000_000))));
        var won = await Assert.Single(tries, r => r.StatusCode == HttpStatusCode.Created).ReadAsync<AllocationDto>();
        Assert.All(tries.Where(r => r.StatusCode != HttpStatusCode.Created), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));

        // One taken plot refuses the whole request, and the other plot stays free.
        Assert.Equal(HttpStatusCode.Conflict, (await Reserve(manager, two, (plots[1], 1), (plots[0], 1))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Reserve(manager, two, (road, 1))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Reserve(manager, two, (land, 1))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Reserve(manager, two, (plots[1], 1), (plots[1], 1))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Reserve(manager, two, (plots[1], -1))).StatusCode);

        // Cancelling needs a reason, frees the plot and keeps the history.
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostAsJsonAsync($"/api/tenant/allocations/{won.Id}/cancel", new CancelAllocationRequest(" "))).StatusCode);
        var cancelled = await (await manager.PostAsJsonAsync($"/api/tenant/allocations/{won.Id}/cancel", new CancelAllocationRequest("Changed their mind"))).ReadAsync<AllocationDto>();
        Assert.Equal(("Cancelled", plots[0].Reference), (cancelled.Status, Assert.Single(cancelled.Parcels).Reference));
        Assert.Equal(HttpStatusCode.Conflict, (await Pay(manager, won, Transfer(5, Ref("TRF")))).StatusCode);
        await (await Reserve(manager, two, (plots[0], 1_200_000))).ReadAsync<AllocationDto>();

        // A piece set out by mistake can go; one with a history can't.
        Assert.Equal(HttpStatusCode.NoContent, (await manager.DeleteAsync($"/api/tenant/land/{plots[2].Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await manager.DeleteAsync($"/api/tenant/land/{plots[0].Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await manager.DeleteAsync($"/api/tenant/land/{land.Id}")).StatusCode);
    }

    [Fact]
    public async Task Payments_are_checked_kept_and_voided_with_a_reason()
    {
        var manager = await StaffAsync("EstateManager");
        var land = await AddLandAsync(manager);
        var plots = await (await SetOut(manager, land, new("A", 1, 2, new LandSizeDto(1, "Plot")))).ReadAsync<List<LandDto>>();
        var subscriber = await AddSubscriberAsync(manager);
        var a = await (await Reserve(manager, subscriber, (plots[0], 1_000_000))).ReadAsync<AllocationDto>();
        var b = await (await Reserve(manager, subscriber, (plots[1], 1_000_000))).ReadAsync<AllocationDto>();

        foreach (var bad in new[] { Transfer(0, "X"), Transfer(-5, "X"), Transfer(1.005m, "X"), Transfer(100, null), Transfer(100, "X") with { Method = "Bitcoin" },
            Transfer(100, "X") with { PaidOn = Yesterday.AddDays(5) }, Transfer(100, "X") with { Payer = new PayerDto("") }, Transfer(100, "X") with { EvidenceFileId = Guid.NewGuid() } })
            Assert.Equal(HttpStatusCode.BadRequest, (await Pay(manager, a, bad)).StatusCode);

        // One transfer for two plots is possible, but only on purpose.
        var reference = Ref("TRF");
        var first = await (await Pay(manager, a, Transfer(600_000, reference))).ReadAsync<PaymentDto>();
        Assert.Equal(HttpStatusCode.Conflict, (await Pay(manager, b, Transfer(600_000, reference))).StatusCode);
        await (await Pay(manager, b, Transfer(600_000, reference) with { AllowRepeatedReference = true })).ReadAsync<PaymentDto>();
        Assert.Equal(HttpStatusCode.Conflict, (await Pay(manager, a, Transfer(400_001, Ref("TRF")))).StatusCode);
        await (await Pay(manager, a, Transfer(1, null) with { Method = "Cash" })).ReadAsync<PaymentDto>();

        // Several people recording the balance at once can't overpay it.
        var tries = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Pay(manager, b, Transfer(400_000, Ref("TRF")))));
        Assert.Single(tries, r => r.IsSuccessStatusCode);

        // A manager records; the owner or administrator voids.
        var voiding = new VoidPaymentRequest("Transfer bounced");
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.PostAsJsonAsync($"/api/tenant/payments/{first.Id}/void", voiding)).StatusCode);
        var owner = await StaffAsync("Approver");
        var voided = await (await owner.PostAsJsonAsync($"/api/tenant/payments/{first.Id}/void", voiding)).ReadAsync<PaymentDto>();
        Assert.Equal(("Transfer bounced", "Staff Approver"), (voided.VoidReason, voided.VoidedByName));
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsJsonAsync($"/api/tenant/payments/{first.Id}/void", voiding)).StatusCode);
        var detail = await Get(manager, a);
        Assert.Equal((1m, 2), (detail.Allocation.Paid, detail.Payments.Count));
        await (await Pay(manager, a, Transfer(1_000_000, Ref("TRF")) with { AllowOverpayment = true })).ReadAsync<PaymentDto>();
        Assert.Equal(-1m, (await Get(manager, a)).Allocation.Balance);
    }

    [Fact]
    public async Task Evidence_is_kept_with_its_payment_and_only_real_scans_are_taken()
    {
        var manager = await StaffAsync("EstateManager");
        var plot = (await (await SetOut(manager, await AddLandAsync(manager), new("A", 1, 1, new LandSizeDto(1, "Plot")))).ReadAsync<List<LandDto>>())[0];
        var a = await (await Reserve(manager, await AddSubscriberAsync(manager), (plot, 1_000))).ReadAsync<AllocationDto>();

        Assert.Equal(HttpStatusCode.BadRequest, (await Uploads.SendAsync(manager, "<script>alert(1)</script>"u8.ToArray(), "teller.png")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Uploads.SendAsync(manager, [], "teller.png")).StatusCode);
        var file = await (await Uploads.SendAsync(manager, Uploads.Png, "../teller.png")).ReadAsync<StoredFileDto>();
        Assert.Equal(("teller.png", "image/png"), (file.Name, file.ContentType));

        // Someone else's upload can't be attached.
        var other = await StaffAsync("EstateManager");
        Assert.Equal(HttpStatusCode.BadRequest, (await Pay(other, a, Transfer(100, Ref("TRF")) with { EvidenceFileId = file.Id })).StatusCode);
        var paid = await (await Pay(manager, a, Transfer(100, Ref("TRF")) with { EvidenceFileId = file.Id })).ReadAsync<PaymentDto>();
        Assert.True(paid.HasEvidence);
        var back = await other.GetAsync($"/api/tenant/payments/{paid.Id}/file");
        Assert.Equal("image/png", back.Content.Headers.ContentType!.MediaType);
        Assert.Equal(Uploads.Png, await back.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task Sales_records_stay_inside_the_estate_and_its_sales_staff()
    {
        var manager = await StaffAsync("EstateManager");
        var plot = (await (await SetOut(manager, await AddLandAsync(manager), new("A", 1, 1, new LandSizeDto(1, "Plot")))).ReadAsync<List<LandDto>>())[0];
        var subscriber = await AddSubscriberAsync(manager);
        var a = await (await Reserve(manager, subscriber, (plot, 1_000))).ReadAsync<AllocationDto>();
        var paid = await (await Pay(manager, a, Transfer(100, Ref("TRF")))).ReadAsync<PaymentDto>();

        var outsider = await StaffAsync("Administrator", DemoData.DemoStateSlug);
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync($"/api/tenant/subscribers/{subscriber.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync($"/api/tenant/allocations/{a.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.PostAsJsonAsync($"/api/tenant/payments/{paid.Id}/void", new VoidPaymentRequest("x"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Reserve(outsider, subscriber, (plot, 1))).StatusCode);

        // Survey staff see who holds a plot, not the subscribers' details or the money.
        var officer = await StaffAsync("SurveyOfficer");
        foreach (var path in new[] { "subscribers", "allocations", "payments", "sales/summary" })
            Assert.Equal(HttpStatusCode.Forbidden, (await officer.GetAsync("/api/tenant/" + path)).StatusCode);
    }
}

internal static class Uploads
{
    public static readonly byte[] Png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

    public static async Task<HttpResponseMessage> SendAsync(HttpClient c, byte[] bytes, string name)
    {
        using var form = new MultipartFormDataContent();
        var part = new ByteArrayContent(bytes);
        part.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(part, "file", name);
        return await c.PostAsync("/api/tenant/files", form);
    }
}
