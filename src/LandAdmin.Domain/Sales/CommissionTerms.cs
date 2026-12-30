namespace LandAdmin.Domain.Sales;

/// <summary>When a realtor's commission becomes theirs to be paid.</summary>
public enum CommissionTiming
{
    /// <summary>A share of each payment as the subscriber makes it.</summary>
    AsPaid = 1,

    /// <summary>All of it once the land is fully paid for, and nothing before.</summary>
    WhenPaidUp = 2,
}

/// <summary>How a commission is worked out. A sale keeps the terms it was made with when the company changes its own.</summary>
/// <param name="Rate">Percent of the price.</param>
public sealed record CommissionTerms(decimal Rate, CommissionTiming Timing)
{
    public static bool IsRate(decimal rate) => rate is >= 0 and <= 100 && decimal.Round(rate, 2) == rate;

    public static void RequireRate(decimal rate)
    {
        if (!IsRate(rate)) throw new ArgumentException("Give the commission as a percentage from 0 to 100, with up to two decimals.");
    }

    /// <summary>The whole commission on a price.</summary>
    public decimal On(decimal price) => decimal.Round(price * Rate / 100, 2, MidpointRounding.AwayFromZero);

    /// <summary>What has been earned so far. Paying more than the price earns nothing extra.</summary>
    public decimal Earned(decimal price, decimal paid) =>
        paid >= price ? On(price) : Timing == CommissionTiming.AsPaid ? On(paid) : 0;
}
