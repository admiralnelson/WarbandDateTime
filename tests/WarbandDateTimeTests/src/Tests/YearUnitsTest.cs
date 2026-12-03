using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.GameComponents;
using WarbandDateTimeTests.Runner;

namespace WarbandDateTimeTests.Tests;

/// <summary>
/// The campaign runs with the year length the phase expects, the start time is the unmodded one, and ages are in a
/// believable range. A year length that does not match the stored birthdays moves every age by a factor of 4.3,
/// which the median check catches in either direction.
/// </summary>
internal sealed class YearUnitsTest : SingleStepTest
{
    public override string Name => "year_units";
    public override TestSetup Setup => TestSetup.Campaign;

    protected override void Run(RunContext ctx)
    {
        Campaign campaign = Campaign.Current;
        ctx.Equal("days_in_year", ctx.Job.ExpectDaysInYear, CampaignTime.DaysInYear,
            ("days_in_week", CampaignTime.DaysInWeek), ("weeks_in_season", CampaignTime.WeeksInSeason),
            ("time_model", campaign.Models.CampaignTimeModel.GetType().FullName));
        ctx.True("life_death_cycle_enabled", !CampaignOptions.IsLifeDeathCycleDisabled);

        // Fast-forward: scaled with the year by the mod, the vanilla 4 without it (RESEARCH section 25).
        float wantSpeed = float.Parse(ctx.Job.Get("expect_fast_forward", "4"), System.Globalization.CultureInfo.InvariantCulture);
        ctx.Result("fast_forward_multiplier", wantSpeed, campaign.SpeedUpMultiplier, Math.Abs(campaign.SpeedUpMultiplier - wantSpeed) < 0.01f);

        // Start time: the registered model against a fresh default model. Only comparable when the units are the
        // vanilla ones (the default model's formula uses the current units); the phases compare start_hours instead.
        double start = campaign.Models.CampaignTimeModel.CampaignStartTime.ToHours;
        if (!ctx.Job.ExpectMod)
        {
            double vanilla = new DefaultCampaignTimeModel().CampaignStartTime.ToHours;
            ctx.Result("start_time_is_default", vanilla, start, Math.Abs(vanilla - start) < 0.0001);
        }
        ctx.Info("start_hours", start, ("elapsed_days", campaign.Models.CampaignTimeModel.CampaignStartTime.ElapsedDaysUntilNow));

        float maxAge = campaign.Models.AgeModel.MaxAge;
        List<float> ages = campaign.AliveHeroes.Select(h => h.Age).OrderBy(a => a).ToList();
        int outOfRange = ages.Count(a => float.IsNaN(a) || a < 0f || a > maxAge);
        ctx.True("heroes_exist", ages.Count > 100, ("alive", ages.Count));
        ctx.Equal("ages_in_range", 0, outOfRange, ("max_age", maxAge), ("youngest", ages.FirstOrDefault()),
            ("oldest", ages.LastOrDefault()));
        float median = ages.Count == 0 ? 0f : ages[ages.Count / 2];
        ctx.Result("median_age_plausible", "20..55", median, median is >= 20f and <= 55f,
            ("adults", ages.Count(a => a >= 18f)), ("children", ages.Count(a => a < 18f)));
        ctx.Info("main_hero_age", Hero.MainHero.Age);

        if (!ctx.Job.ExpectMod)
            return;
        Dictionary<string, string> status = ModAccess.Status();
        ctx.Info("status", ModAccess.StatusText());
        ctx.Result("mod_reports_year", ctx.Job.ExpectDaysInYear.ToString(),
            status.TryGetValue("days_in_year", out string? d) ? d : null, d == ctx.Job.ExpectDaysInYear.ToString());
        ctx.Result("mod_errors", "0", status.TryGetValue("errors", out string? e) ? e : null, e == "0");
        // No other loaded mod writes the multiplier in this run, so the mod must have scaled it itself.
        ctx.Result("fast_forward_state", "scaled", status.TryGetValue("fast_forward_state", out string? ff) ? ff : null, ff == "scaled",
            ("other_speed_mods", status.TryGetValue("other_speed_mods", out string? others) ? others : null));
        ctx.Info("check_ages", ModAccess.CheckAgesText());
        // A loaded save must have been converted; a new campaign has nothing to convert.
        int converted = ModAccess.StatusInt("converted_on_load");
        if (ctx.Job.LoadSave.Length > 0)
            ctx.True("heroes_converted_on_load", converted > 100, ("converted", converted));
        else
            ctx.Equal("nothing_converted_on_new_campaign", 0, converted);
    }
}
