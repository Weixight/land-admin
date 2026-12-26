using System.Text.Json;
using LandAdmin.Application.Common.Tenancy;
using LandAdmin.Application.Land;
using LandAdmin.Contracts;
using LandAdmin.Domain.Files;
using LandAdmin.Domain.Land;
using LandAdmin.Domain.Sales;
using LandAdmin.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LandAdmin.Infrastructure.Seeding;

/// <summary>
/// Made-up land, people and payments in the demo estate, so that every screen has something to show in development.
/// None of the names, prices or positions are real.
/// </summary>
internal static class DemoLand
{
    private const double Foot = 1 / PlotSize.FeetPerMetre;

    public static async Task AddAsync(IServiceProvider services, string adminEmail, CancellationToken ct)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LandAdminDbContext>();
        var estate = await db.Tenants.FirstOrDefaultAsync(t => t.Slug == DemoData.GreenfieldSlug, ct);
        var staff = await db.Users.FirstOrDefaultAsync(u => u.NormalizedEmail == adminEmail.ToUpperInvariant(), ct);
        if (estate is null || staff is null) return;
        scope.ServiceProvider.GetRequiredService<TenantContext>().Set(estate.Id, estate.Slug);
        if (await db.LandUnits.AnyAsync(ct)) return;

        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(1));
        var people = new[] { "Amaka Sample", "Bello Sample", "Chika Sample", "Dayo Sample", "Efe Sample" }
            .Select((name, i) => new Subscriber(estate.Id, new SubscriberDetails(SubscriberKind.Individual, name, $"+23480000000{i + 1:00}", null, "1 Sample Road", null, null, null, $"GE/{i + 1:000}")))
            .Append(new Subscriber(estate.Id, new SubscriberDetails(SubscriberKind.Organisation, "Sample Farmers Cooperative", "+2348000000011", null, "2 Sample Road", "Femi Sample", null, null, "GE/006")))
            .ToList();
        db.Subscribers.AddRange(people);

        var scan = Scan();
        var court = Add(db, estate.Id, staff.Id, "PC", "Palm Court", "SAMPLE/001", scan,
            [("SP 01", 605012.4, 818020.6), ("SP 02", 604998.1, 818262.9), ("SP 03", 605221.7, 818291.3), ("SP 04", 605418.5, 818276.2), ("SP 05", 605431.9, 818034.8)]);
        var boundary = court.Corners;
        var rows = LayoutPlanner.Divide(boundary, [], 60 * Foot, 120 * Foot, 40 * Foot)!;
        var plots = rows.SelectMany((row, r) => row.Select((corners, i) =>
        {
            var block = ((char)('A' + r)).ToString();
            var plot = court.Land.Allot($"PC-{block}-{i + 1:000}", "", 1, AreaUnit.Plot, PlotSize.Standard(), LandUse.Residential, block);
            plot.Place(PlanGrid.Wgs84Utm31, corners);
            return plot;
        })).ToList();
        db.LandUnits.AddRange(plots);

        var farms = Add(db, estate.Id, staff.Id, "OF", "Odo Farms", "SAMPLE/002", scan,
            [("SF 01", 611020, 824100), ("SF 02", 610780, 825960), ("SF 03", 612110, 826340), ("SF 04", 613290, 825710), ("SF 05", 613050, 824020)]);
        var taken = new List<IReadOnlyList<PlanePoint>>();
        LandUnit Farm(string name, double acres)
        {
            var corners = LayoutPlanner.Cut(LayoutPlanner.LargestOpen(farms.Corners, taken)!, acres * LandArea.SquareMetresPerAcre)!;
            taken.Add(corners);
            var farm = farms.Land.Allot($"OF-F-{taken.Count:000}", name, acres, AreaUnit.Acre, PlotSize.Standard(), LandUse.Farmland, "F");
            farm.Place(PlanGrid.Wgs84Utm31, corners);
            db.LandUnits.Add(farm);
            return farm;
        }
        var (palm, cassava) = (Farm("Oil palm", 300), Farm("Cassava", 120));
        Farm("", 80);

        // Land points at its plan and its allocation, and they point back, so it is saved first.
        await db.SaveChangesAsync(ct);
        court.Land.AdoptPlan(court.Plan);
        farms.Land.AdoptPlan(farms.Plan);

        var receipt = 0;
        void Sell(Subscriber who, decimal price, int monthsAgo, decimal first, int months, int monthsPaid, bool allot, params LandUnit[] land)
        {
            var agreed = today.AddMonths(-monthsAgo).AddDays(-3);
            var allocation = new Allocation(estate.Id, who.Id, null, agreed, land.Select(l => (l, price)), months == 0 ? null : first, months);
            db.Allocations.Add(allocation);
            void Pay(decimal amount, DateOnly on, PaymentMethod method) => db.Payments.Add(new Payment(Guid.CreateVersion7(), estate.Id, allocation.Id, staff.Id, amount, on, method,
                $"SAMPLE-{++receipt:0000}", new Payer(who.Name, who.Phone, null, null, "Sample Bank", null), "Sample Bank 0000000000", null, null));
            Pay(months == 0 ? allocation.Price : first, agreed, PaymentMethod.BankTransfer);
            for (var k = 1; k <= monthsPaid; k++) Pay(allocation.Schedule.MonthlyPayment, agreed.AddMonths(k), k % 2 == 0 ? PaymentMethod.BankTransfer : PaymentMethod.BankDeposit);
            if (allot) allocation.Allot(staff.Id, null, DateTimeOffset.UtcNow);
        }
        Sell(people[0], 3_000_000, 5, 0, 0, 0, true, plots[0], plots[1]);
        Sell(people[1], 3_000_000, 4, 1_000_000, 10, 4, false, plots[4]);
        Sell(people[2], 3_200_000, 6, 800_000, 12, 3, false, plots[8]);
        Sell(people[3], 3_000_000, 2, 600_000, 6, 2, false, plots[13], plots[14]);
        Sell(people[4], 3_000_000, 8, 0, 0, 0, true, plots[20]);
        Sell(people[0], 60_000_000, 7, 20_000_000, 10, 5, false, cassava);
        Sell(people[5], 150_000_000, 3, 50_000_000, 20, 3, false, palm);
        await db.SaveChangesAsync(ct);
    }

    private static (LandUnit Land, PaperPlan Plan, IReadOnlyList<PlanePoint> Corners) Add(
        LandAdminDbContext db, Guid estateId, Guid staffId, string reference, string name, string planNumber, byte[] scan, (string Label, double East, double North)[] corners)
    {
        var land = LandUnit.Whole(estateId, reference, name);
        var file = new StoredFile(estateId, staffId, $"{name} sample plan.png", "image/png", scan);
        var plan = new PaperPlan(estateId, land.Id, file.Id, staffId, new PlanTitle(planNumber, "Sample Surveyor", null, null));
        var entry = new DigitizePlanRequest("Coordinates", "Wgs84Utm31", Corners: corners.Select(c => new PlanCornerDto(c.Label, c.East, c.North)).ToList());
        plan.Digitize(PlanDigitizer.Read(entry).Value!, JsonSerializer.Serialize(entry, JsonSerializerOptions.Web));
        plan.Adopt(staffId, DateTimeOffset.UtcNow);
        db.LandUnits.Add(land);
        db.StoredFiles.Add(file);
        db.PaperPlans.Add(plan);
        return (land, plan, plan.Corners.Select(c => c.Position).ToList());
    }

    private static byte[] Scan()
    {
        using var stream = typeof(DemoLand).Assembly.GetManifestResourceStream("sample-plan.png")!;
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }
}
