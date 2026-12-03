namespace WarbandDateTime.Modes;

/// <summary>
/// A mode is data: the year shape for normal and Fast acceleration, and the rule values it starts from
/// (docs/RESEARCH.md sections 26.1, 28). The week keeps its vanilla length in every preset (7 days, 3 in Fast
/// acceleration mode); only the number of weeks per season changes, so nothing that runs weekly is affected.
/// </summary>
internal sealed class ModePreset
{
    public const string FunName = "fun", CanonicalName = "canonical", VanillaName = "vanilla", CustomName = "custom";

    private ModePreset(string name, YearShape normal, YearShape fast, RuleSettings rules)
    {
        Name = name;
        Normal = normal;
        Fast = fast;
        Rules = rules;
    }

    public string Name { get; }

    /// <summary>Normal acceleration.</summary>
    public YearShape Normal { get; }

    /// <summary>Fast acceleration mode.</summary>
    public YearShape Fast { get; }

    /// <summary>The bottom layer of the rule values; the settings file and the API override single values.</summary>
    public RuleSettings Rules { get; }

    public YearShape ShapeFor(bool fastAcceleration) => fastAcceleration ? Fast : Normal;

    /// <summary>168-day year, 14-day months: twice vanilla. 48 days and 4-day months in Fast mode.</summary>
    public static ModePreset Fun { get; } = new(FunName, new YearShape(7, 6), new YearShape(3, 4), new RuleSettings());

    /// <summary>364-day year, real month lengths. 96 days and 8-day months in Fast mode. Meant for large maps.</summary>
    public static ModePreset Canonical { get; } = new(CanonicalName, new YearShape(7, 13), new YearShape(3, 8), new RuleSettings());

    /// <summary>The game's own year (84 days, 24 in Fast mode). Only the date text and the rules apply.</summary>
    public static ModePreset Vanilla { get; } = new(VanillaName, new YearShape(7, 3), new YearShape(3, 2), new RuleSettings());

    /// <summary>A preset from the "normal" and "fast" values of the settings file.</summary>
    public static ModePreset Custom(YearShape normal, YearShape fast) => new(CustomName, normal, fast, new RuleSettings());

    public static bool IsKnownName(string name)
        => name == FunName || name == CanonicalName || name == VanillaName || name == CustomName;
}
