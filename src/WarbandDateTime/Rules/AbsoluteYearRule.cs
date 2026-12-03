using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.CampaignBehaviors;

namespace WarbandDateTime.Rules;

/// <summary>
/// Game code that builds an absolute time from a year number of the vanilla calendar, such as
/// <c>CampaignTime.Years(1080)</c> (docs/RESEARCH.md section 24.1). With a longer year the same call lands centuries
/// after the campaign start. Found in game: the backstory log entries written when a campaign is created
/// (BackstoryCampaignBehavior.cs:25-49) and one NavalDLC quest (FreeTheSeaHoundsCaptivesQuest.cs:1012).
/// Always on: the result is the tick the unmodded game produces, which is what a save must hold.
/// </summary>
internal sealed class AbsoluteYearRule : CalendarRule
{
    public override string Id => "absoluteYears";

    /// <summary>Methods patched: 1, or 2 with NavalDLC loaded.</summary>
    public int MethodsPatched { get; private set; }

    protected override void Apply(Harmony harmony)
    {
        var years = (AccessTools.Method(typeof(CampaignTime), nameof(CampaignTime.Years), new[] { typeof(float) }),
            AccessTools.Method(typeof(VanillaUnits), nameof(VanillaUnits.Years)));
        var weeks = (AccessTools.Method(typeof(CampaignTime), nameof(CampaignTime.Weeks), new[] { typeof(float) }),
            AccessTools.Method(typeof(VanillaUnits), nameof(VanillaUnits.Weeks)));

        CallSwap.Patch(harmony, RequireMethod(typeof(BackstoryCampaignBehavior), "OnNewGameCreated"), years, weeks);
        MethodsPatched++;

        // Only present with NavalDLC; its assembly is loaded before this module's OnSubModuleLoad when it is active.
        Type? navalQuest = AccessTools.TypeByName("NavalDLC.Storyline.Quests.FreeTheSeaHoundsCaptivesQuest");
        if (navalQuest != null)
        {
            CallSwap.Patch(harmony, RequireMethod(navalQuest, "CreateSeaHoundParty"), years, weeks);
            MethodsPatched++;
        }
    }
}
