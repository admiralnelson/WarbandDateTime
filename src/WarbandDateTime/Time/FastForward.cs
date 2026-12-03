using System.Reflection;
using TaleWorlds.CampaignSystem;
using Debug = TaleWorlds.Library.Debug;

namespace WarbandDateTime.Time;

/// <summary>
/// Scales the fast-forward speed with the year length (docs/RESEARCH.md section 25), so a calendar year takes the
/// same real time at fast-forward as in the unmodded game. Campaign.SpeedUpMultiplier is a public property that is
/// not saved and is reset to 4 for every campaign (Campaign.cs:377, 610); nothing is patched.
/// <para>
/// The mod steps aside when anything else controls that property: another loaded mod that writes it (for example
/// Better Time, which sets it from its buttons and hotkeys), or a value that is already not 4.
/// </para>
/// </summary>
internal static class FastForward
{
    private static List<string>? _otherWriters;

    /// <summary>What happened for the running campaign; shown by warbanddatetime.status.</summary>
    public static string State { get; private set; } = "not_run";
    public static float Applied { get; private set; }
    public static IReadOnlyList<string> OtherWriters => _otherWriters ?? (IReadOnlyList<string>)Array.Empty<string>();

    /// <summary>Called when the campaign's time units are set, for new and loaded campaigns.</summary>
    public static void Apply(Campaign campaign, int vanillaDaysInYear, int daysInYear)
    {
        try
        {
            Applied = 0f;
            DateTimeConfig config = DateTimeConfigLoader.Current;
            if (!config.ScaleFastForward)
            {
                State = "off_in_config";
                return;
            }
            float target = FastForwardMath.Target(vanillaDaysInYear, daysInYear, config.MaxFastForward);
            if (target <= FastForwardMath.VanillaMultiplier)
            {
                State = "vanilla_year";
                return;
            }
            _otherWriters ??= FindOtherWriters();
            if (_otherWriters.Count > 0)
            {
                State = "other_mod";
                Debug.Print($"{BirthdayStore.LogPrefix} fast-forward left alone: {string.Join(", ", _otherWriters)} sets Campaign.SpeedUpMultiplier");
                return;
            }
            if (Math.Abs(campaign.SpeedUpMultiplier - FastForwardMath.VanillaMultiplier) > 0.001f)
            {
                State = "already_changed";
                Debug.Print($"{BirthdayStore.LogPrefix} fast-forward left alone: it is already {campaign.SpeedUpMultiplier}");
                return;
            }
            campaign.SpeedUpMultiplier = target;
            Applied = target;
            State = "scaled";
            Debug.Print($"{BirthdayStore.LogPrefix} fast-forward multiplier {target} (year {daysInYear} days, vanilla {vanillaDaysInYear})");
        }
        catch (Exception ex)
        {
            State = "error";
            Debug.Print($"{BirthdayStore.LogPrefix} fast-forward scaling failed, vanilla speed stays: {ex.Message}");
        }
    }

    /// <summary>
    /// Loaded assemblies, other than the game's and this mod's, whose image names the setter. Checked once per game
    /// session: the set of loaded modules cannot change while the game runs.
    /// </summary>
    private static List<string> FindOtherWriters()
    {
        var found = new List<string>();
        Assembly self = typeof(FastForward).Assembly;
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            try
            {
                if (assembly == self || assembly.IsDynamic || assembly.GlobalAssemblyCache)
                    continue;
                string name = assembly.GetName().Name ?? "";
                if (IsGameOrLibrary(name))
                    continue;
                string path = assembly.Location;
                if (string.IsNullOrEmpty(path) || !File.Exists(path) || new FileInfo(path).Length > 64L * 1024 * 1024)
                    continue;
                if (FastForwardMath.WritesSpeedUpMultiplier(File.ReadAllBytes(path)))
                    found.Add(name);
            }
            catch (Exception)
            {
                // an assembly that cannot be read is not evidence of anything
            }
        }
        return found;
    }

    /// <summary>
    /// The game's own assemblies (its cheat console command sets the property, CampaignCheats.cs:2605) and common
    /// libraries are not "another mod".
    /// </summary>
    private static bool IsGameOrLibrary(string name)
        => name.StartsWith("TaleWorlds.", StringComparison.Ordinal)
           || name.StartsWith("SandBox", StringComparison.Ordinal)
           || name.StartsWith("StoryMode", StringComparison.Ordinal)
           || name.StartsWith("NavalDLC", StringComparison.Ordinal)
           || name.StartsWith("System", StringComparison.Ordinal)
           || name.StartsWith("Microsoft.", StringComparison.Ordinal)
           || name.StartsWith("Mono", StringComparison.Ordinal)
           || name is "mscorlib" or "netstandard" or "0Harmony" or "Newtonsoft.Json" or "WarbandDateTimeTests";
}
