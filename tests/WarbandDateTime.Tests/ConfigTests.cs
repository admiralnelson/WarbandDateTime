using Xunit;

namespace WarbandDateTime.Tests;

public class ConfigTests
{
    [Fact]
    public void Custom_fields_default_to_364_and_96_days()
    {
        var config = new DateTimeConfig();
        Assert.True(config.LongYear);
        Assert.Equal(364, config.Normal.DaysInWeek * config.Normal.WeeksInSeason * 4);
        Assert.Equal(96, config.Fast.DaysInWeek * config.Fast.WeeksInSeason * 4);
    }

    [Fact]
    public void Shipped_file_restates_the_defaults()
    {
        string path = Path.Combine(RepoRoot(), "Module", DateTimeConfig.FileName);
        var warnings = new List<string>();
        DateTimeConfig shipped = DateTimeConfigLoader.Parse(File.ReadAllText(path), warnings);
        var defaults = new DateTimeConfig();
        Assert.Empty(warnings);
        Assert.Equal(defaults.LongYear, shipped.LongYear);
        Assert.Equal(defaults.Mode, shipped.Mode);
        Assert.Equal(defaults.DateText, shipped.DateText);
        Assert.Equal(defaults.Era, shipped.Era);
        Assert.Equal(defaults.EraBefore, shipped.EraBefore);
        Assert.Equal(defaults.ScaleFastForward, shipped.ScaleFastForward);
        Assert.Equal(defaults.MaxFastForward, shipped.MaxFastForward);
        Assert.Equal(defaults.Normal.DaysInWeek, shipped.Normal.DaysInWeek);
        Assert.Equal(defaults.Normal.WeeksInSeason, shipped.Normal.WeeksInSeason);
        Assert.Equal(defaults.Fast.DaysInWeek, shipped.Fast.DaysInWeek);
        Assert.Equal(defaults.Fast.WeeksInSeason, shipped.Fast.WeeksInSeason);
    }

    [Fact]
    public void Custom_values_are_read()
    {
        var warnings = new List<string>();
        DateTimeConfig config = DateTimeConfigLoader.Parse(
            "{\"longYear\":false,\"normal\":{\"daysInWeek\":7,\"weeksInSeason\":12}}", warnings);
        Assert.Empty(warnings);
        Assert.False(config.LongYear);
        Assert.Equal(12, config.Normal.WeeksInSeason);
        Assert.Equal(8, config.Fast.WeeksInSeason);     // missing part keeps its default
    }

    [Theory]
    [InlineData("{\"normal\":{\"daysInWeek\":0,\"weeksInSeason\":13}}")]
    [InlineData("{\"normal\":{\"daysInWeek\":7,\"weeksInSeason\":500}}")]
    [InlineData("{\"normal\":null}")]
    public void Invalid_shape_falls_back_with_a_warning(string json)
    {
        var warnings = new List<string>();
        DateTimeConfig config = DateTimeConfigLoader.Parse(json, warnings);
        Assert.Single(warnings);
        Assert.Equal(7, config.Normal.DaysInWeek);
        Assert.Equal(13, config.Normal.WeeksInSeason);
    }

    [Fact]
    public void Broken_json_gives_defaults()
    {
        var warnings = new List<string>();
        DateTimeConfig config = DateTimeConfigLoader.Parse("{ not json", warnings);
        Assert.Single(warnings);
        Assert.True(config.LongYear);
    }

    private static string RepoRoot()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Module", "SubModule.xml")))
                return dir.FullName;
        throw new DirectoryNotFoundException("repository root not found");
    }
}
