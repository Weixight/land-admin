using System.Net;
using System.Net.Http.Json;
using LandAdmin.Contracts;
using LandAdmin.Domain.Sales;

namespace LandAdmin.Api.Tests;

/// <summary>Realtors, what they earn on the sales they bring, and records of what they were paid.</summary>
[Collection(ApiCollection.Name)]
public sealed class CommissionTests(ApiFactory api)
{
    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(1));
    private static string Ref(string prefix) => $"{prefix}-{Guid.NewGuid():N}"[..16];

    private static async Task<List<LandDto>> PlotsAsync(HttpClient c, int count)
    {
        var land = await (await c.PostAsJsonAsync("/api/land", new CreateLandRequest(Ref("CM"), "Commission Court", null))).ReadAsync<LandDto>();
        return await (await c.PostAsJsonAsync($"/api/land/{land.Id}/layout", new SetOutLayoutRequest("A", 1, count, new LandSizeDto(1, "Plot")))).ReadAsync<List<LandDto>>();
    }

    private static SaveRealtorRequest Someone(decimal? rate = null) => new("Realtor " + Ref("R"), "08031112222", "r@test.local", "Test Bank", "0123 456 789", "A REALTOR", rate);
    private static async Task<RealtorDto> AddAsync(HttpClient c, decimal? rate = null) => await (await c.PostAsJsonAsync("/api/realtors", Someone(rate))).ReadAsync<RealtorDto>();

    private static async Task<HttpResponseMessage> ReserveAsync(HttpClient c, LandDto plot, decimal price, Guid? realtor = null, decimal? rate = null)
    {
        var buyer = await (await c.PostAsJsonAsync("/api/subscribers", new SaveSubscriberRequest("Individual", "Buyer " + Ref("B"), "08034445555"))).ReadAsync<SubscriberDto>();
        return await c.PostAsJsonAsync("/api/allocations", new CreateAllocationRequest(buyer.Id, [new(plot.Id, price)], RealtorId: realtor, CommissionRate: rate));
    }

    private static async Task<PaymentDto> ReceiveAsync(HttpClient c, AllocationDto a, decimal amount, bool over = false) =>
        await (await c.PostAsJsonAsync($"/api/allocations/{a.Id}/payments", new RecordPaymentRequest(Guid.NewGuid(), amount, Today, "Cash", null, new PayerDto("Payer"), AllowOverpayment: over))).ReadAsync<PaymentDto>();

    private static async Task<SaleCommissionDto?> OfAsync(HttpClient c, AllocationDto a) => (await c.GetFromJsonAsync<AllocationDetailDto>($"/api/allocations/{a.Id}"))!.Commission;
    private static async Task<RealtorDetailDto> GetAsync(HttpClient c, RealtorDto r) => (await c.GetFromJsonAsync<RealtorDetailDto>($"/api/realtors/{r.Id}"))!;
    private static RecordPayoutRequest Payout(params (AllocationDto Sale, decimal Amount)[] parts) =>
        new(Guid.NewGuid(), parts.Select(p => new PayoutPartRequest(p.Sale.Id, p.Amount)).ToList(), Today, "BankTransfer", Ref("COM"));
    private static Task<HttpResponseMessage> PayAsync(HttpClient c, RealtorDto r, RecordPayoutRequest p) => c.PostAsJsonAsync($"/api/realtors/{r.Id}/payouts", p);

    [Theory]
    [InlineData(CommissionTiming.AsPaid, 0, 0)]
    [InlineData(CommissionTiming.AsPaid, 400_000, 30_000)]
    [InlineData(CommissionTiming.AsPaid, 33.33, 2.50)]
    [InlineData(CommissionTiming.AsPaid, 1_500_000, 75_000)]
    [InlineData(CommissionTiming.WhenPaidUp, 999_999.99, 0)]
    [InlineData(CommissionTiming.WhenPaidUp, 1_000_000, 75_000)]
    public void Commission_follows_the_money_and_stops_at_the_price(CommissionTiming timing, decimal paid, decimal earned) =>
        Assert.Equal(earned, new CommissionTerms(7.5m, timing).Earned(1_000_000, paid));

    [Fact]
    public async Task A_realtor_earns_as_the_buyer_pays_and_is_paid_for_several_sales_at_once()
    {
        var manager = await api.StaffAsync("EstateManager");
        var plots = await PlotsAsync(manager, 2);
        var realtor = await AddAsync(manager);
        Assert.Equal(("+2348031112222", "0123456789", null, true), (realtor.Phone, realtor.AccountNumber, realtor.Rate, realtor.IsActive));

        // The company's usual 10%, and 5% agreed for the other sale.
        var a = await (await ReserveAsync(manager, plots[0], 3_000_000, realtor.Id)).ReadAsync<AllocationDto>();
        var b = await (await ReserveAsync(manager, plots[1], 2_000_000, realtor.Id, 5)).ReadAsync<AllocationDto>();
        var c = (await OfAsync(manager, a))!;
        Assert.Equal((realtor.Name, 10m, "AsPaid", 300_000m, 0m, 0m), (c.RealtorName, c.Rate, c.Timing, c.Total, c.Earned, c.Owed));

        await ReceiveAsync(manager, a, 1_000_000);
        var second = await ReceiveAsync(manager, a, 500_000);
        await ReceiveAsync(manager, b, 2_100_000, over: true);
        var all = await GetAsync(manager, realtor);
        Assert.Equal((2, 5_000_000m, 250_000m, 0m, 250_000m), (all.Realtor.Sales, all.Realtor.SalesPrice, all.Realtor.Earned, all.Realtor.Paid, all.Realtor.Owed));

        // Sent twice, stored once.
        var payout = Payout((a, 150_000), (b, 60_000));
        var stored = await (await PayAsync(manager, realtor, payout)).ReadAsync<PayoutDto>();
        Assert.Equal((210_000m, 2), (stored.Amount, stored.Parts.Count));
        Assert.Equal(stored.Id, (await (await PayAsync(manager, realtor, payout)).ReadAsync<PayoutDto>()).Id);
        all = await GetAsync(manager, realtor);
        Assert.Equal((210_000m, 40_000m), (all.Realtor.Paid, all.Realtor.Owed));
        Assert.Single(all.Payouts);

        // A payment that is cancelled takes its commission back. The overpaid sale doesn't hide what is owed on the other.
        var owner = await api.StaffAsync("Approver");
        (await owner.PostAsJsonAsync($"/api/payments/{second.Id}/void", new VoidPaymentRequest("Bounced"))).EnsureSuccessStatusCode();
        all = await GetAsync(manager, realtor);
        Assert.Equal((200_000m, 40_000m, 50_000m), (all.Realtor.Earned, all.Realtor.Owed, all.Realtor.Overpaid));

        // Only the owner's side cancels a payout, with a reason. It is owed again and stays on the record.
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.PostAsJsonAsync($"/api/payouts/{stored.Id}/void", new VoidPaymentRequest("Wrong"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync($"/api/payouts/{stored.Id}/void", new VoidPaymentRequest(" "))).StatusCode);
        Assert.NotNull((await (await owner.PostAsJsonAsync($"/api/payouts/{stored.Id}/void", new VoidPaymentRequest("Wrong"))).ReadAsync<PayoutDto>()).VoidedAt);
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsJsonAsync($"/api/payouts/{stored.Id}/void", new VoidPaymentRequest("Wrong"))).StatusCode);
        all = await GetAsync(manager, realtor);
        Assert.Equal((0m, 200_000m, 0m), (all.Realtor.Paid, all.Realtor.Owed, all.Realtor.Overpaid));
        Assert.Equal("Wrong", Assert.Single(all.Payouts).VoidReason);
    }

    [Fact]
    public async Task Payouts_are_checked_and_can_not_be_made_twice_by_accident()
    {
        var manager = await api.StaffAsync("EstateManager");
        var plots = await PlotsAsync(manager, 2);
        var (realtor, other) = (await AddAsync(manager), await AddAsync(manager));
        var a = await (await ReserveAsync(manager, plots[0], 1_000_000, realtor.Id)).ReadAsync<AllocationDto>();
        var theirs = await (await ReserveAsync(manager, plots[1], 1_000_000, other.Id)).ReadAsync<AllocationDto>();
        await ReceiveAsync(manager, a, 1_000_000);

        foreach (var bad in new[] { Payout(), Payout((a, 0)), Payout((a, -5)), Payout((a, 1.005m)), Payout((a, 1), (a, 1)), Payout((theirs, 1)), Payout((a, 1)) with { Reference = null },
            Payout((a, 1)) with { Method = "Bitcoin" }, Payout((a, 1)) with { PaidOn = Today.AddDays(2) }, Payout((a, 1)) with { Id = Guid.Empty } })
            Assert.Equal(HttpStatusCode.BadRequest, (await PayAsync(manager, realtor, bad)).StatusCode);

        // Several people paying the same commission at once: it goes through once.
        var tries = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => PayAsync(manager, realtor, Payout((a, 100_000)))));
        var paid = await Assert.Single(tries, r => r.IsSuccessStatusCode).ReadAsync<PayoutDto>();
        Assert.All(tries.Where(r => !r.IsSuccessStatusCode), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));

        // More than is owed, or a reference used before, only on purpose.
        Assert.Equal(HttpStatusCode.Conflict, (await PayAsync(manager, realtor, Payout((a, 1)))).StatusCode);
        var repeat = Payout((a, 1)) with { AllowMoreThanOwed = true, Reference = paid.Reference };
        Assert.Equal(HttpStatusCode.Conflict, (await PayAsync(manager, realtor, repeat)).StatusCode);
        await (await PayAsync(manager, realtor, repeat with { AllowRepeatedReference = true })).ReadAsync<PayoutDto>();
        Assert.Equal((0m, 1m), ((await OfAsync(manager, a))!.Owed, (await OfAsync(manager, a))!.Overpaid));
    }

    [Fact]
    public async Task A_sale_keeps_its_terms_and_its_realtor_can_be_named_changed_or_removed()
    {
        var manager = await api.StaffAsync("EstateManager");
        var plots = await PlotsAsync(manager, 2);
        var (one, two) = (await AddAsync(manager, 7.5m), await AddAsync(manager, 4));
        var a = await (await ReserveAsync(manager, plots[0], 1_000_000)).ReadAsync<AllocationDto>();
        Assert.Null(await OfAsync(manager, a));
        Task<HttpResponseMessage> Name(RealtorDto r, decimal? rate = null) => manager.PutAsJsonAsync($"/api/allocations/{a.Id}/realtor", new NameRealtorRequest(r.Id, rate));

        Assert.Equal(7.5m, (await (await Name(one)).ReadAsync<SaleCommissionDto>()).Rate);
        Assert.Equal(6m, (await (await Name(one, 6)).ReadAsync<SaleCommissionDto>()).Rate);
        Assert.Equal(HttpStatusCode.BadRequest, (await Name(one, 101)).StatusCode);
        Assert.Equal((two.Id, 4m), await (await Name(two)).ReadAsync<SaleCommissionDto>() is var c ? (c.RealtorId, c.Rate) : default);

        // Their own rate changes later. This sale doesn't.
        var details = new SaveRealtorRequest(two.Name, two.Phone, Rate: 9, IsActive: false);
        await (await manager.PutAsJsonAsync($"/api/realtors/{two.Id}", details)).ReadAsync<RealtorDto>();
        Assert.Equal(4m, (await OfAsync(manager, a))!.Rate);
        Assert.Equal(HttpStatusCode.Conflict, (await ReserveAsync(manager, plots[1], 1, two.Id)).StatusCode); // they have stopped
        Assert.Equal(HttpStatusCode.BadRequest, (await ReserveAsync(manager, plots[1], 1, Guid.NewGuid())).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await ReserveAsync(manager, plots[1], 1, one.Id, 100.5m)).StatusCode);

        // Once commission is paid, the realtor stays until that payout is cancelled.
        await ReceiveAsync(manager, a, 500_000);
        await (await PayAsync(manager, two, Payout((a, 20_000)))).ReadAsync<PayoutDto>();
        Assert.Equal(HttpStatusCode.Conflict, (await Name(one)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await manager.DeleteAsync($"/api/allocations/{a.Id}/realtor")).StatusCode);

        // A cancelled sale earns nothing, and shows what was already paid on it.
        (await manager.PostAsJsonAsync($"/api/allocations/{a.Id}/cancel", new CancelAllocationRequest("Changed their mind"))).EnsureSuccessStatusCode();
        c = (await OfAsync(manager, a))!;
        Assert.Equal((0m, 0m, 0m, 20_000m), (c.Total, c.Earned, c.Owed, c.Overpaid));
        Assert.Equal(HttpStatusCode.Conflict, (await Name(two, 5)).StatusCode);

        var b = await (await ReserveAsync(manager, plots[1], 1_000_000, one.Id)).ReadAsync<AllocationDto>();
        Assert.Equal(HttpStatusCode.NoContent, (await manager.DeleteAsync($"/api/allocations/{b.Id}/realtor")).StatusCode);
        Assert.Null(await OfAsync(manager, b));
    }

    [Fact]
    public async Task An_administrator_sets_the_usual_terms_for_sales_from_then_on()
    {
        var (admin, manager) = (await api.AdminAsync(), await api.StaffAsync("EstateManager"));
        var plots = await PlotsAsync(manager, 2);
        var realtor = await AddAsync(manager);
        var before = await (await ReserveAsync(manager, plots[0], 1_000_000, realtor.Id)).ReadAsync<AllocationDto>();
        var usual = (await manager.GetFromJsonAsync<CommissionTermsDto>("/api/commissions/terms"))!;
        Assert.Equal(new CommissionTermsDto(10, "AsPaid"), usual);

        Assert.Equal(HttpStatusCode.Forbidden, (await manager.PutAsJsonAsync("/api/commissions/terms", usual)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync("/api/commissions/terms", usual with { Rate = -1 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync("/api/commissions/terms", usual with { Timing = "Never" })).StatusCode);
        (await admin.PutAsJsonAsync("/api/commissions/terms", new CommissionTermsDto(8, "WhenPaidUp"))).EnsureSuccessStatusCode();
        try
        {
            var after = await (await ReserveAsync(manager, plots[1], 1_000_000, realtor.Id)).ReadAsync<AllocationDto>();
            foreach (var a in new[] { before, after }) await ReceiveAsync(manager, a, 999_999);
            Assert.Equal((10m, 99_999.90m), await OfAsync(manager, before) is { } x ? (x.Rate, x.Earned) : default);
            Assert.Equal((8m, 0m), await OfAsync(manager, after) is { } y ? (y.Rate, y.Earned) : default);
            await ReceiveAsync(manager, after, 1);
            Assert.Equal(80_000m, (await OfAsync(manager, after))!.Earned);
        }
        finally { (await admin.PutAsJsonAsync("/api/commissions/terms", usual)).EnsureSuccessStatusCode(); }
    }

    [Fact]
    public async Task Commission_stays_with_the_sales_staff()
    {
        var manager = await api.StaffAsync("EstateManager");
        var realtor = await AddAsync(manager);
        Assert.Equal(HttpStatusCode.Conflict, (await manager.PostAsJsonAsync("/api/realtors", new SaveRealtorRequest(realtor.Name, realtor.Phone))).StatusCode);
        foreach (var bad in new[] { Someone() with { Name = " " }, Someone() with { Phone = "12" }, Someone() with { Email = "nope" }, Someone() with { AccountNumber = "12ab" }, Someone(100.5m), Someone(1.234m) })
            Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostAsJsonAsync("/api/realtors", bad)).StatusCode);

        var officer = await api.StaffAsync("SurveyOfficer");
        foreach (var path in new[] { "realtors", $"realtors/{realtor.Id}", "commissions/summary", "commissions/terms" })
            Assert.Equal(HttpStatusCode.Forbidden, (await officer.GetAsync("/api/" + path)).StatusCode);
        Assert.Empty((await officer.GetFromJsonAsync<List<SearchHitDto>>("/api/search?q=" + realtor.Name))!);
        Assert.Equal("Realtor", Assert.Single((await manager.GetFromJsonAsync<List<SearchHitDto>>("/api/search?q=" + realtor.Name))!).Kind);

        // A subscriber sees their land and payments, and nothing about a commission.
        var (buyer, auth) = await api.NewUserAsync("Buyer");
        (await buyer.PostAsJsonAsync("/api/auth/phone/verify", new VerifyPhoneRequest(api.Sms.LastCodeFor(auth.User.PhoneNumber!)))).EnsureSuccessStatusCode();
        var person = await (await manager.PostAsJsonAsync("/api/subscribers", new SaveSubscriberRequest("Individual", "Buyer", auth.User.PhoneNumber!))).ReadAsync<SubscriberDto>();
        await (await manager.PostAsJsonAsync("/api/allocations", new CreateAllocationRequest(person.Id, [new((await PlotsAsync(manager, 1))[0].Id, 1_000)], RealtorId: realtor.Id))).ReadAsync<AllocationDto>();
        var mine = await buyer.GetStringAsync("/api/my-land");
        Assert.Contains("Commission Court", mine);
        Assert.DoesNotContain("realtor", mine, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(realtor.Name, mine);
    }
}
