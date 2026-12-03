using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.SceneInformationPopupTypes;
using TaleWorlds.Localization;
using Debug = TaleWorlds.Library.Debug;

namespace WarbandDateTime.Dates;

/// <summary>
/// Date text (docs/RESEARCH.md sections 6, 11, 12). Three independent parts; each one that cannot be attached
/// leaves the vanilla text in place:
/// <list type="bullet">
/// <item>Prefix on CampaignTime.ToString (CampaignTime.cs:347): the map bar, encyclopedia history lines, the war
/// log and the battle remains menu (section 11.1).</item>
/// <item>Prefix on CampaignSceneNotificationHelper.GetFormalDayAndSeasonText (:124): "the 1st day of Summer" in
/// every scene notification.</item>
/// <item>Transpiler that redirects CampaignTime.GetYear to <see cref="CalendarState.DisplayYear"/> in the methods
/// that print a bare year: the scene notification builders, the obituary and the kingdom creation text
/// (section 11.2). They are found by scanning method bodies, so a notification added by a game update is covered.
/// Birthday generation (HeroHelper) also reads GetYear and is deliberately left alone.</item>
/// </list>
/// </summary>
internal static class DatePatches
{
    public const string HarmonyId = "WarbandDateTime.Dates";
    private const string NotificationNamespace = "TaleWorlds.CampaignSystem.SceneInformationPopupTypes";

    public static bool ToStringPatched { get; private set; }
    public static bool DayTextPatched { get; private set; }
    public static int YearSitesPatched { get; private set; }
    public static int Errors { get; private set; }
    public static List<string> Problems { get; } = new();

    public static void Apply()
    {
        var harmony = new Harmony(HarmonyId);
        Try("CampaignTime.ToString", () =>
        {
            MethodInfo target = AccessTools.Method(typeof(CampaignTime), nameof(CampaignTime.ToString), Type.EmptyTypes)
                                ?? throw new MissingMethodException("CampaignTime.ToString()");
            harmony.Patch(target, prefix: new HarmonyMethod(typeof(DatePatches), nameof(ToStringPrefix)));
            ToStringPatched = true;
        });
        Try("GetFormalDayAndSeasonText", () =>
        {
            MethodInfo target = AccessTools.Method(typeof(CampaignSceneNotificationHelper),
                                    nameof(CampaignSceneNotificationHelper.GetFormalDayAndSeasonText), new[] { typeof(CampaignTime) })
                                ?? throw new MissingMethodException("CampaignSceneNotificationHelper.GetFormalDayAndSeasonText");
            harmony.Patch(target, prefix: new HarmonyMethod(typeof(DatePatches), nameof(DayTextPrefix)));
            DayTextPatched = true;
        });
        Try("GetYear call sites", () =>
        {
            var transpiler = new HarmonyMethod(typeof(DatePatches), nameof(YearTranspiler));
            foreach (MethodBase site in FindYearSites())
            {
                Try("year site " + site.DeclaringType?.Name + "." + site.Name, () =>
                {
                    harmony.Patch(site, transpiler: transpiler);
                    YearSitesPatched++;
                });
            }
        });
        Debug.Print($"{BirthdayStore.LogPrefix} date text: ToString={ToStringPatched}, day text={DayTextPatched}, "
                    + $"year sites={YearSitesPatched}, problems={Problems.Count}");
    }

    private static void Try(string what, Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            Problems.Add(what + ": " + ex.Message);
            Debug.Print($"{BirthdayStore.LogPrefix} date patch failed, vanilla text stays ({what}): {ex.Message}");
        }
    }

    private static bool Active => CalendarState.Ready && DateTimeConfigLoader.Current.DateText && Campaign.Current != null;

    /// <summary>Any failure runs the original, so a bug here can never blank a date on screen.</summary>
    private static bool ToStringPrefix(ref CampaignTime __instance, ref string __result)
    {
        try
        {
            if (!Active)
                return true;
            __result = CalendarState.Format(__instance);
            return false;
        }
        catch (Exception)
        {
            Errors++;
            return true;
        }
    }

    private static bool DayTextPrefix(CampaignTime time, ref TextObject __result)
    {
        try
        {
            if (!Active)
                return true;
            __result = CalendarState.DayAndMonth(time);
            return false;
        }
        catch (Exception)
        {
            Errors++;
            return true;
        }
    }

    private static readonly MethodInfo GetYearGetter = AccessTools.PropertyGetter(typeof(CampaignTime), nameof(CampaignTime.GetYear));
    private static readonly MethodInfo DisplayYearMethod = AccessTools.Method(typeof(CalendarState), nameof(CalendarState.DisplayYear));

    /// <summary>
    /// A struct instance getter takes the address of the struct, and so does a static method with a ref parameter:
    /// only the call target changes.
    /// </summary>
    private static IEnumerable<CodeInstruction> YearTranspiler(IEnumerable<CodeInstruction> instructions)
    {
        foreach (CodeInstruction instruction in instructions)
        {
            if (instruction.Calls(GetYearGetter))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = DisplayYearMethod;
            }
            yield return instruction;
        }
    }

    private static IEnumerable<MethodBase> FindYearSites()
    {
        const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public
                                 | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        var candidates = new List<MethodBase>();

        // Every scene notification builder, in whatever loaded assembly declares one.
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (assembly.IsDynamic)
                continue;
            Type[] types;
            try { types = assembly.GetTypes(); }
            catch (ReflectionTypeLoadException ex) { types = ex.Types.Where(t => t != null).ToArray()!; }
            catch (Exception) { continue; }
            foreach (Type type in types)
            {
                if (type.Namespace != NotificationNamespace)
                    continue;
                candidates.AddRange(type.GetMethods(all));
                candidates.AddRange(type.GetConstructors(all));
            }
        }
        // The two texts outside that namespace (section 6.1).
        candidates.AddRange(typeof(KillCharacterAction).GetMethods(all).Where(m => m.Name == "CreateObituary"));
        candidates.AddRange(typeof(KingdomManager).GetMethods(all).Where(m => m.Name == "CreateKingdom"));

        foreach (MethodBase method in candidates)
        {
            if (method.IsAbstract || method.ContainsGenericParameters || method.GetMethodBody() == null)
                continue;
            bool reads;
            try { reads = PatchProcessor.GetOriginalInstructions(method).Any(i => i.Calls(GetYearGetter)); }
            catch (Exception) { continue; }
            if (reads)
                yield return method;
        }
    }
}
