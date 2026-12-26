namespace LandAdmin.Application.Common;

internal static class Queries
{
    public const int DefaultTake = 50;
    public const int MaxTake = 200;

    public static IQueryable<T> Page<T>(this IQueryable<T> query, int? skip, int? take) =>
        query.Skip(Math.Max(0, skip ?? 0)).Take(Math.Clamp(take ?? DefaultTake, 1, MaxTake));

    /// <summary>Trimmed, or null when there is nothing in it.</summary>
    public static string? Clean(this string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
