using System.Text.Json;
using LandAdmin.Application.Land;
using LandAdmin.Contracts;
using LandAdmin.Domain.Files;
using LandAdmin.Domain.Land;
using LandAdmin.Domain.Sales;
using LandAdmin.Infrastructure.Persistence;

namespace LandAdmin.Infrastructure.Seeding;

/// <summary>
/// Made-up land, people and payments in the demo company, so that every screen has something to show in development.
/// None of the names, prices or positions are real.
/// </summary>
internal static class DemoLand
{
    private const double Foot = 1 / PlotSize.FeetPerMetre;

    public static async Task AddAsync(LandAdminDbContext db, Guid staffId, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(1));
        var people = new[] { "Amaka Sample", "Bello Sample", "Chika Sample", "Dayo Sample", "Efe Sample" }
            .Select((name, i) => new Subscriber(new SubscriberDetails(SubscriberKind.Individual, name, $"+23480000000{i + 1:00}", null, "1 Sample Road", null, null, null, $"GE/{i + 1:000}")))
            .Append(new Subscriber(new SubscriberDetails(SubscriberKind.Organisation, "Sample Farmers Cooperative", "+2348000000011", null, "2 Sample Road", "Femi Sample", null, null, "GE/006")))
            .ToList();
        db.Subscribers.AddRange(people);

        var scan = Scan();
        var court = Add(db, staffId, "PC", "Palm Court", "SAMPLE/001", scan,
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

        var farms = Add(db, staffId, "OF", "Odo Farms", "SAMPLE/002", scan,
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

        var realtors = new[]
        {
            new Realtor(new RealtorDetails("Gbenga Sample", "+2348000000021", null, "Sample Bank", "0000000021", "GBENGA SAMPLE", null, true)),
            new Realtor(new RealtorDetails("Halima Sample", "+2348000000022", null, "Sample Bank", "0000000022", "HALIMA SAMPLE", 5, true)),
        };
        db.Realtors.AddRange(realtors);

        var receipt = 0;
        Allocation Sell(Subscriber who, decimal price, int monthsAgo, decimal first, int months, int monthsPaid, bool allot, params LandUnit[] land)
        {
            var agreed = today.AddMonths(-monthsAgo).AddDays(-3);
            var allocation = new Allocation(who.Id, null, agreed, land.Select(l => (l, price)), months == 0 ? null : first, months);
            db.Allocations.Add(allocation);
            void Pay(decimal amount, DateOnly on, PaymentMethod method) => db.Payments.Add(new Payment(Guid.CreateVersion7(), allocation.Id, staffId, amount, on, method,
                $"SAMPLE-{++receipt:0000}", new Payer(who.Name, who.Phone, null, null, "Sample Bank", null), "Sample Bank 0000000000", null, null));
            Pay(months == 0 ? allocation.Price : first, agreed, PaymentMethod.BankTransfer);
            for (var k = 1; k <= monthsPaid; k++) Pay(allocation.Schedule.MonthlyPayment, agreed.AddMonths(k), k % 2 == 0 ? PaymentMethod.BankTransfer : PaymentMethod.BankDeposit);
            if (allot) allocation.Allot(staffId, null, DateTimeOffset.UtcNow);
            return allocation;
        }
        Sell(people[0], 3_000_000, 5, 0, 0, 0, true, plots[0], plots[1]);
        var bello = Sell(people[1], 3_000_000, 4, 1_000_000, 10, 4, false, plots[4]);
        var chika = Sell(people[2], 3_200_000, 6, 800_000, 12, 3, false, plots[8]);
        Sell(people[3], 3_000_000, 2, 600_000, 6, 2, false, plots[13], plots[14]);
        var efe = Sell(people[4], 3_000_000, 8, 0, 0, 0, true, plots[20]);
        Sell(people[0], 60_000_000, 7, 20_000_000, 10, 5, false, cassava);
        Sell(people[5], 150_000_000, 3, 50_000_000, 20, 3, false, palm);

        bello.SoldThrough(realtors[0], new CommissionTerms(10, CommissionTiming.AsPaid));
        efe.SoldThrough(realtors[0], new CommissionTerms(10, CommissionTiming.AsPaid));
        chika.SoldThrough(realtors[1], new CommissionTerms(5, CommissionTiming.AsPaid));
        db.CommissionPayouts.Add(new CommissionPayout(Guid.CreateVersion7(), realtors[0].Id, staffId, [(efe.Id, 300_000), (bello.Id, 100_000)], today.AddMonths(-3),
            PaymentMethod.BankTransfer, "SAMPLE-C001", "Sample Bank 0000000000", null));
        await db.SaveChangesAsync(ct);
    }

    private static (LandUnit Land, PaperPlan Plan, IReadOnlyList<PlanePoint> Corners) Add(
        LandAdminDbContext db, Guid staffId, string reference, string name, string planNumber, byte[] scan, (string Label, double East, double North)[] corners)
    {
        var land = LandUnit.Whole(reference, name);
        var file = new StoredFile(staffId, $"{name} sample plan.png", "image/png", scan);
        var plan = new PaperPlan(land.Id, file.Id, staffId, new PlanTitle(planNumber, "Sample Surveyor", null, null));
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
