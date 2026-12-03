using System.Globalization;

namespace WarbandDateTimeTests.Runner;

/// <summary>
/// job.txt (TESTING §3.3): one <c>key=value</c> per line, written by the runner script. Lines starting with '#'
/// and unknown keys are ignored.
/// </summary>
internal sealed class Job
{
    public const string EnvVar = "WARBANDDATETIME_TEST_JOB";
    public const double DefaultTimeoutSeconds = 900;

    public string Path { get; private set; } = "";
    public string ResultFile { get; private set; } = "";
    public string DoneFile { get; private set; } = "";
    public string Profile { get; private set; } = "default";
    public double TimeoutSeconds { get; private set; } = DefaultTimeoutSeconds;

    /// <summary>Every key of the job file, lower case. The phase settings below read from it.</summary>
    public Dictionary<string, string> Values { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Phase name written by the runner script: long1, vanilla or long2.</summary>
    public string Phase => Get("phase", "default");

    /// <summary>Save to load for the campaign group; empty means a new campaign.</summary>
    public string LoadSave => Get("load_save", "");

    /// <summary>Name the round-trip test saves under.</summary>
    public string SaveAs => Get("save_as", "");

    /// <summary>Hero ages written by the previous phase, to compare with; empty means nothing to compare.</summary>
    public string AgesIn => Get("ages_in", "");

    /// <summary>File the round-trip test writes the hero ages to at the moment it saves.</summary>
    public string AgesOut => Get("ages_out", "");

    /// <summary>Year length this phase must run with (364 with the mod, 84 without).</summary>
    public int ExpectDaysInYear => int.Parse(Get("expect_days_in_year", "0"), CultureInfo.InvariantCulture);

    /// <summary>Whether WarbandDateTime must be loaded in this phase.</summary>
    public bool ExpectMod => Get("expect_mod", "false").Equals("true", StringComparison.OrdinalIgnoreCase);

    public string Get(string key, string fallback) => Values.TryGetValue(key, out string? v) ? v : fallback;

    /// <summary>Test names to run; empty means every registered test.</summary>
    public List<string> Tests { get; } = new();

    public bool Selects(string testName)
        => Tests.Count == 0 || Tests.Contains(testName, StringComparer.OrdinalIgnoreCase);

    /// <summary>Null when the environment variable is not set: the module then stays idle.</summary>
    public static Job? FromEnvironment()
    {
        string? path = Environment.GetEnvironmentVariable(EnvVar);
        return string.IsNullOrWhiteSpace(path) ? null : Load(path!.Trim().Trim('"'));
    }

    public static Job Load(string path)
    {
        var job = new Job { Path = path };
        foreach (string raw in File.ReadAllLines(path))
        {
            string line = raw.Trim();
            int eq = line.IndexOf('=');
            if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal) || eq <= 0)
                continue;

            string key = line.Substring(0, eq).Trim().ToLowerInvariant();
            string value = line.Substring(eq + 1).Trim();
            job.Values[key] = value;
            switch (key)
            {
                case "result_file": job.ResultFile = value; break;
                case "done_file": job.DoneFile = value; break;
                case "profile": job.Profile = value; break;
                case "timeout_s":
                    job.TimeoutSeconds = double.Parse(value, NumberStyles.Float, CultureInfo.InvariantCulture);
                    break;
                case "tests":
                    foreach (string t in value.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        if (!t.Equals("all", StringComparison.OrdinalIgnoreCase))
                            job.Tests.Add(t.Trim());
                    }
                    break;
            }
        }

        if (job.ResultFile.Length == 0)
            throw new InvalidDataException($"{path}: result_file is missing");
        if (job.DoneFile.Length == 0)
            throw new InvalidDataException($"{path}: done_file is missing");
        if (job.TimeoutSeconds <= 0)
            throw new InvalidDataException($"{path}: timeout_s must be positive");
        return job;
    }
}
