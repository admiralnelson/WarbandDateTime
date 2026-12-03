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
        var absolute = RuleRegistry.Get<AbsoluteYearRule>();
        sb.Append(" absolute_year_methods=").Append(absolute.MethodsPatched);
        sb.Append(" absolute_year_problems=").Append(absolute.Problem == null ? 0 : 1);

        // Rules (docs/RESEARCH.md section 28): what is attached, and the values in effect.
        foreach (CalendarRule rule in RuleRegistry.All)
            sb.Append(" rule_").Append(rule.Id).Append('=').Append(rule.Attached ? "on" : rule.NotApplicable ? "na" : "failed");
        sb.Append(" rule_problems=").Append(RuleRegistry.All.Count(r => r.Problem != null));
        RuleSettings rules = ActiveRules.Current;
        sb.Append(" scale_pregnancy_chance=").Append(rules.ScalePregnancyChance);
        sb.Append(" pregnancy_months=").Append(rules.PregnancyMonths.ToString(CultureInfo.InvariantCulture));
        sb.Append(" policy_tournaments=").Append(rules.Tournaments);
        sb.Append(" policy_persuasion=").Append(rules.PersuasionRetry);
        sb.Append(" policy_trade=").Append(rules.TradeAgreement);
        sb.Append(" policy_story=").Append(rules.StoryTimeLimit);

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
        sb.Append(" pregnancy_extra_days=").Append(PregnancyLengthRule.ExtraDays.ToString("0.###", CultureInfo.InvariantCulture));
        sb.Append(" pregnancy_chance_factor=").Append(PregnancyChanceRule.Factor.ToString("0.#####", CultureInfo.InvariantCulture));
        sb.Append(" other_speed_mods=").Append(FastForward.OtherWriters.Count == 0 ? "none" : string.Join(",", FastForward.OtherWriters));
        return sb.ToString();
    }

    /// <summary>
    /// The week number the tournament rule uses on each day of one season, starting at the first day of the season
    /// the campaign start lies in: one digit per day. With the vanilla cadence it reads 0000000111111122222220000...
    /// </summary>
    [CommandLineFunctionality.CommandLineArgumentFunction("tournament_weeks", "warbanddatetime")]
    public static string TournamentWeeks(List<string> args)
    {
        Campaign? campaign = Campaign.Current;
        if (campaign == null)
            return "no campaign";
        CampaignTime start = campaign.Models.CampaignTimeModel.CampaignStartTime;
        CampaignTime seasonStart = start - CampaignTime.Days(start.GetDayOfSeason) - CampaignTime.Hours(start.GetHourOfDay);
        var sb = new StringBuilder();
        for (int day = 0; day < CampaignTime.DaysInSeason; day++)
        {
            CampaignTime time = seasonStart + CampaignTime.Days(day) + CampaignTime.Hours(1f);
            sb.Append(TournamentCadenceRule.WeekOfSeason(ref time) % 10);
        }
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
