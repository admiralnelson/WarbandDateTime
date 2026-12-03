using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Serialization;

namespace WarbandDateTime.Settings;

/// <summary>What a rule does when the year is longer than the vanilla one (docs/RESEARCH.md section 28.2).</summary>
[JsonConverter(typeof(StringEnumConverter), typeof(CamelCaseNamingStrategy))]
internal enum RulePolicy
{
    /// <summary>Keep the vanilla length in days: a season is 21 days, a year 84.</summary>
    VanillaDays,
    /// <summary>A season is the long season, a year the long year.</summary>
    Calendar,
}

/// <summary>The rule values in effect. Built by <see cref="ActiveRules"/>; rules read it every time they run.</summary>
internal sealed class RuleSettings
{
    /// <summary>Multiply the daily pregnancy chance by vanilla year / year, so a mother has as many children as in vanilla.</summary>
    public bool ScalePregnancyChance { get; set; } = true;

    /// <summary>Pregnancy length in calendar months. 0 keeps the vanilla length in days.</summary>
    public float PregnancyMonths { get; set; } = 9f;

    public RulePolicy Tournaments { get; set; } = RulePolicy.VanillaDays;
    public RulePolicy PersuasionRetry { get; set; } = RulePolicy.VanillaDays;
    public RulePolicy TradeAgreement { get; set; } = RulePolicy.VanillaDays;
    public RulePolicy StoryTimeLimit { get; set; } = RulePolicy.VanillaDays;

    public RuleSettings Clone() => (RuleSettings)MemberwiseClone();
}

/// <summary>
/// A partial set of rule values: only what is set replaces the layer below. The "rules" object of the settings file
/// is one; the public API will add more at run time.
/// </summary>
internal sealed class RuleOverrides
{
    [JsonProperty("scalePregnancyChance")] public bool? ScalePregnancyChance { get; set; }
    [JsonProperty("pregnancyMonths")] public float? PregnancyMonths { get; set; }
    [JsonProperty("tournaments")] public RulePolicy? Tournaments { get; set; }
    [JsonProperty("persuasionRetry")] public RulePolicy? PersuasionRetry { get; set; }
    [JsonProperty("tradeAgreement")] public RulePolicy? TradeAgreement { get; set; }
    [JsonProperty("storyTimeLimit")] public RulePolicy? StoryTimeLimit { get; set; }

    public void ApplyTo(RuleSettings target)
    {
        if (ScalePregnancyChance.HasValue) target.ScalePregnancyChance = ScalePregnancyChance.Value;
        if (PregnancyMonths.HasValue) target.PregnancyMonths = PregnancyMonths.Value;
        if (Tournaments.HasValue) target.Tournaments = Tournaments.Value;
        if (PersuasionRetry.HasValue) target.PersuasionRetry = PersuasionRetry.Value;
        if (TradeAgreement.HasValue) target.TradeAgreement = TradeAgreement.Value;
        if (StoryTimeLimit.HasValue) target.StoryTimeLimit = StoryTimeLimit.Value;
    }
}

/// <summary>
/// The rule values in effect, in three layers (section 28): the defaults of the mode preset, then the "rules" object
/// of the settings file, then overrides set at run time in ascending priority. Nothing here is saved.
/// </summary>
internal static class ActiveRules
{
    private static readonly List<(int Priority, string Owner, RuleOverrides Values)> Runtime = new();
    private static RuleSettings? _cached;

    public static RuleSettings Current => _cached ??= Build(DateTimeConfigLoader.Current, Runtime.Select(r => r.Values));

    /// <summary>Game-free composition, so the layering can be unit tested.</summary>
    public static RuleSettings Build(DateTimeConfig config, IEnumerable<RuleOverrides> runtimeInPriorityOrder)
    {
        RuleSettings settings = config.Preset.Rules.Clone();
        config.Rules.ApplyTo(settings);
        foreach (RuleOverrides layer in runtimeInPriorityOrder)
            layer.ApplyTo(settings);
        if (float.IsNaN(settings.PregnancyMonths) || settings.PregnancyMonths < 0f || settings.PregnancyMonths > 120f)
            settings.PregnancyMonths = new RuleSettings().PregnancyMonths;
        return settings;
    }

    /// <summary>Adds or replaces the run-time layer of one owner. For the public API (section 28.4).</summary>
    public static void SetRuntime(string owner, RuleOverrides values, int priority)
    {
        Runtime.RemoveAll(r => r.Owner == owner);
        Runtime.Add((priority, owner, values));
        Runtime.Sort((a, b) => a.Priority.CompareTo(b.Priority));
        _cached = null;
    }

    public static void ClearRuntime(string owner)
    {
        if (Runtime.RemoveAll(r => r.Owner == owner) > 0)
            _cached = null;
    }

    /// <summary>Call after the settings file was (re)loaded.</summary>
    public static void Invalidate() => _cached = null;
}
