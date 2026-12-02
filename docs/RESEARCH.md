# Campaign date and time

How the campaign clock, calendar, seasons and pregnancy timing work, and what it takes to show dates as
`3 January 1085` with real-world seasons and a 9-month pregnancy.

Source: the decompiled index of the Bannerlord-RE repo (`D:\Reverse Engineer\Bannerlord-RE\out\decompiled`; install
reported as v1.5.7 by the modules, `PC@v1.3.4` by `package_info`; it includes NavalDLC). Paths below are relative to
that folder. Line numbers are from that decompile. This file was copied from `docs/campaign-date-time.md` in
Bannerlord-RE; this copy is the one to maintain.

## 1. How the clock works

### 1.1 One number

All campaign time is a single `long` tick counter.

- `MapTimeTracker._numTicks` is the current time (`TaleWorlds.CampaignSystem/.../MapTimeTracker.cs:9`). It is saved.
- `CampaignTime` is a struct wrapping one `long _numTicks` (`CampaignTime.cs:56`). It is saved as the raw tick count.
  `CampaignTime.Now` returns `Campaign.Current.MapTimeTracker.Now`.
- There is no stored year, season or day. Every calendar value is derived by integer division of the tick count.

### 1.2 Units come from a replaceable model

`CampaignTime.Initialize()` (`CampaignTime.cs:173`) copies the unit sizes from `Campaign.Current.Models.CampaignTimeModel`
into **static fields** once per campaign start or load. `DefaultCampaignTimeModel` gives:

| Property | Default | Fast acceleration mode |
|---|---|---|
| `TimeTicksPerMillisecond` | 10 | 10 |
| `HoursInDay` | 24 | 24 |
| `DaysInWeek` | 7 | 3 |
| `WeeksInSeason` | 3 | 2 |
| `SeasonsInYear` | 4 | 4 |
| `SunRise` / `SunSet` | 2 / 22 | 2 / 22 |
| derived `DaysInSeason` | 21 | 6 |
| derived `DaysInYear` | **84** | 24 |
| `CampaignStartTime` | `Years(1084) + Weeks(WeeksInSeason) + Hours(9)` | same formula |

Derived tick sizes: `TimeTicksPerDay = 24 * 60 * 60 * 1000 * 10`, `TimeTicksPerSeason = WeeksInSeason * DaysInWeek * TimeTicksPerDay`,
`TimeTicksPerYear = SeasonsInYear * TimeTicksPerSeason`.

Call order in `Campaign.OnInitialize` (`Campaign.cs:1294-1302`): `GameManager.OnGameStart` (mods add models here) →
models manager built → `CampaignTime.Initialize()` → for a new campaign, `MapTimeTracker = new MapTimeTracker(CampaignStartTime)`.
So a model added by a mod is already in effect when the units are read. `CampaignGameStarter.AddModel` appends, and
lookups scan from the end, so the last model added wins (`CampaignGameStarter.cs:56-76`, `GameModelsManager.cs:15`).

### 1.3 Calendar getters

All in `CampaignTime.cs:143-155`:

```csharp
GetDayOfSeason  = ticks / TimeTicksPerDay    % DaysInSeason     // 0-based
GetDayOfYear    = ticks / TimeTicksPerDay    % DaysInYear       // 0-based
GetWeekOfSeason = ticks / TimeTicksPerWeek   % WeeksInSeason
GetSeasonOfYear = (Seasons)(ticks / TimeTicksPerSeason % SeasonsInYear)   // Spring, Summer, Autumn, Winter
GetYear         = ticks / TimeTicksPerYear
```

Consequences:

- Tick 0 is the first day of **Spring** of year 0. The year number changes on the first day of Spring. Season and year
  share one origin, so this cannot be moved by a model.
- The vanilla start is day-of-year 21 of 1084, which is **Summer 1, 1084** (21 days = exactly one season).

### 1.4 Real-time speed

`Campaign.TickMapTime` (`Campaign.cs:810-841`) advances `MapTimeTracker.Tick(4320 * num)` seconds, with
`num = 0.25 * realDt` at normal speed and `* SpeedUpMultiplier` (4) at fast-forward.

| | Normal (1x) | Fast-forward |
|---|---|---|
| Game seconds per real second | 1080 | 4320 |
| One game day | 80 s | 20 s |
| One vanilla year (84 days) | 112 min | 28 min |

### 1.5 Periodic ticks

`Campaign.CreateCampaignEvents` (`Campaign.cs:946`) creates daily, hourly and quarter-hourly events, phase-aligned to
`CampaignStartTime`. The weekly tick is fired from the daily tick when
`(int)CampaignStartTime.ElapsedDaysUntilNow % DaysInWeek == 0` (`Campaign.cs:757`). There is no season or year tick.

### 1.6 Day and night

Day and night depend only on the hour of the day, which is the tick count modulo one day.

- `CampaignTime.CurrentHourInDay` and `IsDayTime` (`CampaignTime.cs:80-95`): day is `SunRise <= hour < SunSet`, 2 to 22.
- `DefaultMapWeatherModel.GetSunPosition` (`:324`): sun altitude runs 0 to 180 degrees between sunrise and sunset. The
  season only tilts the sun (`angle = 50 * seasonFactor`); it does not change sunrise or sunset hours.

Nothing in the calendar (week, season or year length, date text, pregnancy length) feeds into this. Day and night stay
the same under every option in section 5, including a changed year length.

## 2. How the date is displayed

`CampaignTime.ToString()` (`CampaignTime.cs:347`) builds the text:

```csharp
TextObject t = GameTexts.FindText("str_date_format");          // "{SEASON} {DAY}, {YEAR}"
t.SetTextVariable("SEASON", GameTexts.FindText("str_season_" + GetSeasonOfYear));
t.SetTextVariable("YEAR", GetYear.ToString());
t.SetTextVariable("DAY", (GetDayOfSeason + 1).ToString());
```

- Strings: `Modules/Native/ModuleData/module_strings.xml:150-163` (`str_date_format`, `str_season_Spring|Summer|Autumn|Winter`).
- The map bar date is `MapTimeControlVM.Date = CampaignTime.Now.ToString()` (`MapTimeControlVM.cs:248, 311`). It is
  refreshed only when `StringSameAs` reports a new day.
- The call-graph index shows no direct call sites for `CampaignTime.ToString()`, because callers reach it through
  `Object.ToString` on the struct. Other screens that print a `CampaignTime` therefore go through the same method, but
  they cannot be listed from the index.

Other places that format a date without `ToString()`:

| Place | What it prints |
|---|---|
| `CampaignSceneNotificationHelper.GetFormalDayAndSeasonText` (`:124`) | "the {DAY_ORDINAL} day of {SEASON_NAME}" |
| About 30 `SceneInformationPopupTypes/*SceneNotificationItem` classes, `KillCharacterAction.cs:282`, `KingdomManager.cs:122` | `{YEAR}` from `GetYear` directly |
| `GameOverStatsProvider.cs:30-34` | time played as years, seasons, days |

The `str_date_format` template only receives `SEASON`, `DAY` (day of season) and `YEAR`. A month name cannot be
produced by editing the XML alone; code has to compute it.

## 3. Seasons

Who reads the season:

| Consumer | Use |
|---|---|
| `DefaultMapWeatherModel.GetSeasonTimeFactorOfCampaignTime` (`:543`) | `yearProgress = ToSeasons % 4f` (hardcoded 4) drives snow and rain cover on the map |
| `DefaultMapWeatherModel.GetWinterTimeFactor`, `GetDrynessFactor` (`:513, :523`) | mission atmosphere |
| `DefaultMapWeatherModel.GetSeasonRainAndSnowDataForOpeningMission` (`:273`) | mission season; uses `GetDayOfSeason` and `DaysInSeason / 2` |
| `MapAudioManager.OnVisualTick` | sound parameter `Season` |
| `IncidentsCampaignBehaviour` (`:1513, :2437`) | two incidents gated on season |
| `CommonVillagersCampaignBehavior.cs:1120` | rumor text by `GetDayOfYear / DaysInSeason` |

Snow factor over the year (`CalculateTimeFactorForSnow`, x = seasons since Spring start): falls from 0.75 at 0 to 0 at
1.5 (mid Summer), rises to 1 at 3.5 (mid Winter), then back to 0.75 at 4. Everything is expressed in fractions of a
season, so the weather follows whatever season length the model defines.

The order Spring → Summer → Autumn → Winter and the count of 4 are fixed (the enum, plus the literal `% 4f`).

## 4. Age and pregnancy

### 4.1 Age

- `Hero.Age = _birthDay.ElapsedYearsUntilNow` (`Hero.cs:427`), i.e. `(now - birthday) / TimeTicksPerYear`.
  Birthdays are stored as absolute ticks.
- Birthdays are generated in year units: `HeroHelper.GetRandomBirthDayForAge` (`HeroHelper.cs:491`),
  `CharacterCreationCampaignBehavior` (`YearsFromNow(-age)`).
- Age thresholds (`DefaultAgeModel`): infant 3, child 6, teenager 14, adult 18, middle age 35, old 55, max 128.
- Old-age death chance is normalised per year: `1 - (1 - p)^(1 / DaysInYear)` per day
  (`DefaultHeroDeathProbabilityCalculationModel.cs:22`).

### 4.2 Pregnancy

`PregnancyCampaignBehavior` (`CampaignBehaviors/PregnancyCampaignBehavior.cs`):

1. `DailyTickHero`: a living, adult, married, non-pregnant woman rolls
   `PregnancyModel.GetDailyChanceOfPregnancyForHero` if the spouses are in the same settlement or party (NPC clans also
   pass on a 20% roll).
2. On conception, `ChildConceived` stores `DueDate = CampaignTime.DaysFromNow(PregnancyModel.PregnancyDurationInDays)`
   (`:174`). The due date is an absolute, saved `CampaignTime`.
3. `CheckOffspringToDeliver` delivers on the first daily tick after `DueDate`.

`DefaultPregnancyModel` (`GameComponents/DefaultPregnancyModel.cs`):

| Value | Default |
|---|---|
| `PregnancyDurationInDays` | **36** (Fast mode: 18) |
| Fertile age | 18 to 45 |
| Daily chance | `(1.2 - (age - 18) * 0.04) / (children + 1)^2 * 0.12 * clanFactor`, plus the Virile perk |
| Twins / stillbirth / female / mother dies | 3% / 1% / 51% / 1.5% |

Vanilla pregnancy is 36 of 84 days = **0.43 year, about 5.1 months**. In Fast mode it is 18 of 24 days = 0.75 year,
which is already 9 months.

`PregnancyDurationInDays` is also used for `KeepInHistoryTime` of `PregnancyLogEntry` and `ChildbirthLogEntry`.

## 5. Reaching the goal

Goal: `X January Y` dates, real-world season cycle, 9-month pregnancy.

### 5.1 Fixed constraints

- **Year starts at Spring.** With Northern meteorological seasons (Spring = March to May), engine day-of-year 0 is
  1 March. The engine year number then covers March to February. The calendar year must be computed for display:
  `calendarYear = GetYear + (month is January or February ? 1 : 0)`.
- **A year cannot be 365 days.** `DaysInYear = DaysInWeek * WeeksInSeason * 4`. The closest values are 364 (7 × 13 × 4)
  and 360 (for example 6 × 15 × 4).
- **Changing the year length reinterprets every saved time.** Saves hold raw ticks. Loading a vanilla save with a
  364-day year would divide every age by 4.33 and turn year 1084 into year 250. A changed year length is for new
  campaigns only, and the model must stay installed for the life of that save.
- **Harmony on tiny getters is unreliable.** `get_GetYear`, `get_GetSeasonOfYear` and similar one-line struct getters
  are candidates for JIT inlining. Patch the methods that build text instead.

### 5.2 Option A: keep the 84-day year, change only the labels (recommended)

Each season is 3 weeks, so **one week is one month**: 12 months of 7 days.

```csharp
// months in engine order, starting at Spring
static readonly string[] Months = { "March", "April", "May", "June", "July", "August",
                                    "September", "October", "November", "December", "January", "February" };

int daysPerMonth = CampaignTime.DaysInYear / 12;          // 7
int dayOfYear    = time.GetDayOfYear;
int monthIndex   = dayOfYear / daysPerMonth;
int dayOfMonth   = dayOfYear % daysPerMonth + 1;          // 1..7
int year         = time.GetYear + (monthIndex >= 10 ? 1 : 0);
// "{DAY} {MONTH} {YEAR}"
```

- Vanilla start "Summer 1, 1084" becomes **1 June 1084**.
- Pregnancy: 9 months = `0.75 * DaysInYear` = **63 days** (84 min of play at 1x, 21 min at fast-forward).
- Works on existing saves. Pregnancies already running keep their old due date.
- Game balance, ageing and weather are untouched.
- Cost: a month has only 7 days.

Variant A2, real-looking day numbers: map the 84 game days onto a 365-day calendar,
`calendarDayOfYear = dayOfYear * 365 / 84`, then walk real month lengths starting at 1 March. Dates then read like
`14 January 1085`, but each game day skips 4 or 5 calendar days.

### 5.3 Option B: a real-length year (364 days)

Replace `CampaignTimeModel` with `DaysInWeek = 7`, `WeeksInSeason = 13`. Seasons become 91 days. Display by walking
real month lengths from 1 March (one day short; drop 28 February or 31 December). Pregnancy = `0.75 * 364` = 273 days.

What changes with it:

| Area | Effect |
|---|---|
| Real time | One year = 8.1 h of play at 1x, 2 h at fast-forward. A pregnancy = 6 h at 1x. A child reaching 18 = about 146 h at 1x (vanilla: 34 h). |
| Existing saves | Broken (see 5.1). New campaigns only. |
| `CampaignStartTime` | Default formula adds `Weeks(WeeksInSeason)`, so it still lands on Summer day 1. Override it to choose the start date. |
| Daily chances | Pregnancy chance is per day, so births per year of age rise about 4.3 times unless `GetDailyChanceOfPregnancyForHero` is divided by `DaysInYear / 84`. Other daily systems (income, relation drift, skill gain) all gain 4.3 times more days per year of ageing. |
| Durations written in years | 4.3 times longer in days: peace barter and trade agreement `Years(1)`, log history `Years(4)`, story `FirstPhase` limit `Years(20)`. |
| Tournaments | `DefaultTournamentModel.GetTournamentStartChance` (`:26`) requires `hash % 3 == GetWeekOfSeason`. With 13 weeks per season, only weeks 0 to 2 qualify, so tournaments can start in 3 of every 13 weeks. Needs a model override. |
| Weather | Snow and rain scale with the season, so a winter lasts 91 days of slowed movement. |
| `LordsNeedsTutorIssue` (`:142`) | `23 - 200 / DaysInYear` changes from 21 to 23. |
| Weekly tick | Unchanged (week stays 7 days). |

Option B is a rebalance of the whole campaign, not a calendar change.

### 5.4 Hook points

| What | Where | How |
|---|---|---|
| Date text | `CampaignTime.ToString()` | Harmony prefix returning the new text (struct instance: take `ref CampaignTime __instance`) |
| "Nth day of season" text | `CampaignSceneNotificationHelper.GetFormalDayAndSeasonText` (public static) | Harmony prefix |
| Pregnancy length | subclass `DefaultPregnancyModel`, override `PregnancyDurationInDays => 0.75f * CampaignTime.DaysInYear` | `gameStarter.AddModel(...)` in the submodule's game-start callback |
| Year length (option B only) | subclass `DefaultCampaignTimeModel` | `gameStarter.AddModel(...)`; guard against loading saves made without it |
| Start date | `CampaignTimeModel.CampaignStartTime` | same model |

The scene notifications listed in section 2 print `GetYear` directly, so without the fix in section 6 they show the
engine year in January and February, one lower than the calendar year.

## 6. Closing the display gaps

### 6.1 Year off by one in January and February

Every display use of `GetYear` outside `CampaignTime.ToString()` is known (grep over the whole decompile):

| Site | Count | Text |
|---|---|---|
| `SceneInformationPopupTypes/*` title builders | 26 classes, 27 methods (`HeroExecutionSceneNotificationData` has two static creators) | `On {DAY_OF_YEAR}, {YEAR}, ...` (`module_strings.xml:4115-4205`) |
| `KillCharacterAction` death text (`:282`) | 1 | `... died in battle in {YEAR} at the age of ...` |
| `KingdomManager.CreateKingdom` (`:122`) | 1 | `... was created in {CREATION_YEAR} by ...` |

The only other callers are `HeroHelper.GetRandomBirthDayForAge` and `GetRandomDeathDayAndBirthDay`. Those are game
logic and must keep the engine year.

Fix: one Harmony **transpiler**, applied to those 29 methods, that swaps the call target:

```csharp
// before:  call instance int32 CampaignTime::get_GetYear()
// after:   call int32 Calendar::DisplayYear(CampaignTime&)
public static int DisplayYear(ref CampaignTime time) { /* GetYear + (Jan or Feb ? 1 : 0) */ }

static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> code)
{
    var getYear = AccessTools.PropertyGetter(typeof(CampaignTime), nameof(CampaignTime.GetYear));
    var display = AccessTools.Method(typeof(Calendar), nameof(Calendar.DisplayYear));
    foreach (var ins in code)
    {
        if (ins.Calls(getYear)) ins.operand = display;   // opcode stays `call`
        yield return ins;
    }
}
```

- A struct instance getter receives `this` as a managed pointer, so a static method taking `ref CampaignTime` consumes
  the same stack value. Only the operand changes. The index reports these call sites as `Call/exact`.
- Because the caller is rewritten, JIT inlining of the tiny getter does not matter.
- Target list: build it at startup by scanning method bodies in the `SceneInformationPopupTypes` namespace (plus the two
  named methods) for a call to `get_GetYear`, using `PatchProcessor.GetOriginalInstructions`. A scan keeps working if a
  game update adds a notification; a hand-written list would miss it.
- `HeroHelper` is left out on purpose.

Alternative without a transpiler: a postfix on each `TitleText` getter that sets the global `YEAR` variable again.
It works because the text is resolved later, but it needs per-class access to the private `_creationCampaignTime`
and does not cover the sites that use `TextObject.SetTextVariable`. The transpiler is less code.

### 6.2 "the Nth day of Summer"

All 27 notification builders get the day text from one function,
`CampaignSceneNotificationHelper.GetFormalDayAndSeasonText(CampaignTime)` (`:124`, public static). One Harmony prefix
that returns `{DAY} {MONTH}` fixes all of them. With 6.1 the vanilla template then reads
`On 3 January, 1085, X married Y.` No XML change is needed.

`GameOverStatsProvider` prints a duration ("N years, N seasons, N days"), not a date. It can stay.

### 6.3 Seven-day months

This one has no free fix. With 84 game days per year of age, only two of these three can hold:

1. one game day is one calendar day,
2. months have 28 to 31 days,
3. the year (ages, seasons, balance, saves) stays as in vanilla.

| Variant | Gives up | Result | Extra patches |
|---|---|---|---|
| A1: week = month | 2 | `1..7 January`. Date changes at midnight. Weekly tick falls on the 1st of each month. | none |
| A2: stretched per day | 1 | `calendarDay = dayOfYear * 365 / 84`. Real month lengths, but each midnight skips 4 or 5 dates (`1 March`, `5 March`, `9 March`). | none |
| A3: stretched continuously | 1 | `calendarDay = floor(yearFraction * 365)`. Every date appears; the date advances about every 5.5 game hours (22 s at 1x). Sunrise and sunset no longer match the date. | `MapTimeControlVM.Refresh` only rewrites `Date` when the game day changes, so it needs a postfix |
| B: 364-day year | 3 | Real dates, one per game day. New campaigns only, full rebalance (section 5.3). | section 5.3 |

A fully decoupled calendar (count one calendar day per game day from the start date, ignore the engine year) keeps 1
and 2 but breaks the season sync and makes heroes age about 4.3 years per calendar year, so it does not meet the goal.

All A variants share the same month and year code and the same patches from 6.1 and 6.2. Only the function that maps
`dayOfYear` to (day, month) differs, so the variant can be a mod setting.

## 7. Recommended design and save impact

Recommended: option A with variant A1 as the default and A2 as a setting. The mod is then:

| Part | Kind | Section |
|---|---|---|
| Month and calendar-year mapping function | pure function of `CampaignTime` | 5.2, 6.3 |
| Prefix on `CampaignTime.ToString()` | display | 5.4 |
| Prefix on `GetFormalDayAndSeasonText` | display | 6.2 |
| Transpiler on the 29 `GetYear` display sites | display | 6.1 |
| Prefix on `PregnancyCampaignBehavior.CheckOffspringToDeliver` that postpones delivery to 9 months | game logic, stores nothing | 8.4a |
| Postfix on `PregnancyLogEntry.KeepInHistoryTime` | log retention | 8.4a |
| Startup assertions for the two pregnancy patches | safety | 8.4b |

Decided: pregnancy uses the postpone patch (8.4a), not a `PregnancyModel` subclass. The model approach in 5.4 and 8.4
is kept for reference only.

Save impact:

| Change | Stored in save | Add to an existing save | Remove later |
|---|---|---|---|
| Date text, month names, calendar year | nothing | safe | safe; dates read "Summer X, Y" again |
| Seasons | not changed at all | - | - |
| Day and night | not changed at all | - | - |
| Pregnancy length (postpone patch) | nothing; the save keeps vanilla due dates | safe; running pregnancies become 9 months at once | safe; vanilla behaviour returns in full, overdue pregnancies deliver on the next daily tick |
| Year length (option B) | every stored time is reinterpreted | **breaks the save** | **breaks the save** |

The mod adds no saveable types, so a save made with it still loads without it.

Gameplay effect of the recommended design: pregnancy takes 1.75 times as long (63 instead of 36 days), so clans have
somewhat fewer children over time. Everything else is text.

Sections 8.4 and 8.6 describe the model approach where they mention 63-day due dates stored in the save; with the
postpone patch those remarks do not apply.

## 8. Working with an existing save

This section traces what happens when the recommended mod (section 7) is added to a campaign already in progress,
and when it is removed again.

### 8.1 Loading: the mod is active from the first frame

`Campaign.OnInitialize` runs the same start sequence for a new and a loaded campaign (`Campaign.cs:1287-1297`):

1. `GameManager.InitializeGameStarter` → every submodule's `InitializeGameStarter`.
2. `GameManager.OnGameStart` → `MBGameManager.OnGameStart` (`MBGameManager.cs:145`) calls every submodule's
   `OnGameStart(game, gameStarter)`.
3. The models manager is built from the starter's model list.
4. `CampaignTime.Initialize()` reads the units.

So a `PregnancyModel` added in the mod's `OnGameStart` is in effect on a loaded save, before any behavior ticks.
Models are not saved; they are rebuilt on every load. The Harmony patches are process-wide and do not depend on the save.

No vanilla module replaces `PregnancyModel` or `CampaignTimeModel` (only the `Default*` classes derive from them).
Another mod might. The last model added wins, so load order decides; the mod's `SubModule.xml` should load after
such mods, or the mod should detect a foreign model and leave it alone.

### 8.2 The "Module Mismatch" prompt

The save metadata lists the modules it was made with (`MBSaveLoad.cs:303`). On load,
`SandBoxSaveHelper.CheckMetaDataCompatibilityErrors` (`SandBoxSaveHelper.cs:137`) compares that list with the active
modules and reports modules that are missing, added, or at a different version.

- Adding the mod (and Harmony, if it was not there) gives a **Module Mismatch** inquiry: "Do you want to load the saved
  game with different modules?" with Yes and Cancel (`:99-131`). Yes loads normally.
- Loading is refused only for `StoryMode` or `NavalDLC` removed, or `NavalDLC` added (`ModuleHelper.cs:18-20`). A
  third-party mod never blocks.
- The next save records the new module list, so the prompt appears once. Removing the mod later shows it once more.
- Bumping the mod's version also triggers the prompt (version mismatch type).

### 8.3 What is recomputed and what is frozen

Dates fall in two groups: values stored as a `CampaignTime` and formatted when shown, and text that was built once
and saved as a string.

| Data | Stored as | With the mod on an old save |
|---|---|---|
| Current date on the map bar | ticks | new format at once |
| Encyclopedia history lines | `LogEntry.GameTime` (`CampaignTime`), printed with `GameTime.ToString()` (`EncyclopediaHistoryEventVM.cs:49`) | **all past events show the new format** |
| Map notifications (marriage, birth, death) | carry a `CampaignTime` | new format |
| Scene notifications | `_creationCampaignTime` is not a saved field; items are built when the event fires | new format for events from now on |
| Hero birthdays, ages, due dates, quest deadlines | ticks | unchanged values, new format where shown as a date |
| Hero obituary (`Hero.EncyclopediaText`, set by `KillCharacterAction.CreateObituary`) | saved text with the year already inserted as a string | **frozen**: deaths before the mod keep the engine year |
| Player-founded kingdom text (`Kingdom.EncyclopediaText`, `KingdomManager.CreateKingdom`) | saved text with the year inserted | **frozen**, same as above |
| Save list "Day : N" | metadata `DayLong`, days since `CampaignStartTime` (`SaveHandler.cs:179`) | not a date; unchanged |

The frozen texts only hold a year number. They differ from the calendar year only for events that happened in January
or February (2 months of 12), and then by one. The same applies in reverse after removing the mod: obituaries written
with the mod keep the calendar year. This is cosmetic and not worth migrating.

### 8.4 Pregnancies already in progress

- Each pregnancy stores `DueDate` as an absolute time (`PregnancyCampaignBehavior.Pregnancy`, saveable field 3).
  The model is only read at conception. Running pregnancies therefore deliver on their original 36-day schedule.
- For up to 36 days after installing, old (36-day) and new (63-day) pregnancies coexist. After that all are 63 days.
- Rewriting existing due dates is possible only through reflection (`_heroPregnancies` is private, `DueDate` is
  `readonly`). It is not recommended: it adds risk for a difference that disappears on its own.
- `PregnancyLogEntry` and `ChildbirthLogEntry` compute `KeepInHistoryTime` from the model when asked, so existing log
  entries are simply kept a little longer.
- With "life and death cycle" disabled in the campaign options, `DailyTickHero` skips pregnancy entirely. The model
  change then has no effect.

### 8.4a Chosen design: postpone delivery instead of changing the model (fully reversible)

8.4 describes the model-replacement approach, where a pregnancy conceived with the mod carries a 63-day due date in
the save even after the mod is removed. If removal must restore vanilla behaviour completely, do not touch the model:

- Leave `PregnancyModel` alone. The save keeps vanilla due dates (conception + 36 days).
- Harmony prefix on `PregnancyCampaignBehavior.CheckOffspringToDeliver(Pregnancy)` (`:141`): skip the original while
  `pregnancy.DueDate + extra` is still in the future, with
  `extra = 0.75 * DaysInYear - PregnancyModel.PregnancyDurationInDays` (27 days by default, 0 in Fast mode).

Properties:

- **No stored data at all.** The conception date is implied by the vanilla due date, so nothing extra needs saving and
  there is nothing to keep in sync when an older save is loaded.
- Adding the mod: pregnancies already running are extended to 9 months at once. No mixed period.
- Removing the mod: every due date in the save is the vanilla one. Pregnancies past day 36 deliver on the next daily
  tick (a small burst of births on the first day), the rest at day 36.

Costs:

- `Pregnancy` is an internal nested class and the method is private. The patch must target it by name and read
  `DueDate` by reflection, so it is more exposed to game updates than a model subclass. Accepted; guarded by the
  assertions in 8.4b.
- `PregnancyLogEntry.KeepInHistoryTime` (`PregnancyLogEntry.cs:19`) is `PregnancyDurationInDays + DaysInWeek` = 43
  days. `LogEntryHistory` (`:62`) drops an entry once `GameTime + KeepInHistoryTime` is past, so the "is pregnant"
  line would disappear about 20 days before the birth. Fix: Harmony postfix on the getter that adds the same `extra`.
  Dropping is a real removal from the save, so entries that expired before the mod was installed do not come back.
  After removing the mod, entries older than 43 days are dropped on the next purge; nothing else changes.
- `ChildbirthLogEntry.KeepInHistoryTime` is `PregnancyDurationInDays * 2`, counted from the birth. It needs no patch.
- Nothing else reads `_heroPregnancies` or `DueDate`, so no other system sees the difference.

### 8.4b Assertions for the pregnancy patches

Check the expected shape once at startup, before patching. If any check fails, do not apply the two pregnancy patches,
show one warning, and leave pregnancy at vanilla. The date patches are independent and stay on.

| Check | Expected |
|---|---|
| Nested type `PregnancyCampaignBehavior+Pregnancy` | exists |
| Field `Pregnancy.DueDate` | exists, type `CampaignTime` |
| Method `PregnancyCampaignBehavior.CheckOffspringToDeliver` | exists, instance, returns `void`, exactly one parameter of type `Pregnancy` |
| Body of that method | still reads `DueDate` and calls `CampaignTime.get_IsFuture` (IL scan); catches a rewrite that keeps the signature |
| `PregnancyLogEntry.KeepInHistoryTime` getter | exists, returns `CampaignTime` |
| `PregnancyModel.PregnancyDurationInDays` | exists, returns `float` |

At run time the prefix also wraps its own logic in a try/catch that lets the original run on any error. A failure in
either layer therefore ends in vanilla behaviour, which matches what removing the mod does.

A separate side file (data outside the save, keyed by campaign id) was considered and rejected: it goes out of sync
whenever an older save is loaded, and this approach needs no data anyway. What happens to a removed mod's own
`SyncData` entries inside the save was not checked.

### 8.5 Campaign settings the mapping must handle

The date mapping must not assume 84 days per year.

| Save type | `DaysInYear` | Month length with `DaysInYear / 12` | 9-month pregnancy |
|---|---|---|---|
| Default | 84 | 7 days | 63 days |
| Fast acceleration mode (`CampaignOptions.AccelerationMode`, saved) | 24 | 2 days | 18 days, same as vanilla |
| Another mod changed the year | any | may not divide by 12 | `0.75 * DaysInYear` |

Use `monthIndex = dayOfYear * 12 / DaysInYear` (proportional) instead of a fixed divisor, so a year length that is not
a multiple of 12 still gives 12 months in order. Compute the pregnancy length from `CampaignTime.DaysInYear`, never as
a constant.

Other inputs the formatter will meet:

- `CampaignTime.Never` (`long.MaxValue`) and `CampaignTime.Zero`. The formatter must not throw on either.
- Negative tick values from subtraction (`a - b`). C# `%` returns a negative remainder, which would index the month
  table out of range. Normalise before indexing.
- A formatter that throws inside `ToString()` would break every screen that shows a date. Wrap it and fall back to
  the vanilla text.

### 8.6 Removing the mod

- The mod defines no saveable types and no campaign behavior with `SyncData`, so the save contains nothing that needs
  the mod's DLL.
- After removal: the Module Mismatch prompt once, dates read "Summer X, Y" again, new pregnancies take 36 days,
  running ones finish on their stored date.
- This holds only while the mod stays as designed. Adding a campaign behavior with saved state, or a saveable type,
  would end the free removal.

### 8.7 Summary

| Question | Answer |
|---|---|
| Can it be added mid-campaign? | Yes. One Module Mismatch prompt. |
| Is any existing data rewritten? | No. |
| Do past events get the new dates? | Yes, except obituary and kingdom-creation text, which keep their year number. |
| Do current pregnancies change? | No. Only pregnancies conceived after installing. |
| Can it be removed? | Yes, with one prompt. |
| What would break a save? | Changing the year length (option B), in either direction. |

## 9. Not verified, and what to test

Not verified:
- Whether a mod `module_strings.xml` can override `str_date_format` by reusing the id was not checked. It is not needed
  for the options above.
- The transpiler in 6.1 was not built. The IL shape (`call` on the struct address) is taken from the index, not from
  a disassembly of each of the 29 methods.
- Whether Harmony patches `CampaignTime.ToString()` (an override on a struct) cleanly in this build.
- Nothing here was run in game. All behaviour is read from decompiled code.

First things to check with a prototype:

1. The map bar shows the new date and updates at midnight.
2. Other screens that print a date (encyclopedia, logs, tooltips, save list) use the new text. Their call sites cannot
   be listed from the index (section 2), so each has to be looked at.
3. A scene notification in January or February shows the calendar year (marriage and birth are the easiest to trigger).
4. A new pregnancy gets a due date 63 days ahead; one that was already running keeps its date.
5. Removing the mod and loading the save works.
   Also: a Fast-mode save shows 2-day months, and the encyclopedia history of an old save shows past events in the new
   format.
6. Month names in a non-English game language. They need their own translated strings.
