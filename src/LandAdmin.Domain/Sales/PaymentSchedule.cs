namespace LandAdmin.Domain.Sales;

/// <summary>Where the payments for an allocation stand on a given day.</summary>
public enum PaymentStanding { Paying = 1, Overdue = 2, Paid = 3 }

/// <summary>
/// When an agreed price falls due: a first payment on the day it was agreed, then equal monthly payments. With no
/// months the whole price is due on that first day.
/// </summary>
public sealed record PaymentSchedule(decimal Price, decimal FirstPayment, int Months, DateOnly AgreedOn)
{
    public const int MaxMonths = 120;

    /// <summary>What each month asks for. The last month takes the odd kobo.</summary>
    public decimal MonthlyPayment => Months == 0 ? 0 : decimal.Round((Price - FirstPayment) / Months, 2);

    /// <summary>The day each payment falls due, and the total that should have been paid by then.</summary>
    public IEnumerable<(DateOnly DueOn, decimal Total)> Steps()
    {
        yield return (AgreedOn, Months == 0 ? Price : FirstPayment);
        for (var k = 1; k <= Months; k++)
            yield return (AgreedOn.AddMonths(k), k == Months ? Price : FirstPayment + MonthlyPayment * k);
    }

    /// <summary>What should have been paid before today but wasn't. A payment due today is not late yet.</summary>
    public decimal Overdue(decimal paid, DateOnly today) =>
        Math.Max(0, Steps().TakeWhile(s => s.DueOn < today).Select(s => s.Total).LastOrDefault() - paid);

    public PaymentStanding Standing(decimal paid, DateOnly today) =>
        paid >= Price ? PaymentStanding.Paid : Overdue(paid, today) > 0 ? PaymentStanding.Overdue : PaymentStanding.Paying;

    /// <summary>The next payment that isn't covered yet. Null when everything is paid.</summary>
    public (DateOnly DueOn, decimal Amount)? Next(decimal paid)
    {
        foreach (var (dueOn, total) in Steps())
            if (total > paid) return (dueOn, total - paid);
        return null;
    }
}
