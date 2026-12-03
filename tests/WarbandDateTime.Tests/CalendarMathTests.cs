using Xunit;

namespace WarbandDateTime.Tests;

public class CalendarMathTests
{
    // Vanilla start: (1084 * 84 + 21) days after tick 0 (docs/RESEARCH.md section 20.2).
    private const long StartDay = 1084L * 84 + 21;
    private const long FastStartDay = 1084L * 24 + 6;

    [Fact]
    public void Year_364_has_real_month_lengths_without_31_december()
    {
        int[] expected = { 31, 30, 31, 30, 31, 31, 30, 31, 30, 30, 31, 28 };   // March .. February
        for (int m = 0; m < 12; m++)
            Assert.Equal(expected[m], CalendarMath.DaysInMonth(m, 364));
        Assert.Equal(364, CalendarMath.MonthStart(12, 364));
    }

    [Theory]
    [InlineData(84, 7)]
    [InlineData(96, 8)]
    [InlineData(24, 2)]
    [InlineData(336, 28)]
    public void Year_divisible_by_twelve_has_equal_months(int daysInYear, int daysInMonth)
    {
        for (int m = 0; m < 12; m++)
            Assert.Equal(daysInMonth, CalendarMath.DaysInMonth(m, daysInYear));
    }

    [Theory]
    [InlineData(100)]
    [InlineData(365)]
    [InlineData(13)]
    public void Any_other_length_still_gives_twelve_months_that_fill_the_year(int daysInYear)
    {
        int total = 0;
        for (int m = 0; m < 12; m++)
        {
            int length = CalendarMath.DaysInMonth(m, daysInYear);
            Assert.InRange(length, daysInYear / 12, daysInYear / 12 + 1);
            total += length;
        }
        Assert.Equal(daysInYear, total);
    }

    [Fact]
    public void Vanilla_year_keeps_its_year_number()
    {
        Assert.Equal(0, CalendarMath.YearOffset(StartDay, 84, 84));
        CalendarDate date = CalendarMath.ToDate(StartDay, 84, 0);
        Assert.Equal((1, 6, 1084L), (date.Day, date.Month, date.Year));     // Summer 1 = 1 June
    }

    [Fact]
    public void Long_year_campaign_starts_on_17_may_1084()
    {
        long offset = CalendarMath.YearOffset(StartDay, 84, 364);
        Assert.Equal(834, offset);
        CalendarDate date = CalendarMath.ToDate(StartDay, 364, offset);
        Assert.Equal((17, 5, 1084L), (date.Day, date.Month, date.Year));
    }

    [Fact]
    public void Fast_mode_campaign_starts_on_7_march_1084()
    {
        long offset = CalendarMath.YearOffset(FastStartDay, 24, 96);
        CalendarDate date = CalendarMath.ToDate(FastStartDay, 96, offset);
        Assert.Equal((7, 3, 1084L), (date.Day, date.Month, date.Year));
    }

    [Fact]
    public void Year_number_changes_on_1_january_not_on_1_march()
    {
        long offset = CalendarMath.YearOffset(StartDay, 84, 364);
        long firstOfMarch = 250L * 364;                                     // start of engine year 250
        Assert.Equal((1, 3, 1084L), Tuple(CalendarMath.ToDate(firstOfMarch, 364, offset)));
        Assert.Equal((30, 12, 1084L), Tuple(CalendarMath.ToDate(firstOfMarch + 304, 364, offset)));
        Assert.Equal((1, 1, 1085L), Tuple(CalendarMath.ToDate(firstOfMarch + 305, 364, offset)));
        Assert.Equal((28, 2, 1085L), Tuple(CalendarMath.ToDate(firstOfMarch + 363, 364, offset)));
        Assert.Equal((1, 3, 1085L), Tuple(CalendarMath.ToDate(firstOfMarch + 364, 364, offset)));
    }

    [Fact]
    public void Every_day_of_a_long_year_is_a_valid_date_one_day_after_the_previous()
    {
        long offset = CalendarMath.YearOffset(StartDay, 84, 364);
        DateTime? previous = null;
        for (long day = 250L * 364; day < 252L * 364; day++)
        {
            CalendarDate date = CalendarMath.ToDate(day, 364, offset);
            var current = new DateTime((int)date.Year, date.Month, date.Day);   // throws on an invalid date
            if (previous.HasValue)
            {
                double step = (current - previous.Value).TotalDays;
                // One day, except over the dropped 31 December and over 29 February of a leap year.
                Assert.InRange(step, 1, 2);
            }
            previous = current;
        }
    }

    [Fact]
    public void Days_before_tick_zero_do_not_break()
    {
        CalendarDate date = CalendarMath.ToDate(-1, 364, 0);
        Assert.Equal((28, 2, 0L), Tuple(date));                             // last day of engine year -1
    }

    [Fact]
    public void Huge_values_do_not_throw()
    {
        long never = long.MaxValue / (24L * 60 * 60 * 1000 * 10);
        CalendarDate date = CalendarMath.ToDate(never, 364, 834);
        Assert.InRange(date.Month, 1, 12);
        Assert.InRange(date.Day, 1, 31);
    }

    [Fact]
    public void FloorDiv_rounds_down_for_negatives()
    {
        Assert.Equal(-1, CalendarMath.FloorDiv(-1, 364));
        Assert.Equal(-2, CalendarMath.FloorDiv(-365, 364));
        Assert.Equal(1, CalendarMath.FloorDiv(364, 364));
    }

    private static (int, int, long) Tuple(CalendarDate d) => (d.Day, d.Month, d.Year);
}
