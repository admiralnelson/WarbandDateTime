using TaleWorlds.CampaignSystem;
using WarbandDateTimeTests.Driver;
using WarbandDateTimeTests.Runner;

namespace WarbandDateTimeTests.Tests;

/// <summary>
/// Runs the campaign for one game day and checks that every living hero aged 1 / DaysInYear years: a 364th of a year
/// with the mod, an 84th without it. This is the behaviour the year length exists for.
/// </summary>
internal sealed class AgeingRateTest : ITest
{
    public const double Hours = 24;

    public string Name => "ageing_rate";
    public TestSetup Setup => TestSetup.Campaign;
    public double TimeoutSeconds => 400;

    public IEnumerable<Step> CreateSteps(RunContext ctx)
    {
        var before = new Dictionary<string, float>(StringComparer.Ordinal);
        double startHours = 0;
        var realClock = new System.Diagnostics.Stopwatch();

        yield return Step.Once("snapshot", () =>
        {
            TimeDriver.Stop(ctx);
            startHours = CampaignTime.Now.ToHours;
            foreach (Hero hero in Campaign.Current.AliveHeroes)
                before[hero.StringId] = hero.Age;
            realClock.Restart();
        });
        yield return TimeDriver.Advance(ctx, Hours, 300);
        yield return Step.Once("assert", () =>
        {
            realClock.Stop();
            double days = (CampaignTime.Now.ToHours - startHours) / CampaignTime.HoursInDay;
            // One game day is 80 real seconds at 1x (RESEARCH section 1.4), so 80 / multiplier at fast-forward. The
            // band is wide: frames and the first hourly ticks after a load are not even.
            double perDay = realClock.Elapsed.TotalSeconds / days;
            double wantPerDay = 80.0 / Campaign.Current.SpeedUpMultiplier;
            // Informational: real time also depends on the machine and on anything that holds the map clock (a map
            // notification, another party engaging the player), so it is not a pass condition. The multiplier itself
            // is asserted in year_units.
            ctx.Info("real_seconds_per_game_day", Math.Round(perDay, 1), ("in_theory", Math.Round(wantPerDay, 1)),
                ("multiplier", Campaign.Current.SpeedUpMultiplier), ("mode_resets", TimeDriver.LastModeResets));
            float expected = (float)(days / ctx.Job.ExpectDaysInYear);
            // Ages are single precision around 30 to 100 years, so allow a few units in the last place.
            const float tolerance = 0.0005f;

            int compared = 0, wrong = 0;
            float worst = 0f;
            var examples = new List<string>();
            foreach (Hero hero in Campaign.Current.AliveHeroes)
            {
                if (!before.TryGetValue(hero.StringId, out float was))
                    continue;   // born during the day
                compared++;
                float gained = hero.Age - was;
                float off = Math.Abs(gained - expected);
                worst = Math.Max(worst, off);
                if (off > tolerance)
                {
                    wrong++;
                    if (examples.Count < 10)
                        examples.Add($"{hero.StringId}: +{gained:0.#####}");
                }
            }
            ctx.Result("age_gained_per_day", expected, Hero.MainHero.Age - before[Hero.MainHero.StringId],
                Math.Abs(Hero.MainHero.Age - before[Hero.MainHero.StringId] - expected) <= tolerance,
                ("game_days", days), ("days_in_year", ctx.Job.ExpectDaysInYear));
            ctx.Result("all_heroes_age_at_that_rate", 0, wrong, wrong == 0 && compared > 100,
                ("compared", compared), ("worst_off_years", worst), ("examples", examples.ToArray()));
        });
    }
}
