using Xunit;

namespace WarbandDateTime.Tests;

public class RuleSettingsTests
{
    private static RuleSettings Build(string json, params RuleOverrides[] runtime)
    {
        var warnings = new List<string>();
        DateTimeConfig config = DateTimeConfigLoader.Parse(json, warnings);
        return ActiveRules.Build(config, runtime);
    }

    [Fact]
    public void Defaults_keep_vanilla_days_and_nine_months()
    {
        RuleSettings rules = Build("{}");
        Assert.True(rules.ScalePregnancyChance);
        Assert.Equal(9f, rules.PregnancyMonths);
        Assert.Equal(RulePolicy.VanillaDays, rules.Tournaments);
        Assert.Equal(RulePolicy.VanillaDays, rules.PersuasionRetry);
        Assert.Equal(RulePolicy.VanillaDays, rules.TradeAgreement);
        Assert.Equal(RulePolicy.VanillaDays, rules.StoryTimeLimit);
    }

    [Fact]
    public void The_settings_file_replaces_only_the_keys_it_names()
    {
        RuleSettings rules = Build("{\"rules\":{\"storyTimeLimit\":\"calendar\",\"pregnancyMonths\":0}}");
        Assert.Equal(RulePolicy.Calendar, rules.StoryTimeLimit);
        Assert.Equal(0f, rules.PregnancyMonths);
        Assert.Equal(RulePolicy.VanillaDays, rules.Tournaments);
        Assert.True(rules.ScalePregnancyChance);
    }

    [Fact]
    public void Run_time_layers_come_last_in_the_order_given()
    {
        var low = new RuleOverrides { Tournaments = RulePolicy.Calendar, PregnancyMonths = 6f };
        var high = new RuleOverrides { PregnancyMonths = 12f };
        RuleSettings rules = Build("{\"rules\":{\"tournaments\":\"vanillaDays\",\"tradeAgreement\":\"calendar\"}}", low, high);
        Assert.Equal(RulePolicy.Calendar, rules.Tournaments);      // run time beats the file
        Assert.Equal(12f, rules.PregnancyMonths);                  // the later layer beats the earlier
        Assert.Equal(RulePolicy.Calendar, rules.TradeAgreement);   // untouched by both layers
    }

    [Fact]
    public void Policy_names_are_camel_case_in_the_file()
    {
        var warnings = new List<string>();
        DateTimeConfig config = DateTimeConfigLoader.Parse("{\"rules\":{\"persuasionRetry\":\"vanillaDays\"}}", warnings);
        Assert.Empty(warnings);
        Assert.Equal(RulePolicy.VanillaDays, config.Rules.PersuasionRetry);
    }

    [Fact]
    public void An_unknown_policy_gives_the_defaults_and_a_warning()
    {
        var warnings = new List<string>();
        DateTimeConfig config = DateTimeConfigLoader.Parse("{\"mode\":\"canonical\",\"rules\":{\"tournaments\":\"sometimes\"}}", warnings);
        Assert.Single(warnings);
        Assert.Equal("fun", config.Mode);
    }

    [Fact]
    public void Out_of_range_months_fall_back()
    {
        var warnings = new List<string>();
        DateTimeConfig config = DateTimeConfigLoader.Parse("{\"rules\":{\"pregnancyMonths\":-3}}", warnings);
        Assert.Single(warnings);
        Assert.Equal(9f, ActiveRules.Build(config, Array.Empty<RuleOverrides>()).PregnancyMonths);
        // A run-time layer is not parsed, so Build guards it too.
        Assert.Equal(9f, Build("{}", new RuleOverrides { PregnancyMonths = float.NaN }).PregnancyMonths);
    }

    [Fact]
    public void Shipped_file_names_every_rule_with_its_default()
    {
        string path = Path.Combine(RepoRoot(), "Module", DateTimeConfig.FileName);
        var warnings = new List<string>();
        DateTimeConfig shipped = DateTimeConfigLoader.Parse(File.ReadAllText(path), warnings);
        Assert.Empty(warnings);
        var defaults = new RuleSettings();
        Assert.Equal(defaults.ScalePregnancyChance, shipped.Rules.ScalePregnancyChance);
        Assert.Equal(defaults.PregnancyMonths, shipped.Rules.PregnancyMonths);
        Assert.Equal(defaults.Tournaments, shipped.Rules.Tournaments);
        Assert.Equal(defaults.PersuasionRetry, shipped.Rules.PersuasionRetry);
        Assert.Equal(defaults.TradeAgreement, shipped.Rules.TradeAgreement);
        Assert.Equal(defaults.StoryTimeLimit, shipped.Rules.StoryTimeLimit);
    }

    [Fact]
    public void Presets_are_data()
    {
        Assert.Equal(168, ModePreset.Fun.Normal.DaysInYear);
        Assert.Equal(48, ModePreset.Fun.Fast.DaysInYear);
        Assert.Equal(364, ModePreset.Canonical.Normal.DaysInYear);
        Assert.Equal(96, ModePreset.Canonical.Fast.DaysInYear);
        Assert.Equal(84, ModePreset.Vanilla.Normal.DaysInYear);
        Assert.Equal(24, ModePreset.Vanilla.Fast.DaysInYear);
    }

    private static string RepoRoot()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Module", "SubModule.xml")))
                return dir.FullName;
        throw new DirectoryNotFoundException("repository root not found");
    }
}
