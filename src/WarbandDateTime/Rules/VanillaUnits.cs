using TaleWorlds.CampaignSystem;

namespace WarbandDateTime.Rules;

/// <summary>
/// Time values computed with the unit sizes of the unmodded game for the running campaign (a 21-day season and an
/// 84-day year; 6 and 24 in Fast acceleration mode), whatever the current year length is. The rules use them to
/// keep a duration or a cadence at its vanilla length in days (docs/RESEARCH.md sections 24.1, 28.1).
/// When the year is the vanilla one, each member returns exactly what the game's own member returns.
/// </summary>
internal static class VanillaUnits
{
    /// <summary>False when the year is the vanilla one or no campaign runs: the game's own values are right then.</summary>
    public static bool Differ => BirthdayStore.Scaled && CalendarState.TicksPerDay > 0 && Campaign.Current != null;

    public static int WeeksInSeason => BirthdayStore.VanillaWeeksInSeason;

    private static long TicksPerWeek => BirthdayStore.VanillaDaysInWeek * CalendarState.TicksPerDay;
    private static long TicksPerSeason => BirthdayStore.VanillaWeeksInSeason * TicksPerWeek;
    private static long TicksPerYear => BirthdayStore.VanillaDaysInYear * CalendarState.TicksPerDay;

    /// <summary>CampaignTime.Years as the unmodded game computes it (CampaignTime.cs:322): single precision, truncated.</summary>
    public static CampaignTime Years(float years)
        => Differ ? GameClock.Time((long)(years * (float)TicksPerYear)) : CampaignTime.Years(years);

    /// <summary>CampaignTime.Weeks with the unmodded week length (CampaignTime.cs:312).</summary>
    public static CampaignTime Weeks(float weeks)
        => Differ && BirthdayStore.VanillaDaysInWeek > 0
            ? GameClock.Time((long)(weeks * (float)TicksPerWeek))
            : CampaignTime.Weeks(weeks);

    /// <summary>CampaignTime.ElapsedSeasonsUntilNow in unmodded seasons.</summary>
    public static float ElapsedSeasons(CampaignTime since)
    {
        long? now = GameClock.NowTicks(Campaign.Current);
        if (!Differ || !now.HasValue || TicksPerSeason <= 0)
            return since.ElapsedSeasonsUntilNow;
        return (float)(now.Value - GameClock.Ticks(since)) / TicksPerSeason;
    }

    /// <summary>
    /// The week of the season counted in unmodded seasons: 0..2 repeating (0..1 in Fast mode), however many weeks
    /// the current season has.
    /// </summary>
    public static int WeekOfSeason(CampaignTime time)
    {
        int week = time.GetWeekOfSeason;
        return Differ && WeeksInSeason > 0 ? week % WeeksInSeason : week;
    }
}
