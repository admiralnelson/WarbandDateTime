using Xunit;

namespace WarbandDateTime.Tests;

public class ModeTests
{
    private static int Days(DateTimeConfig c, bool fast) => c.ShapeFor(fast).DaysInWeek * c.ShapeFor(fast).WeeksInSeason * 4;

    [Theory]
    [InlineData("fun", 168, 48)]
    [InlineData("canonical", 364, 96)]
    [InlineData("vanilla", 84, 24)]
    [InlineData("custom", 364, 96)]       // the defaults of the custom fields
    public void Mode_gives_the_documented_year_lengths(string mode, int normal, int fast)
    {
        var config = new DateTimeConfig { Mode = mode };
        Assert.Equal(normal, Days(config, false));
        Assert.Equal(fast, Days(config, true));
    }

    [Theory]
    [InlineData("fun")]
    [InlineData("canonical")]
    [InlineData("vanilla")]
    public void Presets_keep_the_vanilla_week(string mode)
    {
        var config = new DateTimeConfig { Mode = mode };
        Assert.Equal(7, config.ShapeFor(false).DaysInWeek);
        Assert.Equal(3, config.ShapeFor(true).DaysInWeek);
    }

    [Fact]
    public void Fun_is_the_default()
    {
        var config = new DateTimeConfig();
        Assert.Equal(DateTimeConfig.ModeFun, config.Mode);
        Assert.True(config.UsesLongYear);
    }

    [Fact]
    public void Vanilla_mode_and_the_switch_both_turn_the_long_year_off()
    {
        Assert.False(new DateTimeConfig { Mode = "vanilla" }.UsesLongYear);
        Assert.False(new DateTimeConfig { LongYear = false }.UsesLongYear);
    }

    [Fact]
    public void Custom_uses_the_fields()
    {
        var warnings = new List<string>();
        DateTimeConfig config = DateTimeConfigLoader.Parse(
            "{\"mode\":\"custom\",\"normal\":{\"daysInWeek\":7,\"weeksInSeason\":9}}", warnings);
        Assert.Empty(warnings);
        Assert.Equal(252, Days(config, false));
    }

    [Fact]
    public void Mode_is_case_insensitive_and_unknown_falls_back()
    {
        var warnings = new List<string>();
        Assert.Equal("canonical", DateTimeConfigLoader.Parse("{\"mode\":\"Canonical\"}", warnings).Mode);
        Assert.Empty(warnings);
        Assert.Equal("fun", DateTimeConfigLoader.Parse("{\"mode\":\"turbo\"}", warnings).Mode);
        Assert.Single(warnings);
    }

    // Start dates of docs/RESEARCH.md section 26.1, from the fixed vanilla start ticks.
    [Theory]
    [InlineData(84, 1084L * 84 + 21, 168, 8, 4, 1084)]     // Fun
    [InlineData(84, 1084L * 84 + 21, 364, 17, 5, 1084)]    // Canonical
    [InlineData(24, 1084L * 24 + 6, 48, 3, 4, 1084)]       // Fun, Fast mode
    [InlineData(24, 1084L * 24 + 6, 96, 7, 3, 1084)]       // Canonical, Fast mode
    public void Start_dates(int vanillaDays, long startDay, int days, int day, int month, long year)
    {
        CalendarDate date = CalendarMath.ToDate(startDay, days, CalendarMath.YearOffset(startDay, vanillaDays, days));
        Assert.Equal((day, month, year), (date.Day, date.Month, date.Year));
    }

    [Theory]
    [InlineData(84, 168, 8f)]
    [InlineData(84, 364, 15f)]
    [InlineData(24, 48, 8f)]
    [InlineData(24, 96, 15f)]
    public void Fast_forward_per_mode(int vanillaDays, int days, float expected)
        => Assert.Equal(expected, FastForwardMath.Target(vanillaDays, days, 15f), 3);
}
