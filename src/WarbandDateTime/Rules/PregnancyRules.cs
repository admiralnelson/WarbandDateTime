using System.Reflection;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.CampaignBehaviors;
using TaleWorlds.CampaignSystem.GameComponents;
using TaleWorlds.CampaignSystem.LogEntries;

namespace WarbandDateTime.Rules;

/// <summary>
/// The chance of pregnancy is rolled once per day (DefaultPregnancyModel.cs:34-48), and the fertile years have more
/// days when the year is longer: without a correction a mother has 7.9 children with a 168-day year and 10.4 with
/// 364 days, against 6.1 in vanilla (tools/DynastySim). The postfix multiplies the chance by vanilla year / year.
/// </summary>
internal sealed class PregnancyChanceRule : CalendarRule
{
    public override string Id => "pregnancyChance";

    protected override void Apply(Harmony harmony)
        => harmony.Patch(RequireMethod(typeof(DefaultPregnancyModel), nameof(DefaultPregnancyModel.GetDailyChanceOfPregnancyForHero)),
            postfix: new HarmonyMethod(typeof(PregnancyChanceRule), nameof(Postfix)));

    /// <summary>1 with the vanilla year or with the setting off.</summary>
    public static float Factor
        => ActiveRules.Current.ScalePregnancyChance && BirthdayStore.Scaled
            ? (float)BirthdayStore.VanillaDaysInYear / BirthdayStore.CurrentDaysInYear
            : 1f;

    private static void Postfix(ref float __result)
    {
        try
        {
            __result *= Factor;
        }
        catch (Exception)
        {
            // keep the vanilla chance
        }
    }
}

/// <summary>
/// Pregnancy length in calendar months (docs/RESEARCH.md sections 8.4a, 8.4b, 28.2). The game stores a due date
/// (conception + 36 days) and delivers on the first daily tick after it (PregnancyCampaignBehavior.cs:141-170). The
/// stored date is left alone; a prefix holds the delivery back until the extra days have passed. So the save keeps
/// vanilla due dates, and without the mod every pregnancy simply ends on its vanilla date.
/// <para>
/// The "is pregnant" log entry is kept for the pregnancy length plus a week (PregnancyLogEntry.cs:19); a postfix
/// adds the extra days so the entry does not vanish before the birth.
/// </para>
/// </summary>
internal sealed class PregnancyLengthRule : CalendarRule
{
    private static FieldInfo? _dueDate;

    public override string Id => "pregnancyLength";

    protected override void Apply(Harmony harmony)
    {
        const BindingFlags any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        // Section 8.4b: check the shape this patch relies on before touching anything.
        Type pregnancy = typeof(PregnancyCampaignBehavior).GetNestedType("Pregnancy", BindingFlags.Public | BindingFlags.NonPublic)
                         ?? throw new TypeLoadException("PregnancyCampaignBehavior.Pregnancy");
        FieldInfo dueDate = pregnancy.GetField("DueDate", any) ?? throw new MissingFieldException("Pregnancy.DueDate");
        if (dueDate.FieldType != typeof(CampaignTime))
            throw new InvalidOperationException("Pregnancy.DueDate is not a CampaignTime");

        MethodInfo deliver = typeof(PregnancyCampaignBehavior).GetMethod("CheckOffspringToDeliver", any, null, new[] { pregnancy }, null)
                             ?? throw new MissingMethodException("PregnancyCampaignBehavior.CheckOffspringToDeliver(Pregnancy)");
        if (deliver.ReturnType != typeof(void) || deliver.GetParameters()[0].Name != "pregnancy")
            throw new InvalidOperationException("CheckOffspringToDeliver changed its signature");
        List<CodeInstruction> body = PatchProcessor.GetOriginalInstructions(deliver);
        MethodInfo isFuture = AccessTools.PropertyGetter(typeof(CampaignTime), nameof(CampaignTime.IsFuture));
        if (!body.Any(i => i.LoadsField(dueDate, byAddress: true) || i.LoadsField(dueDate)) || !body.Any(i => i.Calls(isFuture)))
            throw new InvalidOperationException("CheckOffspringToDeliver no longer tests DueDate.IsFuture");

        MethodInfo keep = AccessTools.PropertyGetter(typeof(PregnancyLogEntry), nameof(PregnancyLogEntry.KeepInHistoryTime))
                          ?? throw new MissingMethodException("PregnancyLogEntry.get_KeepInHistoryTime");

        _dueDate = dueDate;
        harmony.Patch(deliver, prefix: new HarmonyMethod(typeof(PregnancyLengthRule), nameof(DeliverPrefix)));
        harmony.Patch(keep, postfix: new HarmonyMethod(typeof(PregnancyLengthRule), nameof(KeepPostfix)));
    }

    /// <summary>
    /// Days a delivery is held back after the stored due date: the wanted length minus the model's own length.
    /// 0 when the setting is 0, when there is no campaign, or when the model's length is already longer.
    /// </summary>
    public static float ExtraDays
    {
        get
        {
            Campaign? campaign = Campaign.Current;
            float months = ActiveRules.Current.PregnancyMonths;
            if (campaign == null || months <= 0f)
                return 0f;
            float wanted = months / 12f * CampaignTime.DaysInYear;
            float extra = wanted - campaign.Models.PregnancyModel.PregnancyDurationInDays;
            return extra > 0f ? extra : 0f;
        }
    }

    /// <summary>Returns false (skip the original) while the delivery is not due. Any error lets the original run.</summary>
    private static bool DeliverPrefix(object pregnancy)
    {
        try
        {
            float extra = ExtraDays;
            long? now = GameClock.NowTicks(Campaign.Current);
            if (extra <= 0f || !now.HasValue || _dueDate == null || pregnancy == null)
                return true;
            long due = GameClock.Ticks((CampaignTime)_dueDate.GetValue(pregnancy));
            long held = (long)((double)extra * CalendarState.TicksPerDay);
            return now.Value >= due + held;
        }
        catch (Exception)
        {
            return true;
        }
    }

    private static void KeepPostfix(ref CampaignTime __result)
    {
        try
        {
            float extra = ExtraDays;
            if (extra > 0f)
                __result += CampaignTime.Days(extra);
        }
        catch (Exception)
        {
            // keep the vanilla retention
        }
    }
}
