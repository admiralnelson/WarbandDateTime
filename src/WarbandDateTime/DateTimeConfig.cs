using Newtonsoft.Json;

namespace WarbandDateTime;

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

    public bool IsValid => DaysInWeek is >= 1 and <= 100 && WeeksInSeason is >= 1 and <= 100;
}

/// <summary>
/// Settings (docs/RESEARCH.md sections 20-21). The defaults live here; Module/warbanddatetime.json restates them.
/// </summary>
internal sealed class DateTimeConfig
{
    public const string FileName = "warbanddatetime.json";

    /// <summary>When false the mod leaves the year length alone.</summary>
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

    /// <summary>Normal acceleration: 7 x 13 x 4 = 364 days.</summary>
    [JsonProperty("normal")] public YearShape Normal { get; set; } = new(7, 13);

    /// <summary>Fast acceleration: 4 x 6 x 4 = 96 days.</summary>
    [JsonProperty("fast")] public YearShape Fast { get; set; } = new(4, 6);
}

internal static class DateTimeConfigLoader
{
    public static DateTimeConfig Current { get; internal set; } = new();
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
            warnings.Add("config is not valid JSON, using defaults: " + ex.Message);
            return defaults;
        }
        if (parsed == null)
            return defaults;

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
        parsed.Era ??= "";
        parsed.EraBefore ??= "";
        return parsed;
    }
}
