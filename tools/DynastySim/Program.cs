// Monte Carlo of one player couple under different year lengths, with the game's own formulas:
//   pregnancy chance per day  DefaultPregnancyModel.GetDailyChanceOfPregnancyForHero (player couple: clan factor 1,
//                             spouses always together, no Virile perk)
//   twins 3 %, stillbirth 1 %, mother dies in labour 1.5 %   (DefaultPregnancyModel)
//   death of old age          DefaultHeroDeathProbabilityCalculationModel: from 55, yearly chance
//                             0.3 * (age - 55) / 72, spread over the days of the year; certain at 127
// "tuned" = what the mod intends for a longer year (docs/RESEARCH.md section 20.5): the daily chance divided by
// yearLength / 84 and a 9-month pregnancy. "untuned" keeps the vanilla chance and the 36-day pregnancy.
//
// Usage: dotnet run Program.cs
// Wall-clock: one game day is 80 s at 1x and 20 s at fast-forward (docs/RESEARCH.md section 1.4).

using System.Globalization;

const int Runs = 20000;
const double FatherStartAge = 25, MotherStartAge = 22;

var cases = new (string Name, int Year, bool Tuned)[]
{
    ("vanilla 84", 84, false),
    ("fun 168, untuned", 168, false),
    ("fun 168, tuned", 168, true),
    ("canonical 364, untuned", 364, false),
    ("canonical 364, tuned", 364, true),
};

Console.WriteLine("case | children at mother 45 | first child born (day) | first heir adult (day) | heir adult: 1x h / FF h | father dies (median day) | father dies: 1x h / FF h | children at 5 / 10 / 20 calendar years");
foreach (var c in cases)
{
    var rng = new Random(12345);
    double factor = c.Tuned ? c.Year / 84.0 : 1.0;
    int pregnancyDays = c.Tuned ? (int)Math.Round(0.75 * c.Year) : 36;

    var firstBorn = new List<double>();
    var firstAdult = new List<double>();
    var fatherDeath = new List<double>();
    double childrenTotal = 0, at5 = 0, at10 = 0, at20 = 0;

    for (int run = 0; run < Runs; run++)
    {
        int children = 0;                     // Hero.Children.Count of the mother (living or not, as the game counts)
        int dueDay = -1;
        bool motherAlive = true;
        double firstBornDay = -1, fatherDeathDay = -1;
        int c5 = 0, c10 = 0, c20 = 0;

        for (int day = 0; ; day++)
        {
            double years = day / (double)c.Year;
            double motherAge = MotherStartAge + years, fatherAge = FatherStartAge + years;

            if (day == 5 * c.Year) c5 = children;
            if (day == 10 * c.Year) c10 = children;
            if (day == 20 * c.Year) c20 = children;

            // father: old-age death roll, once per day
            if (fatherDeathDay < 0 && fatherAge > 55)
            {
                double yearly = fatherAge >= 127 ? 1.0 : 0.3 * ((fatherAge - 55) / 72.0);
                double daily = fatherAge >= 127 ? 1.0 : 1 - Math.Pow(1 - yearly, 1.0 / c.Year);
                if (rng.NextDouble() < daily)
                    fatherDeathDay = day;
            }

            if (motherAlive && fatherDeathDay < 0)
            {
                if (dueDay >= 0)
                {
                    if (day >= dueDay)
                    {
                        int babies = rng.NextDouble() <= 0.03 ? 2 : 1;
                        for (int b = 0; b < babies; b++)
                        {
                            if (rng.NextDouble() <= 0.01)
                                continue;                       // stillborn
                            children++;
                            if (firstBornDay < 0)
                                firstBornDay = day;
                        }
                        dueDay = -1;
                        if (rng.NextDouble() <= 0.015)
                            motherAlive = false;
                    }
                }
                else if (motherAge >= 18 && motherAge <= 45)
                {
                    int n = children + 1;
                    double chance = (1.2 - (motherAge - 18) * 0.04) / (n * n) * 0.12 / factor;
                    if (rng.NextDouble() <= chance)
                        dueDay = day + pregnancyDays;
                }
            }

            bool fertileOver = motherAge > 45 || !motherAlive || fatherDeathDay >= 0;
            if (fertileOver && fatherDeathDay >= 0 && day >= 20 * c.Year)
                break;
            if (day > 130 * c.Year)
                break;
        }

        childrenTotal += children;
        at5 += c5; at10 += c10; at20 += c20;
        if (firstBornDay >= 0)
        {
            firstBorn.Add(firstBornDay);
            firstAdult.Add(firstBornDay + 18.0 * c.Year);
        }
        if (fatherDeathDay >= 0)
            fatherDeath.Add(fatherDeathDay);
    }

    double born = Median(firstBorn), adult = Median(firstAdult), death = Median(fatherDeath);
    Console.WriteLine(string.Join(" | ", new[]
    {
        c.Name,
        F(childrenTotal / Runs, "0.0"),
        F(born, "0"),
        F(adult, "0"),
        F(Hours(adult, 80), "0") + " / " + F(Hours(adult, 20), "0"),
        F(death, "0"),
        F(Hours(death, 80), "0") + " / " + F(Hours(death, 20), "0"),
        F(at5 / Runs, "0.0") + " / " + F(at10 / Runs, "0.0") + " / " + F(at20 / Runs, "0.0"),
    }));
}

static double Hours(double days, double secondsPerDay) => days * secondsPerDay / 3600.0;
static double Median(List<double> values)
{
    if (values.Count == 0) return double.NaN;
    values.Sort();
    return values[values.Count / 2];
}
static string F(double value, string format) => value.ToString(format, CultureInfo.InvariantCulture);
