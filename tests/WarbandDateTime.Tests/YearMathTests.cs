using Xunit;

namespace WarbandDateTime.Tests;

public class YearMathTests
{
    private const long TicksPerDay = 24L * 60 * 60 * 1000 * 10;

    [Fact]
    public void Same_year_length_changes_nothing()
        => Assert.Equal(12345L, YearMath.Rescale(999999L, 12345L, 84, 84));

    [Theory]
    [InlineData(0L)]
    [InlineData(long.MaxValue)]
    [InlineData(long.MinValue)]
    public void Sentinels_pass_through(long ticks)
        => Assert.Equal(ticks, YearMath.Rescale(1000L * TicksPerDay, ticks, 364, 84));

    [Fact]
    public void Age_in_years_is_kept()
    {
        long now = 100000L * TicksPerDay;
        long born30 = now - 30L * 364 * TicksPerDay;            // 30 years old with a 364-day year
        long stored = YearMath.Rescale(now, born30, 364, 84);
        Assert.Equal(now - 30L * 84 * TicksPerDay, stored);     // 30 years old with an 84-day year
    }

    [Fact]
    public void Now_is_a_fixed_point()
    {
        long now = 91077L * TicksPerDay + 12345;
        Assert.Equal(now, YearMath.Rescale(now, now, 364, 84));
    }

    [Fact]
    public void Future_times_scale_the_same_way()
    {
        long now = 50000L * TicksPerDay;
        long inOneLongYear = now + 364L * TicksPerDay;
        Assert.Equal(now + 84L * TicksPerDay, YearMath.Rescale(now, inOneLongYear, 364, 84));
    }

    [Theory]
    [InlineData(364, 84)]
    [InlineData(96, 24)]
    [InlineData(336, 84)]
    public void Stored_form_is_stable_over_save_and_load(int current, int vanilla)
    {
        long now = 91077L * TicksPerDay + 7;
        var random = new Random(1234);
        for (int i = 0; i < 2000; i++)
        {
            long inMemory = now - (long)(random.NextDouble() * 130 * current * TicksPerDay) - random.Next(1000);
            long stored = YearMath.Rescale(now, inMemory, current, vanilla);
            long loaded = YearMath.Rescale(now, stored, vanilla, current);
            // One load may move a value by a few ticks (rounding), never more.
            Assert.InRange(loaded - inMemory, -5, 5);
            // After that the pair is stable: saving the loaded value gives the same stored value again.
            Assert.Equal(stored, YearMath.Rescale(now, loaded, current, vanilla));
        }
    }

    [Fact]
    public void Extreme_values_do_not_overflow()
    {
        long result = YearMath.Rescale(long.MaxValue - 5, long.MinValue + 5, 24, 364);
        Assert.Equal(long.MinValue + 5, result);   // out of range: left alone
    }

    [Fact]
    public void Invalid_year_length_is_rejected()
        => Assert.Throws<ArgumentOutOfRangeException>(() => YearMath.Rescale(10, 5, 0, 84));
}
