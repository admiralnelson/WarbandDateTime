using System.Collections;
using System.Reflection;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.CampaignBehaviors;
using TaleWorlds.CampaignSystem.CharacterDevelopment;
using TaleWorlds.CampaignSystem.LogEntries;
using TaleWorlds.CampaignSystem.Settlements;
using WarbandDateTimeTests.Driver;
using WarbandDateTimeTests.Runner;

namespace WarbandDateTimeTests.Tests;

/// <summary>
/// The rules of docs/RESEARCH.md section 28: what the game answers must be the vanilla value in days when the mod
/// keeps it (the default), the long-year value when the rule is set to "calendar", and the plain vanilla value
/// without the mod. Every check goes through the game's own models and behaviours, so it tests the patch as the game
/// reaches it; expected values are recomputed here from the vanilla formulas.
/// <para>Job keys: <c>vanilla_days_in_year</c>, <c>vanilla_days_in_week</c>, <c>rules_variant</c>
/// (<c>default</c>, or <c>calendar</c> for the run with every rule switched over and the pregnancy rules off).</para>
/// </summary>
internal sealed class RulesTest : ITest
{
    public string Name => "rules";
    public TestSetup Setup => TestSetup.Campaign;
    public double TimeoutSeconds => 120;

    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    public IEnumerable<Step> CreateSteps(RunContext ctx)
    {
        yield return Step.Once("rules", () =>
        {
            TimeDriver.Stop(ctx);
            var x = new Expect(ctx);
            ctx.Info("expectation", x.KeepVanilla ? "vanilla day counts" : "current calendar units",
                ("mod", x.Mod), ("variant", x.Variant), ("year", x.Year), ("vanilla_year", x.VanillaYear));
            if (x.Mod)
                CheckAttached(ctx);
            CheckTradeAgreement(ctx, x);
            CheckPersuasionRetry(ctx, x);
            CheckTournaments(ctx, x);
            CheckPregnancyChance(ctx, x);
            CheckPregnancyLength(ctx, x);
        });
    }

    /// <summary>What this phase must show.</summary>
    private sealed class Expect
    {
        public Expect(RunContext ctx)
        {
            Mod = ctx.Job.ExpectMod;
            Variant = ctx.Job.Get("rules_variant", "default");
            Year = CampaignTime.DaysInYear;
            VanillaYear = int.Parse(ctx.Job.Get("vanilla_days_in_year", "84"));
            VanillaWeek = int.Parse(ctx.Job.Get("vanilla_days_in_week", "7"));
            HasStoryMode = ctx.Job.Get("expect_assemblies", "").Contains("StoryMode");
        }

        public bool Mod { get; }
        public string Variant { get; }
        public int Year { get; }
        public int VanillaYear { get; }
        public int VanillaWeek { get; }
        public bool HasStoryMode { get; }

        /// <summary>True when durations must have their vanilla length although the year is longer.</summary>
        public bool KeepVanilla => Mod && Variant == "default";

        /// <summary>Days of the season or year a rule must use.</summary>
        public float SeasonDays => (KeepVanilla ? VanillaYear : Year) / 4f;
        public float YearDays => KeepVanilla ? VanillaYear : Year;
        public int VanillaWeeksInSeason => VanillaYear / 4 / VanillaWeek;

        /// <summary>Whether the pregnancy rules act in this phase.</summary>
        public bool PregnancyRules => Mod && Variant == "default";
    }

    private static void CheckAttached(RunContext ctx)
    {
        Dictionary<string, string> status = ModAccess.Status();
        string Rule(string id) => status.TryGetValue("rule_" + id, out string? v) ? v : "(missing)";
        foreach (string id in new[] { "absoluteYears", "pregnancyChance", "pregnancyLength", "tournaments", "persuasionRetry", "tradeAgreement" })
            ctx.Result("rule_attached_" + id, "on", Rule(id), Rule(id) == "on");
        // The story rule patches StoryMode code, so it exists only when that module is loaded.
        string story = ctx.Job.Get("expect_assemblies", "").Contains("StoryMode") ? "on" : "na";
        ctx.Result("rule_attached_storyTimeLimit", story, Rule("storyTimeLimit"), Rule("storyTimeLimit") == story);
        ctx.Result("rule_problems", "0", status.TryGetValue("rule_problems", out string? p) ? p : null, p == "0");
    }

    private static void CheckTradeAgreement(RunContext ctx, Expect x)
    {
        Kingdom[] kingdoms = Kingdom.All.Where(k => !k.IsEliminated).Take(2).ToArray();
        if (!ctx.True("two_kingdoms", kingdoms.Length == 2))
            return;
        double days = Campaign.Current.Models.TradeAgreementModel.GetTradeAgreementDurationInYears(kingdoms[0], kingdoms[1]).ToDays;
        ctx.Result("trade_agreement_days", x.YearDays, days, Math.Abs(days - x.YearDays) < 0.01);
    }

    private static void CheckPersuasionRetry(RunContext ctx, Expect x)
    {
        // Locked for one season after a failed attempt: just inside it must be locked, just past it must be free.
        CampaignTime inside = CampaignTime.DaysFromNow(-(x.SeasonDays - 1f));
        CampaignTime past = CampaignTime.DaysFromNow(-(x.SeasonDays + 1f));

        var romance = Campaign.Current.GetCampaignBehavior<RomanceCampaignBehavior>();
        if (ctx.True("romance_behaviour", romance != null))
        {
            bool a = romance.IsPersuiasionAttemptInCooldown(inside), b = romance.IsPersuiasionAttemptInCooldown(past);
            ctx.Result("courtship_retry_locked_days", x.SeasonDays, $"locked at -{x.SeasonDays - 1}: {a}, at -{x.SeasonDays + 1}: {b}", a && !b);
        }
        var defection = Campaign.Current.GetCampaignBehavior<LordDefectionCampaignBehavior>();
        if (ctx.True("defection_behaviour", defection != null))
        {
            bool a = defection.IsPersuiasionAttemptInCooldown(inside), b = defection.IsPersuiasionAttemptInCooldown(past);
            ctx.Result("defection_retry_locked_days", x.SeasonDays, $"locked at -{x.SeasonDays - 1}: {a}, at -{x.SeasonDays + 1}: {b}", a && !b);
        }
    }

    private static void CheckTournaments(RunContext ctx, Expect x)
    {
        int weekOfSeason = CampaignTime.Now.GetWeekOfSeason;
        // The week number the rule must use today: modulo the vanilla weeks per season when it keeps the cadence.
        int effective = x.KeepVanilla ? weekOfSeason % x.VanillaWeeksInSeason : weekOfSeason;

        // Through the model: a town whose residue is not today's week gets exactly 0 (DefaultTournamentModel.cs:26).
        int eligible = 0, started = 0, wrong = 0;
        foreach (Town town in Town.AllTowns)
        {
            if (town.Settlement.SiegeEvent != null)
                continue;
            float chance = Campaign.Current.Models.TournamentModel.GetTournamentStartChance(town);
            bool expected = Math.Abs(town.StringId.GetHashCode() % 3) == effective;
            if (expected)
            {
                eligible++;
                if (chance != 0f)
                    started++;
            }
            else if (chance != 0f)
            {
                wrong++;
            }
        }
        ctx.Result("tournament_towns_outside_their_week", 0, wrong, wrong == 0,
            ("week_of_season", weekOfSeason), ("week_used", effective), ("weeks_in_season", CampaignTime.WeeksInSeason));
        // A week number of 3 or more matches no town (the residues are 0..2): that is the unpatched long-season
        // behaviour, expected only when the rule is switched to "calendar". Otherwise towns must be eligible today.
        if (effective < 3)
            ctx.True("tournament_towns_in_their_week", eligible > 0 && started > 0, ("eligible", eligible), ("non_zero_chance", started));
        else
            ctx.Equal("no_town_eligible_in_a_late_week", 0, eligible, ("week_used", effective));

        if (!x.Mod)
            return;
        // The whole season, from the mod's own getter: one digit per day.
        string weeks = ModAccess.Call("TournamentWeeks") ?? "";
        var expectedWeeks = new System.Text.StringBuilder();
        for (int day = 0; day < CampaignTime.DaysInSeason; day++)
        {
            int week = day / CampaignTime.DaysInWeek;
            expectedWeeks.Append((x.KeepVanilla ? week % x.VanillaWeeksInSeason : week) % 10);
        }
        ctx.Result("tournament_week_per_day_of_season", expectedWeeks.ToString(), weeks, weeks == expectedWeeks.ToString());
    }

    /// <summary>DefaultPregnancyModel.GetDailyChanceOfPregnancyForHero recomputed (DefaultPregnancyModel.cs:34-48).</summary>
    private static float VanillaChance(Hero hero)
    {
        int n = hero.Children.Count + 1;
        float tierLimit = 4 + 4 * hero.Clan.Tier;
        int lords = hero.Clan.AliveLords.Count;
        float clanFactor = hero != Hero.MainHero && hero.Spouse != Hero.MainHero ? Math.Min(1f, (2f * tierLimit - lords) / tierLimit) : 1f;
        float chance = (1.2f - (hero.Age - 18f) * 0.04f) / (n * n) * 0.12f * clanFactor;
        if (hero.GetPerkValue(DefaultPerks.Charm.Virile) || hero.Spouse.GetPerkValue(DefaultPerks.Charm.Virile))
            chance *= 1f + DefaultPerks.Charm.Virile.PrimaryBonus;
        return chance;
    }

    private static bool Fertile(Hero h)
        => h.IsFemale && h.IsAlive && h.Spouse != null && h.Spouse.IsAlive && h.Clan != null && h.Age >= 18f && h.Age <= 45f;

    private static void CheckPregnancyChance(RunContext ctx, Expect x)
    {
        float factor = x.PregnancyRules ? (float)x.VanillaYear / x.Year : 1f;
        List<Hero> women = Hero.AllAliveHeroes.Where(Fertile).Take(40).ToList();
        if (!ctx.True("fertile_women_found", women.Count >= 5, ("count", women.Count)))
            return;

        int wrong = 0;
        var examples = new List<string>();
        foreach (Hero woman in women)
        {
            float actual = Campaign.Current.Models.PregnancyModel.GetDailyChanceOfPregnancyForHero(woman);
            float expected = VanillaChance(woman) * factor;
            if (Math.Abs(actual - expected) > Math.Max(1e-6f, Math.Abs(expected) * 1e-4f))
            {
                wrong++;
                if (examples.Count < 5)
                    examples.Add($"{woman.StringId}: expected {expected:0.#####}, got {actual:0.#####}");
            }
        }
        ctx.Result("pregnancy_chance_factor", factor, wrong == 0 ? factor : float.NaN, wrong == 0,
            ("women", women.Count), ("wrong", wrong), ("examples", examples.ToArray()));
    }

    /// <summary>
    /// Makes a woman pregnant, then moves the stored due date into the past and runs the game's delivery check
    /// (PregnancyCampaignBehavior.cs:141). One day past the due date: vanilla delivers, the mod holds it back.
    /// Past the due date by more than the extra days: the mod delivers too.
    /// </summary>
    private static void CheckPregnancyLength(RunContext ctx, Expect x)
    {
        var behaviour = Campaign.Current.GetCampaignBehavior<PregnancyCampaignBehavior>();
        Hero? mother = Hero.AllAliveHeroes.FirstOrDefault(h => Fertile(h) && !h.IsPregnant && h.Clan != Clan.PlayerClan
                                                               && !h.IsPrisoner && h.Spouse.Clan != Clan.PlayerClan);
        if (!ctx.True("pregnancy_subject_found", behaviour != null && mother != null))
            return;

        float vanillaLength = Campaign.Current.Models.PregnancyModel.PregnancyDurationInDays;
        float months = 9f;
        float extra = x.PregnancyRules ? Math.Max(0f, months / 12f * x.Year - vanillaLength) : 0f;
        ctx.Info("pregnancy_length", vanillaLength + extra, ("model_days", vanillaLength), ("extra_days", extra), ("mother", mother!.StringId));
        if (x.Mod)
        {
            float reported = float.Parse(ModAccess.Status().TryGetValue("pregnancy_extra_days", out string? e) ? e : "-1",
                System.Globalization.CultureInfo.InvariantCulture);
            ctx.Result("pregnancy_extra_days", extra, reported, Math.Abs(reported - extra) < 0.01f);
        }

        MakePregnantAction.Apply(mother);
        FieldInfo listField = typeof(PregnancyCampaignBehavior).GetField("_heroPregnancies", Any)
                              ?? throw new MissingFieldException("PregnancyCampaignBehavior._heroPregnancies");
        object? pregnancy = ((IEnumerable)listField.GetValue(behaviour)).Cast<object>()
            .FirstOrDefault(p => ReferenceEquals(p.GetType().GetField("Mother", Any)?.GetValue(p), mother));
        if (!ctx.True("pregnancy_recorded", pregnancy != null && mother.IsPregnant))
            return;
        FieldInfo due = pregnancy!.GetType().GetField("DueDate", Any) ?? throw new MissingFieldException("Pregnancy.DueDate");
        MethodInfo check = typeof(PregnancyCampaignBehavior).GetMethod("CheckOffspringToDeliver", Any, null, new[] { pregnancy.GetType() }, null)
                           ?? throw new MissingMethodException("PregnancyCampaignBehavior.CheckOffspringToDeliver");

        // The stored due date is the vanilla one: conception plus the model's length.
        double storedIn = ((CampaignTime)due.GetValue(pregnancy)).RemainingDaysFromNow;
        ctx.Result("stored_due_date_is_vanilla", vanillaLength, storedIn, Math.Abs(storedIn - vanillaLength) < 0.01);

        // The log entry must outlive the pregnancy: model length + a week + the extra days.
        LogEntry? log = Campaign.Current.LogEntryHistory.GameActionLogs.LastOrDefault(l => l is PregnancyLogEntry p && p.Mother == mother);
        if (ctx.True("pregnancy_log_entry", log != null))
        {
            double keep = log!.KeepInHistoryTime.ToDays, want = vanillaLength + CampaignTime.DaysInWeek + extra;
            ctx.Result("pregnancy_log_kept_days", want, keep, Math.Abs(keep - want) < 0.01);
        }

        // One day overdue by the stored date.
        due.SetValue(pregnancy, CampaignTime.DaysFromNow(-1f));
        check.Invoke(behaviour, new[] { pregnancy });
        bool heldBack = mother.IsPregnant;
        ctx.Result("one_day_past_the_stored_due_date", extra > 1f ? "still pregnant" : "delivered",
            heldBack ? "still pregnant" : "delivered", heldBack == extra > 1f);

        if (heldBack)
        {
            // Past the full length: now it must deliver.
            due.SetValue(pregnancy, CampaignTime.DaysFromNow(-(extra + 1f)));
            check.Invoke(behaviour, new[] { pregnancy });
            ctx.Result("past_the_full_length", "delivered", mother.IsPregnant ? "still pregnant" : "delivered", !mother.IsPregnant);
        }
    }
}
