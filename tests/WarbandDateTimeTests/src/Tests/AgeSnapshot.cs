using Newtonsoft.Json;
using TaleWorlds.CampaignSystem;
using WarbandDateTimeTests.Runner;

namespace WarbandDateTimeTests.Tests;

/// <summary>
/// Every hero's age at one moment, with the clock values that must not change between phases. Written to the run
/// folder by one phase and compared by the next, which runs with a different year length.
/// </summary>
internal sealed class AgeSnapshot
{
    /// <summary>Largest age difference accepted, in years (about 3 game hours with an 84-day year).</summary>
    public const float AgeTolerance = 0.002f;

    public sealed class HeroAge
    {
        [JsonProperty("age")] public float Age;
        [JsonProperty("alive")] public bool Alive;
    }

    [JsonProperty("phase")] public string Phase = "";
    [JsonProperty("days_in_year")] public int DaysInYear;
    /// <summary>Current campaign time in game hours. Hours have the same length in every phase.</summary>
    [JsonProperty("now_hours")] public double NowHours;
    /// <summary>CampaignTimeModel.CampaignStartTime in game hours (rule 1: identical with and without the mod).</summary>
    [JsonProperty("start_hours")] public double StartHours;
    [JsonProperty("heroes")] public Dictionary<string, HeroAge> Heroes = new(StringComparer.Ordinal);

    public static AgeSnapshot Capture(string phase)
    {
        Campaign campaign = Campaign.Current;
        var snap = new AgeSnapshot
        {
            Phase = phase,
            DaysInYear = CampaignTime.DaysInYear,
            NowHours = CampaignTime.Now.ToHours,
            StartHours = campaign.Models.CampaignTimeModel.CampaignStartTime.ToHours,
        };
        foreach (Hero hero in campaign.AliveHeroes)
            snap.Heroes[hero.StringId] = new HeroAge { Age = hero.Age, Alive = true };
        foreach (Hero hero in campaign.DeadOrDisabledHeroes)
            snap.Heroes[hero.StringId] = new HeroAge { Age = hero.Age, Alive = hero.IsAlive };
        return snap;
    }

    public void Save(string path)
    {
        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
        File.WriteAllText(path, JsonConvert.SerializeObject(this, Formatting.Indented));
    }

    public static AgeSnapshot Load(string path)
        => JsonConvert.DeserializeObject<AgeSnapshot>(File.ReadAllText(path))
           ?? throw new InvalidDataException(path + " is empty");

    /// <summary>
    /// Asserts that <paramref name="actual"/> shows the same campaign moment and the same ages as
    /// <paramref name="expected"/>. The year lengths may differ; that is the point.
    /// </summary>
    public static void Compare(RunContext ctx, AgeSnapshot expected, AgeSnapshot actual)
    {
        ctx.Info("compare", $"{expected.Phase} ({expected.DaysInYear} days) -> {actual.Phase} ({actual.DaysInYear} days)",
            ("expected_heroes", expected.Heroes.Count), ("actual_heroes", actual.Heroes.Count));

        double nowDiff = Math.Abs(expected.NowHours - actual.NowHours);
        ctx.Result("same_campaign_time", expected.NowHours, actual.NowHours, nowDiff < 0.01, ("diff_hours", nowDiff));
        double startDiff = Math.Abs(expected.StartHours - actual.StartHours);
        ctx.Result("same_start_time", expected.StartHours, actual.StartHours, startDiff < 0.0001, ("diff_hours", startDiff));

        var missing = expected.Heroes.Keys.Where(id => !actual.Heroes.ContainsKey(id)).ToList();
        var extra = actual.Heroes.Keys.Where(id => !expected.Heroes.ContainsKey(id)).ToList();
        ctx.Result("no_hero_missing", 0, missing.Count, missing.Count == 0, ("ids", missing.Take(10).ToArray()));
        ctx.Result("no_hero_added", 0, extra.Count, extra.Count == 0, ("ids", extra.Take(10).ToArray()));

        var diffs = new List<(string Id, float Was, float Is, float Diff)>();
        float worst = 0f;
        int compared = 0, aliveChanged = 0;
        foreach (var pair in expected.Heroes)
        {
            if (!actual.Heroes.TryGetValue(pair.Key, out HeroAge? now))
                continue;
            compared++;
            if (now.Alive != pair.Value.Alive)
                aliveChanged++;
            float diff = Math.Abs(now.Age - pair.Value.Age);
            if (float.IsNaN(diff))
                diff = float.MaxValue;
            worst = Math.Max(worst, diff);
            if (diff > AgeTolerance)
                diffs.Add((pair.Key, pair.Value.Age, now.Age, diff));
        }
        ctx.Result("alive_state_kept", 0, aliveChanged, aliveChanged == 0);
        ctx.Result("ages_equal", 0, diffs.Count, diffs.Count == 0 && compared > 0,
            ("compared", compared), ("tolerance_years", AgeTolerance), ("worst_diff_years", worst),
            ("examples", diffs.OrderByDescending(d => d.Diff).Take(10)
                .Select(d => $"{d.Id}: {d.Was:0.###} -> {d.Is:0.###}").ToArray()));
    }
}
