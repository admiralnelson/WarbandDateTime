using TaleWorlds.CampaignSystem;
using TaleWorlds.Localization;

namespace WarbandDateTime.Dates;

/// <summary>
/// The calendar of the running campaign: unit sizes captured when the campaign's time units are set, and the text
/// built from them. Everything here is display only; nothing is stored in a save.
/// </summary>
internal static class CalendarState
{
    private static readonly string[] MonthTexts =
    {
        "{=wdt_month_1}January", "{=wdt_month_2}February", "{=wdt_month_3}March", "{=wdt_month_4}April",
        "{=wdt_month_5}May", "{=wdt_month_6}June", "{=wdt_month_7}July", "{=wdt_month_8}August",
        "{=wdt_month_9}September", "{=wdt_month_10}October", "{=wdt_month_11}November", "{=wdt_month_12}December",
    };

    public static bool Ready { get; private set; }
    public static long TicksPerDay { get; private set; }
    public static int DaysInYear { get; private set; }
    public static long YearOffset { get; private set; }

    /// <summary>Called right after CampaignTime.Initialize, for new and loaded campaigns.</summary>
    public static void Refresh(Campaign campaign, int vanillaDaysInYear)
    {
        Ready = false;
        TicksPerDay = GameClock.Ticks(CampaignTime.Days(1f));
        DaysInYear = CampaignTime.DaysInYear;
        if (TicksPerDay <= 0 || DaysInYear <= 0 || vanillaDaysInYear <= 0)
            return;
        long startTicks = GameClock.Ticks(campaign.Models.CampaignTimeModel.CampaignStartTime);
        YearOffset = CalendarMath.YearOffset(CalendarMath.FloorDiv(startTicks, TicksPerDay), vanillaDaysInYear, DaysInYear);
        Ready = true;
    }

    public static CalendarDate DateOf(CampaignTime time)
        => CalendarMath.ToDate(CalendarMath.FloorDiv(GameClock.Ticks(time), TicksPerDay), DaysInYear, YearOffset);

    public static TextObject MonthName(int month) => new(MonthTexts[month - 1]);

    /// <summary>"17 May 1084 AD". The era and the word order are text, so a translation can change them.</summary>
    public static string Format(CampaignTime time)
    {
        CalendarDate date = DateOf(time);
        DateTimeConfig config = DateTimeConfigLoader.Current;
        bool before = date.Year <= 0;
        string era = before ? config.EraBefore : config.Era;
        long year = before ? 1 - date.Year : date.Year;

        TextObject text = string.IsNullOrWhiteSpace(era)
            ? new TextObject("{=wdt_date}{DAY} {MONTH} {YEAR}")
            : new TextObject("{=wdt_date_era}{DAY} {MONTH} {YEAR} {ERA}");
        text.SetTextVariable("DAY", date.Day.ToString());
        text.SetTextVariable("MONTH", MonthName(date.Month));
        text.SetTextVariable("YEAR", year.ToString());
        if (!string.IsNullOrWhiteSpace(era))
            text.SetTextVariable("ERA", era);
        return text.ToString();
    }

    /// <summary>"17 May": replaces "the 1st day of Summer" in the scene notification sentences.</summary>
    public static TextObject DayAndMonth(CampaignTime time)
    {
        CalendarDate date = DateOf(time);
        var text = new TextObject("{=wdt_day_month}{DAY} {MONTH}");
        text.SetTextVariable("DAY", date.Day.ToString());
        text.SetTextVariable("MONTH", MonthName(date.Month));
        return text;
    }

    /// <summary>
    /// The year number for sentences that print a bare year ("died in {YEAR}"). Call sites of
    /// CampaignTime.GetYear are redirected here, so the signature matches a struct instance getter: the time is
    /// passed by reference. Falls back to the engine year when there is no calendar.
    /// </summary>
    public static int DisplayYear(ref CampaignTime time)
    {
        try
        {
            if (Ready && DateTimeConfigLoader.Current.DateText)
                return (int)DateOf(time).Year;
        }
        catch (Exception)
        {
            // fall through to the engine year
        }
        return time.GetYear;
    }
}
