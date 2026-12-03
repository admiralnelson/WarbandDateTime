using System.Reflection;
using System.Text.RegularExpressions;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.LogEntries;
using TaleWorlds.CampaignSystem.SceneInformationPopupTypes;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.CampaignSystem.ViewModelCollection.Encyclopedia.Items;
using TaleWorlds.CampaignSystem.ViewModelCollection.Encyclopedia.Pages;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using TaleWorlds.ObjectSystem;
using WarbandDateTimeTests.Driver;
using WarbandDateTimeTests.Runner;

namespace WarbandDateTimeTests.Tests;

/// <summary>
/// Date text (docs/RESEARCH.md sections 11, 12, 20.4). With the mod every place that prints a date shows
/// "17 May 1084 AD" and every place that prints a bare year shows the calendar year, not the engine year (which is
/// 250 with a 364-day year). Without the mod the vanilla text must be back.
/// <list type="bullet">
/// <item>CampaignTime.ToString: the map bar, encyclopedia history, war log and battle remains menu all call it.</item>
/// <item>The scene notification sentence "On {DAY_OF_YEAR}, {YEAR}, ...".</item>
/// <item>The obituary written when a hero dies ("died ... in {YEAR}"), which is saved text.</item>
/// <item>The encyclopedia: the page view models of a hero, a clan, a kingdom and a settlement are built as the
/// encyclopedia builds them, and the real encyclopedia screen is opened on the dead hero and closed again.</item>
/// </list>
/// The sentences are compared word for word only when the game language is English.
/// </summary>
internal sealed class DateTextTest : ITest
{
    private const string Months = "January|February|March|April|May|June|July|August|September|October|November|December";
    private static readonly Regex ModDate = new(@"^(\d{1,2}) (" + Months + @") (\d+) AD$");
    private static readonly Regex VanillaDate = new(@"^\S+ \d+, \d+$");

    public string Name => "date_text";
    public TestSetup Setup => TestSetup.Campaign;
    public double TimeoutSeconds => 120;

    public IEnumerable<Step> CreateSteps(RunContext ctx)
    {
        Hero? victim = null;
        bool mod = ctx.Job.ExpectMod;

        yield return Step.Once("dates", () =>
        {
            TimeDriver.Stop(ctx);
            CheckToday(ctx, mod);
            CheckLogTimes(ctx);
            if (mod)
                CheckCalendar(ctx);
        });
        yield return Step.Once("obituary", () => victim = CheckObituary(ctx, mod));
        yield return Step.Once("encyclopedia_pages", () => CheckEncyclopediaPages(ctx, mod, victim));

        // The real screen, on a living ruler: opening must work with the patched text, and it must close. A dead
        // wanderer is not a valid encyclopedia item (EncyclopediaManager.GoToLink then does nothing), so the dead
        // hero is only checked through his page view model above.
        Hero? shown = null;
        yield return Step.Once("open_encyclopedia", () =>
        {
            shown = Kingdom.All.FirstOrDefault(k => !k.IsEliminated)?.Leader
                    ?? throw new InvalidOperationException("no kingdom ruler to show");
            Campaign.Current.EncyclopediaManager.GoToLink(shown.EncyclopediaLink);
        });
        yield return Wait(1.0);
        yield return Step.Once("encyclopedia_is_open", () =>
            ctx.True("encyclopedia_opened", EncyclopediaOpen() == true, ("link", shown?.EncyclopediaLink)));
        yield return Step.Once("close_encyclopedia", () =>
        {
            if (EncyclopediaOpen() == true)
                CloseEncyclopedia();
        });
        yield return Wait(0.5);
        yield return Step.Once("encyclopedia_is_closed", () =>
            ctx.True("encyclopedia_closed", EncyclopediaOpen() == false));
    }

    private static bool English => MBTextManager.ActiveTextLanguage == "English";

    private static void CheckToday(RunContext ctx, bool mod)
    {
        string today = CampaignTime.Now.ToString();
        ctx.Info("today", today, ("language", MBTextManager.ActiveTextLanguage),
            ("engine_year", CampaignTime.Now.GetYear), ("day_of_year", CampaignTime.Now.GetDayOfYear));
        if (!mod)
        {
            // Vanilla: "Summer 1, 1084". The year in it is the engine year.
            ctx.True("vanilla_format", !ModDate.IsMatch(today) && (!English || VanillaDate.IsMatch(today)), ("text", today));
            ctx.True("vanilla_year_in_text", today.EndsWith(CampaignTime.Now.GetYear.ToString(), StringComparison.Ordinal),
                ("text", today));
            return;
        }

        ctx.True("mod_format", ModDate.IsMatch(today), ("text", today));
        ctx.True("engine_year_not_shown", !Regex.IsMatch(today, @"\b" + CampaignTime.Now.GetYear + @"\b"), ("text", today));
        // A new campaign starts on a known date (section 20.4: 17 May 1084 with 364 days, 7 March with 96).
        if (ctx.Job.LoadSave.Length == 0)
            ctx.Result("start_date", ctx.Job.Get("expect_start_date", ""), today,
                today == ctx.Job.Get("expect_start_date", ""));
    }

    /// <summary>
    /// No log entry may be dated after today. The game writes backstory entries with absolute years (1075, 1080)
    /// when a campaign is created; with a longer year those would land centuries ahead (RESEARCH section 24).
    /// </summary>
    private static void CheckLogTimes(RunContext ctx)
    {
        var logs = Campaign.Current.LogEntryHistory.GameActionLogs;
        var future = logs.Where(l => l.GameTime.IsFuture).ToList();
        ctx.Result("no_log_entry_in_the_future", 0, future.Count, future.Count == 0, ("logs", logs.Count),
            ("examples", future.Take(5).Select(l => l.GetType().Name + " " + l.GameTime).ToArray()));
        if (logs.Count > 0)
            ctx.Info("log_time_range", logs.Min(l => l.GameTime.ToDays).ToString("0") + " .. " + logs.Max(l => l.GameTime.ToDays).ToString("0") + " days",
                ("now_days", CampaignTime.Now.ToDays), ("oldest", logs.OrderBy(l => l.GameTime.ToDays).First().GameTime.ToString()));
    }

    /// <summary>Dates computed from the campaign start, so they are the same in every phase.</summary>
    private static void CheckCalendar(RunContext ctx)
    {
        CampaignTime start = Campaign.Current.Models.CampaignTimeModel.CampaignStartTime;
        ctx.Result("start_time_text", ctx.Job.Get("expect_start_date", ""), start.ToString(),
            start.ToString() == ctx.Job.Get("expect_start_date", ""));

        // The year number changes on 1 January, not on the first day of spring.
        int toNewYear = int.Parse(ctx.Job.Get("days_to_new_year", "0"));
        CampaignTime lastDay = start + CampaignTime.Days(toNewYear - 1);
        CampaignTime newYear = start + CampaignTime.Days(toNewYear);
        Match before = ModDate.Match(lastDay.ToString());
        Match after = ModDate.Match(newYear.ToString());
        ctx.Result("last_day_of_year", "December 1084", before.Success ? before.Groups[2].Value + " " + before.Groups[3].Value : lastDay.ToString(),
            before.Success && before.Groups[2].Value == "December" && before.Groups[3].Value == "1084", ("text", lastDay.ToString()));
        ctx.Result("new_year", "1 January 1085 AD", newYear.ToString(), newYear.ToString() == "1 January 1085 AD");

        // Every day of the next two years is a date, each one a day after the one before.
        int daysInYear = CampaignTime.DaysInYear;
        var seen = new HashSet<string>();
        string? bad = null;
        for (int d = 0; d < 2 * daysInYear && bad == null; d++)
        {
            string text = (start + CampaignTime.Days(d)).ToString();
            if (!ModDate.IsMatch(text) || !seen.Add(text))
                bad = $"day {d}: {text}";
        }
        ctx.Result("two_years_of_distinct_dates", 2 * daysInYear, seen.Count, bad == null, ("first_problem", bad));

        // Scene notification: "On 1 January, 1085, X married Y."
        TextObject dayText = CampaignSceneNotificationHelper.GetFormalDayAndSeasonText(newYear);
        ctx.Result("notification_day_text", "1 January", dayText.ToString(), dayText.ToString() == "1 January");
        Hero? groom = Hero.AllAliveHeroes.FirstOrDefault(h => !h.IsFemale && h.IsLord && h.Age >= 18f && h != Hero.MainHero);
        Hero? bride = Hero.AllAliveHeroes.FirstOrDefault(h => h.IsFemale && h.IsLord && h.Age >= 18f && h != Hero.MainHero);
        if (ctx.True("notification_heroes_found", groom != null && bride != null))
        {
            string title = new MarriageSceneNotificationItem(groom!, bride!, newYear).TitleText.ToString();
            bool ok = English ? title.StartsWith("On 1 January, 1085, ", StringComparison.Ordinal) : title.Contains("1085");
            ctx.Result("notification_title", "On 1 January, 1085, ...", title, ok);
        }
    }

    /// <summary>Kills a wanderer of old age and reads the obituary the game writes into his encyclopedia text.</summary>
    private static Hero? CheckObituary(RunContext ctx, bool mod)
    {
        Hero? victim = Hero.AllAliveHeroes.FirstOrDefault(h => h.IsWanderer && h.CompanionOf == null && h != Hero.MainHero
                                                               && h.PartyBelongedTo == null);
        if (!ctx.True("victim_found", victim != null))
            return null;

        int engineYear = CampaignTime.Now.GetYear;
        Match today = ModDate.Match(CampaignTime.Now.ToString());
        string expectedYear = mod && today.Success ? today.Groups[3].Value : engineYear.ToString();

        KillCharacterAction.ApplyByOldAge(victim!, showNotification: false);
        string obituary = victim!.EncyclopediaText?.ToString() ?? "";
        ctx.Info("obituary", obituary, ("hero", victim.StringId), ("engine_year", engineYear));
        ctx.True("victim_is_dead", victim.IsDead);
        ctx.Result("obituary_year", expectedYear, obituary, Regex.IsMatch(obituary, @"\b" + expectedYear + @"\b"));
        if (mod)
            ctx.True("obituary_has_no_engine_year", !Regex.IsMatch(obituary, @"\b" + engineYear + @"\b"),
                ("engine_year", engineYear));
        return victim;
    }

    private sealed class StubLog : IEncyclopediaLog
    {
        public StubLog(CampaignTime time) => GameTime = time;
        public CampaignTime GameTime { get; }
        public bool IsVisibleInEncyclopediaPageOf(MBObjectBase obj) => true;
        public TextObject GetEncyclopediaText() => new("{=!}test entry");
    }

    private static void CheckEncyclopediaPages(RunContext ctx, bool mod, Hero? victim)
    {
        Regex format = mod ? ModDate : VanillaDate;
        bool Matches(string text) => mod ? ModDate.IsMatch(text) : !ModDate.IsMatch(text) && (!English || VanillaDate.IsMatch(text));

        // The history line view model, exactly as the pages create it (EncyclopediaHeroPageVM.cs:836).
        string stub = new EncyclopediaHistoryEventVM(new StubLog(CampaignTime.Now)).HistoryEventTimeText;
        ctx.Result("history_line_time_text", CampaignTime.Now.ToString(), stub, stub == CampaignTime.Now.ToString() && Matches(stub));

        // Real pages. A campaign that just started has few log entries, so the count is informational; every line
        // that exists must have the right format.
        var times = new List<string>();
        var pages = new List<string>();
        void Collect(string what, Func<MBBindingList<EncyclopediaHistoryEventVM>> build)
        {
            MBBindingList<EncyclopediaHistoryEventVM> history = build();
            pages.Add($"{what}={history.Count}");
            times.AddRange(history.Select(h => h.HistoryEventTimeText));
        }

        if (victim != null)
        {
            var heroPage = new EncyclopediaHeroPageVM(new EncyclopediaPageArgs(victim));
            Collect("dead_hero", () => heroPage.History);
            ctx.Result("hero_page_shows_obituary", victim.EncyclopediaText?.ToString(), heroPage.InformationText,
                heroPage.InformationText == victim.EncyclopediaText?.ToString() && !string.IsNullOrEmpty(heroPage.InformationText));
        }
        Hero? ruler = Kingdom.All.FirstOrDefault(k => !k.IsEliminated)?.Leader;
        if (ruler != null)
        {
            Collect("ruler", () => new EncyclopediaHeroPageVM(new EncyclopediaPageArgs(ruler)).History);
            Collect("clan", () => new EncyclopediaClanPageVM(new EncyclopediaPageArgs(ruler.Clan)).History);
            Collect("kingdom", () => new EncyclopediaFactionPageVM(new EncyclopediaPageArgs(ruler.Clan.Kingdom)).History);
        }
        Settlement? town = Settlement.All.FirstOrDefault(s => s.IsTown);
        if (town != null)
            Collect("town", () => new EncyclopediaSettlementPageVM(new EncyclopediaPageArgs(town)).History);

        List<string> wrong = times.Where(t => !Matches(t)).Distinct().Take(10).ToList();
        ctx.Result("encyclopedia_history_dates", 0, wrong.Count, wrong.Count == 0,
            ("pages", pages.ToArray()), ("lines", times.Count), ("examples", times.Distinct().Take(5).ToArray()),
            ("wrong", wrong.ToArray()), ("format", format.ToString()));
    }

    // ---- the real encyclopedia screen, by reflection: SandBox.View is not referenced by this module ----

    private static object? EncyclopediaView()
    {
        Type? mapScreen = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "SandBox.View")
            ?.GetType("SandBox.View.Map.MapScreen", throwOnError: false);
        object? instance = mapScreen?.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
        return instance?.GetType().GetProperty("EncyclopediaScreenManager")?.GetValue(instance);
    }

    private static bool? EncyclopediaOpen()
    {
        object? view = EncyclopediaView();
        return view?.GetType().GetProperty("IsEncyclopediaOpen")?.GetValue(view) as bool?;
    }

    private static void CloseEncyclopedia()
    {
        object view = EncyclopediaView() ?? throw new InvalidOperationException("MapScreen.EncyclopediaScreenManager not found");
        MethodInfo close = view.GetType().GetMethod("CloseEncyclopedia", Type.EmptyTypes)
                           ?? throw new MissingMethodException(view.GetType().FullName, "CloseEncyclopedia");
        close.Invoke(view, null);
    }

    private static Step Wait(double seconds)
    {
        bool waited = false;
        return new Step("wait", () =>
        {
            if (waited)
                return StepResult.Done;
            waited = true;
            return StepResult.Wait(seconds);
        });
    }
}
