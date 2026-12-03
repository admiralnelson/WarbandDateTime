using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.GameComponents;

namespace WarbandDateTime.Time;

/// <summary>
/// Lengthens the year by changing the number of weeks per season (docs/RESEARCH.md sections 20, 21, 26.1). Everything else is
/// the default model. The start tick stays the vanilla one (rule 1 in section 20.2), so "Day N", the tick phases and
/// every absolute time in a save mean the same with and without the mod.
/// </summary>
internal sealed class LongYearTimeModel : DefaultCampaignTimeModel
{
    private readonly DateTimeConfig _config;

    public LongYearTimeModel(DateTimeConfig config) => _config = config;

    private YearShape Shape
        => _config.ShapeFor(Campaign.Current.Options.AccelerationMode == GameAccelerationMode.Fast);

    public override int DaysInWeek => Shape.DaysInWeek;

    public override int WeeksInSeason => Shape.WeeksInSeason;

    public override CampaignTime CampaignStartTime
        => GameClock.Time(VanillaStartTicks(base.DaysInWeek, base.WeeksInSeason));

    /// <summary>
    /// The tick DefaultCampaignTimeModel.CampaignStartTime gives in the unmodded game:
    /// Years(1084) + Weeks(WeeksInSeason) + Hours(9) (DefaultCampaignTimeModel.cs:7). The factories multiply in
    /// single precision and truncate (CampaignTime.cs:292-325), so this repeats those expressions with the vanilla
    /// unit sizes instead of computing the exact product.
    /// </summary>
    internal long VanillaStartTicks(int vanillaDaysInWeek, int vanillaWeeksInSeason)
    {
        long ticksPerHour = MinutesInHour * (SecondsInMinute * (MillisecondInSecond * TimeTicksPerMillisecond));
        long ticksPerDay = HoursInDay * ticksPerHour;
        long ticksPerWeek = vanillaDaysInWeek * ticksPerDay;
        long ticksPerYear = SeasonsInYear * (vanillaWeeksInSeason * ticksPerWeek);

        float years = 1084f, weeks = vanillaWeeksInSeason, hours = 9f;
        return (long)(years * (float)ticksPerYear) + (long)(weeks * (float)ticksPerWeek)
               + (long)(hours * (float)ticksPerHour);
    }
}
