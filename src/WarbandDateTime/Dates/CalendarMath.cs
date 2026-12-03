namespace WarbandDateTime.Dates;

/// <summary>A date as shown to the player. <see cref="Year"/> can be zero or negative (before the era).</summary>
internal readonly struct CalendarDate
{
    public CalendarDate(int day, int month, long year)
    {
        Day = day;
        Month = month;
        Year = year;
    }

    /// <summary>1-based day of the month.</summary>
    public int Day { get; }

    /// <summary>1 = January .. 12 = December.</summary>
    public int Month { get; }

    public long Year { get; }
}

/// <summary>
/// Game-free calendar arithmetic (docs/RESEARCH.md sections 20.2 rule 2, 20.4, 21). The engine year starts on the
/// first day of spring, which is 1 March; the year number shown changes on 1 January.
/// </summary>
internal static class CalendarMath
{
    /// <summary>
    /// Month lengths of the 364-day year, March first: the real lengths with 31 December dropped and no 29 February
    /// (section 20.4).
    /// </summary>
    private static readonly int[] Months364 = { 31, 30, 31, 30, 31, 31, 30, 31, 30, 30, 31, 28 };

    public const int MonthsInYear = 12;

    /// <summary>
    /// First day-of-year (0-based) of a month counted from March (0 = March .. 11 = February; 12 = end of year).
    /// 364 days uses the table; any other length is split into 12 months as evenly as it divides.
    /// </summary>
    public static int MonthStart(int monthFromMarch, int daysInYear)
    {
        if (daysInYear == 364)
        {
            int start = 0;
            for (int m = 0; m < monthFromMarch; m++)
                start += Months364[m];
            return start;
        }
        // Ceiling division: with a length that is not a multiple of 12 the months differ by at most one day.
        return (int)(((long)monthFromMarch * daysInYear + MonthsInYear - 1) / MonthsInYear);
    }

    public static int DaysInMonth(int monthFromMarch, int daysInYear)
        => MonthStart(monthFromMarch + 1, daysInYear) - MonthStart(monthFromMarch, daysInYear);

    /// <summary>
    /// The date of a day counted from tick 0. <paramref name="yearOffset"/> is added to the engine year number
    /// (see <see cref="YearOffset"/>).
    /// </summary>
    public static CalendarDate ToDate(long dayNumber, int daysInYear, long yearOffset)
    {
        if (daysInYear <= 0)
            throw new ArgumentOutOfRangeException(nameof(daysInYear));

        long engineYear = FloorDiv(dayNumber, daysInYear);
        int dayOfYear = (int)(dayNumber - engineYear * daysInYear);

        int month = MonthsInYear - 1;
        while (month > 0 && MonthStart(month, daysInYear) > dayOfYear)
            month--;
        int day = dayOfYear - MonthStart(month, daysInYear) + 1;

        // March is month 0 here: 0..9 are March..December, 10 and 11 are January and February of the next year.
        long year = engineYear + yearOffset + (month >= 10 ? 1 : 0);
        return new CalendarDate(day, (month + 2) % MonthsInYear + 1, year);
    }

    /// <summary>
    /// Section 20.2 rule 2: the campaign start has the year number it has in the unmodded game. The start tick is
    /// the same with and without the mod, so the difference between the two year numbers at the start is constant.
    /// </summary>
    public static long YearOffset(long startDayNumber, int vanillaDaysInYear, int daysInYear)
        => FloorDiv(startDayNumber, vanillaDaysInYear) - FloorDiv(startDayNumber, daysInYear);

    public static long FloorDiv(long value, long divisor)
    {
        long q = value / divisor;
        return (value % divisor != 0 && (value < 0) != (divisor < 0)) ? q - 1 : q;
    }
}
