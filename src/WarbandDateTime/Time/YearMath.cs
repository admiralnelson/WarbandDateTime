namespace WarbandDateTime.Time;

/// <summary>
/// Game-free arithmetic for the year length (docs/RESEARCH.md section 20). Campaign time is a tick count and a day
/// has the same number of ticks whatever the year length is, so only values the game reads in years have to be
/// converted: hero birthdays and death days.
/// </summary>
internal static class YearMath
{
    /// <summary>
    /// Rescales the span between <paramref name="ticks"/> and <paramref name="now"/> so that it is the same number of
    /// years under a year of <paramref name="toDaysInYear"/> days as it was under <paramref name="fromDaysInYear"/>
    /// days. <c>0</c> (CampaignTime.Zero, "not set") and <c>long.MaxValue</c> (CampaignTime.Never) are sentinels
    /// and pass through unchanged.
    /// </summary>
    public static long Rescale(long now, long ticks, int fromDaysInYear, int toDaysInYear)
    {
        if (fromDaysInYear <= 0 || toDaysInYear <= 0)
            throw new ArgumentOutOfRangeException(nameof(fromDaysInYear), "year lengths must be positive");
        if (fromDaysInYear == toDaysInYear || IsSentinel(ticks))
            return ticks;

        // decimal keeps 28 digits, so the product cannot overflow for any pair of long values.
        decimal span = (decimal)now - ticks;
        decimal scaled = Math.Round(span * toDaysInYear / fromDaysInYear, MidpointRounding.AwayFromZero);
        decimal result = now - scaled;
        if (result >= long.MaxValue || result <= long.MinValue)
            return ticks;   // out of range: leave the value alone rather than create a sentinel
        return (long)result;
    }

    public static bool IsSentinel(long ticks) => ticks == 0L || ticks == long.MaxValue || ticks == long.MinValue;
}
