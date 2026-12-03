using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.CampaignBehaviors;
using Debug = TaleWorlds.Library.Debug;

namespace WarbandDateTime;

/// <summary>
/// Game code that builds an absolute time from a year number, such as <c>CampaignTime.Years(1080)</c>
/// (docs/RESEARCH.md section 24). The number is a year of the unmodded calendar; with a longer year the same call
/// lands centuries after the campaign start. Found in game: the backstory log entries written when a campaign is
/// created (BackstoryCampaignBehavior.cs:25-49, dated 1075 and 1080) and one NavalDLC quest
/// (FreeTheSeaHoundsCaptivesQuest.cs:1012, Years(999)).
/// <para>
/// In those methods the calls to CampaignTime.Years and CampaignTime.Weeks are redirected to the same factories
/// with the vanilla unit sizes, so the tick they produce is the one the unmodded game produces. That keeps the rule
/// that a save holds the ticks vanilla would hold.
/// </para>
/// </summary>
internal static class AbsoluteYearPatches
{
    public const string HarmonyId = "WarbandDateTime.AbsoluteYears";

    public static int MethodsPatched { get; private set; }
    public static List<string> Problems { get; } = new();

    private static readonly MethodInfo YearsFactory = AccessTools.Method(typeof(CampaignTime), nameof(CampaignTime.Years), new[] { typeof(float) });
    private static readonly MethodInfo WeeksFactory = AccessTools.Method(typeof(CampaignTime), nameof(CampaignTime.Weeks), new[] { typeof(float) });
    private static readonly MethodInfo VanillaYears = AccessTools.Method(typeof(AbsoluteYearPatches), nameof(YearsInVanillaUnits));
    private static readonly MethodInfo VanillaWeeks = AccessTools.Method(typeof(AbsoluteYearPatches), nameof(WeeksInVanillaUnits));

    public static void Apply()
    {
        var harmony = new Harmony(HarmonyId);
        var transpiler = new HarmonyMethod(typeof(AbsoluteYearPatches), nameof(Transpiler));

        Patch(harmony, transpiler, typeof(BackstoryCampaignBehavior), "OnNewGameCreated", required: true);
        // Only present with NavalDLC; its assembly is loaded before this module's OnSubModuleLoad when it is active.
        Type? navalQuest = AccessTools.TypeByName("NavalDLC.Storyline.Quests.FreeTheSeaHoundsCaptivesQuest");
        if (navalQuest != null)
            Patch(harmony, transpiler, navalQuest, "CreateSeaHoundParty", required: true);

        Debug.Print($"{BirthdayStore.LogPrefix} absolute year call sites: {MethodsPatched} methods, problems={Problems.Count}");
    }

    private static void Patch(Harmony harmony, HarmonyMethod transpiler, Type type, string name, bool required)
    {
        try
        {
            MethodInfo method = AccessTools.Method(type, name)
                                ?? throw new MissingMethodException(type.FullName, name);
            bool uses = PatchProcessor.GetOriginalInstructions(method).Any(i => i.Calls(YearsFactory) || i.Calls(WeeksFactory));
            if (!uses)
                throw new InvalidOperationException("no call to CampaignTime.Years or Weeks any more");
            harmony.Patch(method, transpiler: transpiler);
            MethodsPatched++;
        }
        catch (Exception ex)
        {
            if (required)
                Problems.Add($"{type.Name}.{name}: {ex.Message}");
            Debug.Print($"{BirthdayStore.LogPrefix} absolute year patch failed ({type.Name}.{name}): {ex.Message}");
        }
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        foreach (CodeInstruction instruction in instructions)
        {
            if (instruction.Calls(YearsFactory))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = VanillaYears;
            }
            else if (instruction.Calls(WeeksFactory))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = VanillaWeeks;
            }
            yield return instruction;
        }
    }

    /// <summary>CampaignTime.Years as the unmodded game computes it (CampaignTime.cs:322): single precision, truncated.</summary>
    public static CampaignTime YearsInVanillaUnits(float years)
    {
        if (!BirthdayStore.Scaled || CalendarState.TicksPerDay <= 0)
            return CampaignTime.Years(years);
        long ticksPerYear = BirthdayStore.VanillaDaysInYear * CalendarState.TicksPerDay;
        return GameClock.Time((long)(years * (float)ticksPerYear));
    }

    /// <summary>CampaignTime.Weeks with the unmodded week length (3 days in Fast mode, where the mod uses 4).</summary>
    public static CampaignTime WeeksInVanillaUnits(float weeks)
    {
        if (!BirthdayStore.Scaled || CalendarState.TicksPerDay <= 0 || BirthdayStore.VanillaDaysInWeek <= 0)
            return CampaignTime.Weeks(weeks);
        long ticksPerWeek = BirthdayStore.VanillaDaysInWeek * CalendarState.TicksPerDay;
        return GameClock.Time((long)(weeks * (float)ticksPerWeek));
    }
}
