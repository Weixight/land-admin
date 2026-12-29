using System.Net;
using System.Net.Http.Json;
using LandAdmin.Contracts;
using LandAdmin.Infrastructure.Seeding;

namespace LandAdmin.Api.Tests;

/// <summary>The figures and lists that sit on top of sales: reports, overdue, reminders, work waiting and search.</summary>
[Collection(ApiCollection.Name)]
public sealed class OverviewTests(ApiFactory api)
{
    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(1));
    private static string Ref(string prefix) => $"{prefix}-{Guid.NewGuid():N}"[..16].ToUpperInvariant();

    private Task<HttpClient> StaffAsync(string role) => api.StaffAsync(role, DemoData.GreenfieldSlug);

    /// <summary>A new estate with one plot, reserved for a new subscriber who should have paid 1,000,000 of 1,500,000 forty days ago.</summary>
    private static async Task<(LandDto Land, AllocationDto Allocation)> LateAsync(HttpClient c)
    {
        var land = await (await c.PostAsJsonAsync("/api/tenant/land", new CreateLandRequest(Ref("OV"), "Overview Court", new LandSizeDto(1, "Acre")))).ReadAsync<LandDto>();
        var plots = await (await c.PostAsJsonAsync($"/api/tenant/land/{land.Id}/layout", new SetOutLayoutRequest("A", 1, 2, new LandSizeDto(1, "Plot"), Use: "Residential"))).ReadAsync<List<LandDto>>();
        var phone = $"0807{Random.Shared.Next(1_000_000, 9_999_999)}";
        var person = await (await c.PostAsJsonAsync("/api/tenant/subscribers", new SaveSubscriberRequest("Individual", "Late " + Ref("P"), phone))).ReadAsync<SubscriberDto>();
        var a = await (await c.PostAsJsonAsync("/api/tenant/allocations",
            new CreateAllocationRequest(person.Id, [new ParcelPriceDto(plots[0].Id, 1_500_000)], Today.AddDays(-40), Months: 5, FirstPayment: 1_000_000))).ReadAsync<AllocationDto>();
        return (land, a);
    }

    private static async Task<PaymentDto> PayAsync(HttpClient c, AllocationDto a, decimal amount, DateOnly on, string method = "BankTransfer") =>
        await (await c.PostAsJsonAsync($"/api/tenant/allocations/{a.Id}/payments",
            new RecordPaymentRequest(Guid.NewGuid(), amount, on, method, Ref("OVR"), new PayerDto(a.SubscriberName)))).ReadAsync<PaymentDto>();

    private static async Task<T> Get<T>(HttpClient c, string path) => (await c.GetFromJsonAsync<T>("/api/tenant/" + path))!;

    [Fact]
    public async Task The_report_adds_up_payments_by_month_method_and_estate()
    {
        var manager = await StaffAsync("EstateManager");
        var before = await Get<SalesReportDto>(manager, "sales/report");
        Assert.Equal(12, before.Months.Count);
        Assert.Equal((Today.Year, Today.Month, 1), (before.Months[^1].Month.Year, before.Months[^1].Month.Month, before.Months[^1].Month.Day));

        var (land, a) = await LateAsync(manager);
        await PayAsync(manager, a, 400_000, Today, "Pos");
        var wrong = await PayAsync(manager, a, 300_000, Today, "Pos");
        var owner = await StaffAsync("Approver");
        (await owner.PostAsJsonAsync($"/api/tenant/payments/{wrong.Id}/void", new VoidPaymentRequest("Entered twice"))).EnsureSuccessStatusCode();

        var after = await Get<SalesReportDto>(manager, "sales/report");
        Assert.Equal((400_000m, 1), (after.Months[^1].Amount - before.Months[^1].Amount, after.Payments - before.Payments));
        Assert.Equal(400_000m, after.Methods.Single(m => m.Method == "Pos").Amount - (before.Methods.SingleOrDefault(m => m.Method == "Pos")?.Amount ?? 0));
        var estate = after.Estates.Single(e => e.LandId == land.Id);
        Assert.Equal((2, 1, 1_500_000m, 400_000m, 1_100_000m), (estate.Parcels, estate.AvailableParcels, estate.Price, estate.Paid, estate.Balance));
        Assert.True(estate.Overdue >= 600_000);
    }

    [Fact]
    public async Task Payments_are_filtered_by_date_and_the_total_follows_the_filters()
    {
        var manager = await StaffAsync("EstateManager");
        var (_, a) = await LateAsync(manager);
        await PayAsync(manager, a, 100_000, Today.AddDays(-30));
        await PayAsync(manager, a, 250_000, Today, "Pos");

        var find = "payments/total?search=" + Uri.EscapeDataString(a.SubscriberName);
        Assert.Equal(new PaymentTotalDto(2, 350_000), await Get<PaymentTotalDto>(manager, find));
        Assert.Equal(new PaymentTotalDto(1, 250_000), await Get<PaymentTotalDto>(manager, find + "&method=Pos"));
        Assert.Equal(new PaymentTotalDto(1, 100_000), await Get<PaymentTotalDto>(manager, $"{find}&to={Today.AddDays(-1):yyyy-MM-dd}"));
        Assert.Equal(new PaymentTotalDto(1, 250_000), await Get<PaymentTotalDto>(manager, $"{find}&from={Today:yyyy-MM-dd}"));
    }

    [Fact]
    public async Task Someone_late_is_listed_and_reminded_once_a_day()
    {
        var manager = await StaffAsync("EstateManager");
        var (_, a) = await LateAsync(manager);
        var late = (await Get<List<OverdueDto>>(manager, "sales/overdue")).Single(o => o.Allocation.Id == a.Id);
        Assert.Equal((40, null), (late.DaysLate, late.RemindedAt));

        var path = $"allocations/{a.Id}/reminder";
        var words = await Get<ReminderDto>(manager, path);
        Assert.True(words.CanSend);
        Assert.Equal(a.SubscriberPhone, words.Phone);
        Assert.Contains("plot A1 at Overview Court is 40 days late", words.Message);
        Assert.False(api.Sms.LastMessageTo.ContainsKey(words.Phone)); // reading it sends nothing

        (await manager.PostAsync("/api/tenant/" + path, null)).EnsureSuccessStatusCode();
        Assert.Equal(words.Message, api.Sms.LastMessageTo[words.Phone]);
        Assert.Equal(HttpStatusCode.Conflict, (await manager.PostAsync("/api/tenant/" + path, null)).StatusCode);
        Assert.NotNull((await Get<List<OverdueDto>>(manager, "sales/overdue")).Single(o => o.Allocation.Id == a.Id).RemindedAt);

        // Paying what is late takes them off the list, and there is nothing left to remind them of.
        await PayAsync(manager, a, 1_200_000, Today);
        Assert.DoesNotContain(await Get<List<OverdueDto>>(manager, "sales/overdue"), o => o.Allocation.Id == a.Id);
        Assert.False((await manager.GetAsync("/api/tenant/" + path)).IsSuccessStatusCode);
    }

    [Fact]
    public async Task A_fully_paid_reservation_is_counted_as_ready_and_waits_to_be_allotted()
    {
        var manager = await StaffAsync("EstateManager");
        var (_, a) = await LateAsync(manager);
        var name = Uri.EscapeDataString(a.SubscriberName);
        Assert.Empty(await Get<List<AllocationDto>>(manager, "allocations?status=Ready&search=" + name));
        var before = await Get<AllocationCountsDto>(manager, "allocations/counts");
        var work = await Get<WorkWaitingDto>(manager, "work");

        await PayAsync(manager, a, 1_500_000, Today);
        Assert.Equal(a.Id, Assert.Single(await Get<List<AllocationDto>>(manager, "allocations?status=Ready&search=" + name)).Id);
        Assert.Equal(before with { Ready = before.Ready + 1 }, await Get<AllocationCountsDto>(manager, "allocations/counts"));
        Assert.Equal(work.ReadyToAllot + 1, (await Get<WorkWaitingDto>(manager, "work")).ReadyToAllot);

        (await manager.PostAsJsonAsync($"/api/tenant/allocations/{a.Id}/allot", new ConfirmAllocationRequest())).EnsureSuccessStatusCode();
        Assert.Equal(before with { Reserved = before.Reserved - 1, Allotted = before.Allotted + 1 }, await Get<AllocationCountsDto>(manager, "allocations/counts"));
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.GetAsync("/api/tenant/allocations?status=Nonsense")).StatusCode);
    }

    [Fact]
    public async Task Search_finds_land_people_and_payments_and_keeps_sales_from_survey_staff()
    {
        var manager = await StaffAsync("EstateManager");
        var (land, a) = await LateAsync(manager);
        var payment = await PayAsync(manager, a, 100_000, Today);
        Task<List<SearchHitDto>> Find(HttpClient c, string text) => Get<List<SearchHitDto>>(c, "search?q=" + Uri.EscapeDataString(text));

        Assert.Contains(await Find(manager, land.Reference), h => h.Kind == "Estate" && h.Id == land.Id);
        Assert.Contains(await Find(manager, a.Parcels[0].Reference), h => h.Kind == "Land" && h.ParentId == land.Id && h.Note == a.SubscriberName);
        Assert.Contains(await Find(manager, a.SubscriberName), h => h.Kind == "Subscriber" && h.Id == a.SubscriberId);
        Assert.Contains(await Find(manager, payment.Reference!), h => h.Kind == "Payment" && h.Id == payment.Id);
        Assert.Empty(await Find(manager, " "));

        var surveyor = await StaffAsync("SurveyOfficer");
        Assert.Empty(await Find(surveyor, a.SubscriberName));
        Assert.Empty(await Find(surveyor, payment.Reference!));
        var work = await Get<WorkWaitingDto>(surveyor, "work");
        Assert.Equal((0, 0, null), (work.ReadyToAllot, work.Overdue, work.MostOverdueName));
        foreach (var path in new[] { "sales/report", "sales/overdue", "allocations/counts", "payments/total", $"allocations/{a.Id}/reminder" })
            Assert.Equal(HttpStatusCode.Forbidden, (await surveyor.GetAsync("/api/tenant/" + path)).StatusCode);

        // The owner may read a reminder's figures but sending is for those who sell. Another company finds nothing.
        var owner = await StaffAsync("Approver");
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.PostAsync($"/api/tenant/allocations/{a.Id}/reminder", null)).StatusCode);
        var stranger = (await api.PlatformAdminAsync()).InTenant(DemoData.DemoStateSlug);
        Assert.Empty(await Find(stranger, land.Reference));
    }
}
