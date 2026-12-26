namespace LandAdmin.Application.Sales;

internal static class Money
{
    public const decimal Max = 1_000_000_000_000;

    /// <summary>Whole kobo, and small enough to store.</summary>
    public static bool IsValid(decimal naira) => naira is >= 0 and <= Max && decimal.Round(naira, 2) == naira;

    public static string Naira(decimal amount) => $"₦{amount:#,0.00}";
}
