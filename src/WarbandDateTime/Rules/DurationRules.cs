using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.CampaignBehaviors;
using TaleWorlds.CampaignSystem.GameComponents;

namespace WarbandDateTime.Rules;

// Durations and cadences that keep their vanilla length in days unless their setting says "calendar"
// (docs/RESEARCH.md section 28.2). Each rule swaps one call in one or two vanilla methods for a method of its own
// that looks at the setting when the game calls it.

/// <summary>
/// Tournaments. A town may start one only when <c>hash(town) % 3 == GetWeekOfSeason</c>
/// (DefaultTournamentModel.cs:26). With more than three weeks in a season that can only be true in the first three,
/// so all tournaments start early in a season and none in the rest of it. The swap makes the week count modulo the
/// vanilla weeks per season: every town is eligible 7 days in every 21 again.
/// </summary>
internal sealed class TournamentCadenceRule : CalendarRule
{
    public override string Id => "tournaments";

    protected override void Apply(Harmony harmony)
        => CallSwap.Patch(harmony, RequireMethod(typeof(DefaultTournamentModel), nameof(DefaultTournamentModel.GetTournamentStartChance)),
            (AccessTools.PropertyGetter(typeof(CampaignTime), nameof(CampaignTime.GetWeekOfSeason)),
                AccessTools.Method(typeof(TournamentCadenceRule), nameof(WeekOfSeason))));

    public static int WeekOfSeason(ref CampaignTime time)
        => ActiveRules.Current.Tournaments == RulePolicy.VanillaDays ? VanillaUnits.WeekOfSeason(time) : time.GetWeekOfSeason;
}

/// <summary>
/// Retrying a failed persuasion: courtship (RomanceCampaignBehavior.cs:186) and defection
/// (LordDefectionCampaignBehavior.cs:894) are both locked for one season, 21 days in vanilla.
/// </summary>
internal sealed class PersuasionRetryRule : CalendarRule
{
    public override string Id => "persuasionRetry";

    protected override void Apply(Harmony harmony)
    {
        var swap = (AccessTools.PropertyGetter(typeof(CampaignTime), nameof(CampaignTime.ElapsedSeasonsUntilNow)),
            AccessTools.Method(typeof(PersuasionRetryRule), nameof(ElapsedSeasons)));
        // The method name is the game's own spelling.
        CallSwap.Patch(harmony, RequireMethod(typeof(RomanceCampaignBehavior), "IsPersuiasionAttemptInCooldown"), swap);
        CallSwap.Patch(harmony, RequireMethod(typeof(LordDefectionCampaignBehavior), "IsPersuiasionAttemptInCooldown"), swap);
    }

    public static float ElapsedSeasons(ref CampaignTime since)
        => ActiveRules.Current.PersuasionRetry == RulePolicy.VanillaDays ? VanillaUnits.ElapsedSeasons(since) : since.ElapsedSeasonsUntilNow;
}

/// <summary>Trade agreements between kingdoms last <c>Years(1)</c> (DefaultTradeAgreementModel.cs:280): 84 days in vanilla.</summary>
internal sealed class TradeAgreementRule : CalendarRule
{
    public override string Id => "tradeAgreement";

    protected override void Apply(Harmony harmony)
        => CallSwap.Patch(harmony, RequireMethod(typeof(DefaultTradeAgreementModel), nameof(DefaultTradeAgreementModel.GetTradeAgreementDurationInYears)),
            (AccessTools.Method(typeof(CampaignTime), nameof(CampaignTime.Years), new[] { typeof(float) }),
                AccessTools.Method(typeof(TradeAgreementRule), nameof(Years))));

    public static CampaignTime Years(float years)
        => ActiveRules.Current.TradeAgreement == RulePolicy.VanillaDays ? VanillaUnits.Years(years) : CampaignTime.Years(years);
}

/// <summary>
/// The time limit of the first phase of the story campaign: its start plus <c>Years(20)</c>
/// (StoryMode FirstPhase.cs:42), which is the due date stored in the first-phase quests. Kept at 1,680 days by
/// default, so the due dates mean the same in every mode and after the mod is removed (section 26.3 row 10).
/// Only present when the StoryMode module is loaded.
/// </summary>
internal sealed class StoryTimeLimitRule : CalendarRule
{
    public override string Id => "storyTimeLimit";

    protected override void Apply(Harmony harmony)
    {
        Type? firstPhase = AccessTools.TypeByName("StoryMode.StoryModePhases.FirstPhase");
        if (firstPhase == null)
        {
            NotApplicable = true;
            return;
        }
        var getter = AccessTools.PropertyGetter(firstPhase, "FirstPhaseEndTime")
                     ?? throw new MissingMethodException(firstPhase.FullName, "get_FirstPhaseEndTime");
        CallSwap.Patch(harmony, getter,
            (AccessTools.Method(typeof(CampaignTime), nameof(CampaignTime.Years), new[] { typeof(float) }),
                AccessTools.Method(typeof(StoryTimeLimitRule), nameof(Years))));
    }

    public static CampaignTime Years(float years)
        => ActiveRules.Current.StoryTimeLimit == RulePolicy.VanillaDays ? VanillaUnits.Years(years) : CampaignTime.Years(years);
}
