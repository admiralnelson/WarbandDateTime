using System.Globalization;
using System.Text;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Library;

namespace WarbandDateTime;

/// <summary>
/// Console commands (docs/RESEARCH.md section 20.3). CommandLineFunctionality scans every loaded assembly that
/// references TaleWorlds.Library for this attribute (CommandLineFunctionality.cs:57-80).
/// </summary>
public static class DateTimeCommands
{
    [CommandLineFunctionality.CommandLineArgumentFunction("status", "warbanddatetime")]
    public static string Status(List<string> args)
    {
        var sb = new StringBuilder();
        DateTimeConfig config = DateTimeConfigLoader.Current;
        sb.Append("patches_ready=").Append(BirthdayStore.Ready);
        if (BirthdayStore.Problem != null)
            sb.Append(" problem=\"").Append(BirthdayStore.Problem).Append('"');
        sb.Append(" long_year=").Append(config.UsesLongYear);
        sb.Append(" mode=").Append(config.Mode);
        YearShape n = config.ShapeFor(false), f = config.ShapeFor(true);
        sb.Append(" shape_normal=").Append(n.DaysInWeek).Append('x').Append(n.WeeksInSeason);
        sb.Append(" shape_fast=").Append(f.DaysInWeek).Append('x').Append(f.WeeksInSeason);
        sb.Append(" config_warnings=").Append(DateTimeConfigLoader.Warnings.Count);
        sb.Append(" date_text=").Append(config.DateText);
        sb.Append(" tostring_patched=").Append(DatePatches.ToStringPatched);
        sb.Append(" day_text_patched=").Append(DatePatches.DayTextPatched);
        sb.Append(" year_sites=").Append(DatePatches.YearSitesPatched);
        sb.Append(" date_problems=").Append(DatePatches.Problems.Count);
        sb.Append(" absolute_year_methods=").Append(AbsoluteYearPatches.MethodsPatched);
        sb.Append(" absolute_year_problems=").Append(AbsoluteYearPatches.Problems.Count);

        Campaign? campaign = Campaign.Current;
        if (campaign == null)
            return sb.Append(" campaign=none").ToString();

        sb.Append(" days_in_year=").Append(CampaignTime.DaysInYear);
        sb.Append(" vanilla_days_in_year=").Append(BirthdayStore.VanillaDaysInYear);
        sb.Append(" time_model=").Append(campaign.Models.CampaignTimeModel.GetType().Name);
        sb.Append(" converted_on_load=").Append(BirthdayStore.HeroesConvertedOnLoad);
        sb.Append(" save_getter_calls=").Append(BirthdayStore.SaveGetterCalls);
        sb.Append(" errors=").Append(BirthdayStore.Errors + DatePatches.Errors);
        sb.Append(" year_offset=").Append(CalendarState.YearOffset);
        sb.Append(" fast_forward=").Append(campaign.SpeedUpMultiplier.ToString(CultureInfo.InvariantCulture));
        sb.Append(" fast_forward_state=").Append(FastForward.State);
        sb.Append(" other_speed_mods=").Append(FastForward.OtherWriters.Count == 0 ? "none" : string.Join(",", FastForward.OtherWriters));
        return sb.ToString();
    }

    /// <summary>Lists living heroes whose age is outside 0..MaxAge. A wrong year length shows up here at once.</summary>
    [CommandLineFunctionality.CommandLineArgumentFunction("check_ages", "warbanddatetime")]
    public static string CheckAges(List<string> args)
    {
        Campaign? campaign = Campaign.Current;
        if (campaign == null)
            return "no campaign";

        float max = campaign.Models.AgeModel.MaxAge;
        var bad = new List<string>();
        int alive = 0;
        foreach (Hero hero in campaign.AliveHeroes)
        {
            alive++;
            float age = hero.Age;
            if (float.IsNaN(age) || age < 0f || age > max)
                bad.Add(hero.StringId + "=" + age.ToString("0.00", CultureInfo.InvariantCulture));
        }
        return $"alive={alive} out_of_range={bad.Count} max_age={max.ToString(CultureInfo.InvariantCulture)}"
               + (bad.Count == 0 ? "" : " " + string.Join(",", bad.Take(20)));
    }
}
