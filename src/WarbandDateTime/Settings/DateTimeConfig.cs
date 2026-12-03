using Newtonsoft.Json;

namespace WarbandDateTime.Settings;

/// <summary>Week and season length of one acceleration mode. The year is DaysInWeek * WeeksInSeason * 4 days.</summary>
internal sealed class YearShape
{
    public YearShape() { }

    public YearShape(int daysInWeek, int weeksInSeason)
    {
        DaysInWeek = daysInWeek;
        WeeksInSeason = weeksInSeason;
    }

    // Settable: Newtonsoft fills the existing default instance, so a missing key keeps its default.
    [JsonProperty("daysInWeek")] public int DaysInWeek { get; set; }
    [JsonProperty("weeksInSeason")] public int WeeksInSeason { get; set; }

    [JsonIgnore] public int DaysInYear => DaysInWeek * WeeksInSeason * 4;

    public bool IsValid => DaysInWeek is >= 1 and <= 100 && WeeksInSeason is >= 1 and <= 100;
}

/// <summary>
/// The settings file (docs/RESEARCH.md sections 20, 21, 25, 26, 28). The defaults live here and in
/// <see cref="ModePreset"/>; Module/warbanddatetime.json restates them.
/// </summary>
internal sealed class DateTimeConfig
{
    public const string FileName = "warbanddatetime.json";
    public const string ModeFun = ModePreset.FunName, ModeCanonical = ModePreset.CanonicalName,
        ModeVanilla = ModePreset.VanillaName, ModeCustom = ModePreset.CustomName;

    /// <summary>Year preset: fun, canonical, vanilla or custom (<see cref="ModePreset"/>).</summary>
    [JsonProperty("mode")] public string Mode { get; set; } = ModeFun;

    /// <summary>When false the mod leaves the year length alone, whatever the mode says.</summary>
    [JsonProperty("longYear")] public bool LongYear { get; set; } = true;

    /// <summary>When false the vanilla "Summer 1, 1084" text stays.</summary>
    [JsonProperty("dateText")] public bool DateText { get; set; } = true;

    /// <summary>Text after the year. Empty hides it.</summary>
    [JsonProperty("era")] public string Era { get; set; } = "AD";

    /// <summary>Text after a year before year 1.</summary>
    [JsonProperty("eraBefore")] public string EraBefore { get; set; } = "BC";

    /// <summary>
    /// Raise the fast-forward speed with the year length, so a calendar year takes the real time it takes in the
    /// unmodded game. Skipped when another mod controls the speed.
    /// </summary>
    [JsonProperty("scaleFastForward")] public bool ScaleFastForward { get; set; } = true;

    /// <summary>Upper limit of the fast-forward multiplier. 15 is the limit of the game's own console command.</summary>
    [JsonProperty("maxFastForward")] public float MaxFastForward { get; set; } = 15f;

    /// <summary>Rule values that replace the defaults of the mode (section 28.3). Only the keys that are present.</summary>
    [JsonProperty("rules")] public RuleOverrides Rules { get; set; } = new();

    /// <summary>Mode custom, normal acceleration. Default 7 x 13 x 4 = 364 days.</summary>
    [JsonProperty("normal")] public YearShape Normal { get; set; } = new(7, 13);

    /// <summary>Mode custom, Fast acceleration. Default 3 x 8 x 4 = 96 days.</summary>
    [JsonProperty("fast")] public YearShape Fast { get; set; } = new(3, 8);

    /// <summary>The preset the mode names.</summary>
    [JsonIgnore]
    public ModePreset Preset
    {
        get
        {
            switch (Mode)
            {
                case ModeFun: return ModePreset.Fun;
                case ModeCanonical: return ModePreset.Canonical;
                case ModeVanilla: return ModePreset.Vanilla;
                default: return ModePreset.Custom(Normal, Fast);
            }
        }
    }

    /// <summary>True when the mod replaces the year length for campaigns.</summary>
    [JsonIgnore] public bool UsesLongYear => LongYear && Mode != ModeVanilla;

    /// <summary>Week and season length for the mode, in normal or Fast acceleration.</summary>
    public YearShape ShapeFor(bool fastAcceleration) => Preset.ShapeFor(fastAcceleration);
}

internal static class DateTimeConfigLoader
{
    private static DateTimeConfig _current = new();

    public static DateTimeConfig Current
    {
        get => _current;
        internal set
        {
            _current = value;
            ActiveRules.Invalidate();
        }
    }

    public static string? LoadedPath { get; private set; }
    public static IReadOnlyList<string> Warnings { get; private set; } = Array.Empty<string>();

    /// <summary>Reads the file next to the module's SubModule.xml. Never throws; a bad file gives the defaults.</summary>
    public static void Load()
    {
        var warnings = new List<string>();
        try
        {
            // <module>\bin\Win64_Shipping_Client\WarbandDateTime.dll -> <module>
            string dll = typeof(DateTimeConfigLoader).Assembly.Location;
            string? moduleDir = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(dll)));
            string path = Path.Combine(moduleDir ?? ".", DateTimeConfig.FileName);
            if (File.Exists(path))
            {
                Current = Parse(File.ReadAllText(path), warnings);
                LoadedPath = path;
            }
            else
            {
                warnings.Add($"{path} not found; using defaults");
            }
        }
        catch (Exception ex)
        {
            Current = new DateTimeConfig();
            warnings.Add("config load failed, using defaults: " + ex.Message);
        }
        Warnings = warnings;
    }

    /// <summary>Game-free parser, so it can be unit tested. Invalid parts fall back to their defaults.</summary>
    public static DateTimeConfig Parse(string json, List<string> warnings)
    {
        var defaults = new DateTimeConfig();
        DateTimeConfig? parsed;
        try
        {
            parsed = JsonConvert.DeserializeObject<DateTimeConfig>(json);
        }
        catch (JsonException ex)
        {
            // Also a rule policy that is neither "vanillaDays" nor "calendar" ends here.
            warnings.Add("config is not valid, using defaults: " + ex.Message);
            return defaults;
        }
        if (parsed == null)
            return defaults;

        string mode = (parsed.Mode ?? "").Trim().ToLowerInvariant();
        if (!ModePreset.IsKnownName(mode))
        {
            warnings.Add("mode '" + parsed.Mode + "' is not fun, canonical, vanilla or custom; using " + defaults.Mode);
            mode = defaults.Mode;
        }
        parsed.Mode = mode;

        if (parsed.Normal == null || !parsed.Normal.IsValid)
        {
            warnings.Add("normal: daysInWeek and weeksInSeason must be 1..100; using the default");
            parsed.Normal = defaults.Normal;
        }
        if (parsed.Fast == null || !parsed.Fast.IsValid)
        {
            warnings.Add("fast: daysInWeek and weeksInSeason must be 1..100; using the default");
            parsed.Fast = defaults.Fast;
        }
        if (float.IsNaN(parsed.MaxFastForward) || parsed.MaxFastForward < FastForwardMath.VanillaMultiplier || parsed.MaxFastForward > 128f)
        {
            warnings.Add("maxFastForward must be 4..128; using the default");
            parsed.MaxFastForward = defaults.MaxFastForward;
        }
        parsed.Rules ??= new RuleOverrides();
        if (parsed.Rules.PregnancyMonths is { } months && (float.IsNaN(months) || months < 0f || months > 120f))
        {
            warnings.Add("rules.pregnancyMonths must be 0..120; using the default of the mode");
            parsed.Rules.PregnancyMonths = null;
        }
        parsed.Era ??= "";
        parsed.EraBefore ??= "";
        return parsed;
    }
}
