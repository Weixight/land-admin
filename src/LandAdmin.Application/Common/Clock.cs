namespace LandAdmin.Application.Common;

internal static class Clock
{
    /// <summary>Today's date in Nigeria, which is one hour ahead of UTC all year.</summary>
    public static DateOnly Today(this TimeProvider clock) => DateOnly.FromDateTime(clock.GetUtcNow().AddHours(1).UtcDateTime);
}
