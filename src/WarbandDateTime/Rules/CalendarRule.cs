using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Debug = TaleWorlds.Library.Debug;

namespace WarbandDateTime.Rules;

/// <summary>
/// One game rule that depends on the length of the week, season or year (docs/RESEARCH.md sections 26.3, 28).
/// A rule attaches its Harmony patches once, when the module loads, and reads <see cref="ActiveRules.Current"/> each
/// time the game calls it, so its setting can change during a session. A rule that cannot attach leaves the vanilla
/// behaviour in place and records why.
/// </summary>
internal abstract class CalendarRule
{
    /// <summary>Short name for the status command and the logs.</summary>
    public abstract string Id { get; }

    /// <summary>True once every patch of the rule is in place.</summary>
    public bool Attached { get; private set; }

    /// <summary>True when the code the rule changes is not loaded (a module that is not active). Not a problem.</summary>
    public bool NotApplicable { get; protected set; }

    /// <summary>Why the rule is not attached although its target is loaded.</summary>
    public string? Problem { get; private set; }

    public void Attach(Harmony harmony)
    {
        try
        {
            Apply(harmony);
            Attached = !NotApplicable;
        }
        catch (Exception ex)
        {
            Problem = ex.Message;
            Debug.Print($"{BirthdayStore.LogPrefix} rule '{Id}' not attached, the vanilla behaviour stays: {ex.Message}");
        }
    }

    /// <summary>Attaches the patches, sets <see cref="NotApplicable"/>, or throws with the reason.</summary>
    protected abstract void Apply(Harmony harmony);

    protected static MethodInfo RequireMethod(Type type, string name, Type[]? parameters = null)
        => AccessTools.Method(type, name, parameters) ?? throw new MissingMethodException(type.FullName, name);
}

/// <summary>
/// The call swap of section 28.1: inside one method, calls to one member are replaced by calls to a static method
/// with a matching signature. A struct instance getter takes the address of the struct, and so does a static method
/// with a <c>ref</c> parameter, so only the call target changes.
/// </summary>
internal static class CallSwap
{
    private static readonly Dictionary<MethodBase, List<(MethodInfo From, MethodInfo To)>> Swaps = new();

    /// <summary>
    /// Patches <paramref name="target"/>. Throws when the method no longer calls any of the members: a game update
    /// then changed the rule and the patch would silently do nothing.
    /// </summary>
    public static void Patch(Harmony harmony, MethodBase target, params (MethodInfo From, MethodInfo To)[] swaps)
    {
        if (swaps.Any(s => s.From == null || s.To == null))
            throw new MissingMethodException("a call swap for " + target.Name + " names a member that does not exist");
        List<CodeInstruction> body = PatchProcessor.GetOriginalInstructions(target);
        if (!swaps.Any(s => body.Any(i => i.Calls(s.From))))
            throw new InvalidOperationException(target.DeclaringType?.Name + "." + target.Name + " no longer calls "
                                                + string.Join(" or ", swaps.Select(s => s.From.Name)));
        if (!Swaps.TryGetValue(target, out var list))
            Swaps[target] = list = new List<(MethodInfo, MethodInfo)>();
        list.AddRange(swaps);
        harmony.Patch(target, transpiler: new HarmonyMethod(typeof(CallSwap), nameof(Transpiler)));
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
    {
        Swaps.TryGetValue(original, out var swaps);
        foreach (CodeInstruction instruction in instructions)
        {
            if (swaps != null)
            {
                foreach (var (from, to) in swaps)
                {
                    if (!instruction.Calls(from))
                        continue;
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = to;
                    break;
                }
            }
            yield return instruction;
        }
    }
}

/// <summary>All rules, attached together when the module loads.</summary>
internal static class RuleRegistry
{
    public const string HarmonyId = "WarbandDateTime.Rules";

    public static IReadOnlyList<CalendarRule> All { get; } = new CalendarRule[]
    {
        new AbsoluteYearRule(),
        new PregnancyChanceRule(),
        new PregnancyLengthRule(),
        new TournamentCadenceRule(),
        new PersuasionRetryRule(),
        new TradeAgreementRule(),
        new StoryTimeLimitRule(),
    };

    public static void AttachAll()
    {
        var harmony = new Harmony(HarmonyId);
        foreach (CalendarRule rule in All)
            rule.Attach(harmony);
        Debug.Print($"{BirthdayStore.LogPrefix} rules: "
                    + string.Join(", ", All.Select(r => r.Id + "=" + (r.Attached ? "on" : r.NotApplicable ? "n/a" : "FAILED"))));
    }

    public static T Get<T>() where T : CalendarRule => All.OfType<T>().First();
}
