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
  `Object.ToString` on the struct. An IL scan lists them instead; the complete list is in section 11.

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

## 7. Recommended design and save impact (superseded by section 19)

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
2. The five screens that print a date (section 11.1) use the new text.
3. A scene notification in January or February shows the calendar year (marriage and birth are the easiest to trigger).
4. A new pregnancy gets a due date 63 days ahead; one that was already running keeps its date.
5. Removing the mod and loading the save works.
   Also: a Fast-mode save shows 2-day months, and the encyclopedia history of an old save shows past events in the new
   format.
6. Month names in a non-English game language. They need their own translated strings.

## 10. Goals as of 2026-12-03

| Goal | Status | Section |
|---|---|---|
| Date reads `X March Y AD`; the era text can be set by another mod | designed | 12, 14 |
| Pregnancy lasts 9 months | designed (postpone patch) | 8.4a |
| Season cycle "every 4 months" | **open question**, two readings | 13 |
| Every date string in the encyclopedia, quests and NPC talk follows the calendar | all sites listed | 11 |
| API for third-party mods | designed | 14 |
| Save compatible, can be added and removed | holds for everything except the options marked in 15 | 15 |
| AGPLv3 | `LICENSE` added; one decision open | 16 |

## 11. Every place that shows a date (IL scan)

`tools/DateSiteScan` reads the IL of the managed game assemblies (`TaleWorlds.*.dll` and the official modules' DLLs) and reports every `constrained. CampaignTime` +
`callvirt ToString`, every `box CampaignTime`, and every call to a calendar getter. Run:
`dotnet run Program.cs -- "<game install path>"` in that folder. Results for this install:

### 11.1 Callers of `CampaignTime.ToString()`

| Caller | Screen | Fixed by the `ToString` prefix |
|---|---|---|
| `MapTimeControlVM.RefreshValues`, `.Refresh` | map bar date | yes |
| `EncyclopediaHistoryEventVM.RefreshValues` | encyclopedia history lines (hero, clan, kingdom, settlement pages) | yes |
| `KingdomWarLogItemVM.RefreshValues` | kingdom diplomacy war log | yes |
| `BattleWreckageCampaignBehavior.game_menu_battle_remains_init` | battle remains menu, `Date: {DATE}` | yes |
| `Campaign.DailyTick` | debug log line only | yes (harmless) |

That is the whole list. 162 of the 164 `box CampaignTime` sites are save-system code (`AutoGenerated*`); the other two
are `MBCampaignEvent.CheckUpdate` (event arguments) and `AlleyCampaignBehavior.StartNewAlleyAttack` (a `String.Format`
for a debug message). No game code formats a `CampaignTime` through string concatenation or interpolation.

### 11.2 Callers of the calendar getters

| Getter | Display callers | Logic callers (leave alone) |
|---|---|---|
| `GetYear` | 27 scene notification builders, `KillCharacterAction.CreateObituary`, `KingdomManager.CreateKingdom`, `CampaignTime.ToString` | `HeroHelper.GetRandomBirthDayForAge`, `GetRandomDeathDayAndBirthDay` |
| `GetSeasonOfYear` | `ToString`, `GetFormalDayAndSeasonText` | weather model (3), `MapAudioManager`, 2 incidents |
| `GetDayOfSeason` | `ToString`, `GetFormalDayAndSeasonText` | weather model |
| `GetDayOfYear` | none | `HeroHelper`, villager rumor selection |
| `GetWeekOfSeason` | none | tournament model |
| `GetHourOfDay` | time-of-day tooltip (Morning, Noon, ...) | party training |

This confirms the count in 6.1 (29 methods) and shows nothing else reads the year or the season for display.

### 11.3 Texts that show a duration, not a date

These print a number of hours or days and stay correct under option A, because a game day is still a day.

| Text | Source |
|---|---|
| Quest log age: "Today", "Yesterday", "N days ago" | `JournalLog.GetTimeText` |
| Quest time left | `QuestItemVM.UpdateRemainingTime` |
| Issue and quest dialogue: "N days" | `{NUMBER_OF_DAYS}`, `{QUEST_DURATION}`, `{DURATION}`, `{DAY_COUNT}`, `{TRIBUTE_DURATION}`, `{DURATION_IN_DAYS}` |
| Truce, war, workshop, building, patrol, recruitment, alley timers | the `DAY`, `DAYS`, `HOUR`, `HOURS`, `REMAINING_DAYS` variables |
| Save list "Day N" | `SavedGameVM`, days since campaign start |
| End screen "N years, N seasons, N days" | `GameOverStatsProvider`; optional patch to print months instead of seasons |

No text variable named `WEEK`, `WEEKS`, `MONTH` or `MONTHS` exists in the game. No code prints a duration in weeks,
which matters because under variant A1 a 7-day week is a month.

### 11.4 Fixed prose that mentions time

Static sentences; no code fills in a date. Listed so the choice to leave them is explicit.

| Text | Where | Note |
|---|---|---|
| "the great Battle of Pendraic in the year 1077" | `BannerInvestigationQuest.SetDialogs` (`{=hFYG3lXw}`) | the only hardcoded year. Wrong if a mod sets a year offset (12.2); that mod must replace the line |
| Mercenary contract "no less than three months", "extended month by month" | `LordConversationsCampaignBehavior:279, 285` | flavour only |
| Village rumors about spring, summer, harvest, winter | `CommonVillagersCampaignBehavior.GetPossibleRumors`, chosen by `GetDayOfYear / DaysInSeason` | follows the engine season, so it matches the months |
| "the coming winter", "last winter", "this season", "a week back", "a few years ago" | issue dialogue (`HeadmanNeedsGrain`, `DraughtAnimals`, `LordNeedsHorses`, ...) | not tied to the clock |
| Settlement and wanderer backstory ("40 years ago", "the short rainy season") | XML lore | not tied to the clock |

### 11.5 Result for the goal "all strings"

- Encyclopedia: history lines are covered by the `ToString` prefix. Obituary and kingdom-creation text are covered by
  the `GetYear` transpiler for new entries; old entries are frozen (8.3). The encyclopedia shows no birth date, only age.
- Quests: only durations and "N days ago". Nothing to change.
- NPC talk: only fixed prose. Nothing to change, except the one hardcoded year if a year offset is used.
- Scene notifications: transpiler (6.1) plus the day-text prefix (6.2).

## 12. Era text and year offset

### 12.1 Era text ("AD")

The mod's own format string replaces `str_date_format`:

```xml
<string id="str_wdt_date_format" text="{=wdt_date}{DAY} {MONTH} {YEAR}{?HAS_ERA} {ERA}{?}{\?}" />
<string id="str_wdt_month.1" text="{=wdt_m1}January" />   <!-- .1 to .12 -->
<string id="str_wdt_era_after" text="{=wdt_ad}AD" />
<string id="str_wdt_era_before" text="{=wdt_bc}BC" />
```

- The word order and the era are then translatable per language and replaceable through the API (section 14).
- Do not reuse the id `str_date_format`. `GameText.AddVariationWithId` (`GameText.cs:61`) appends a second variation
  when the text differs, and `DefaultText` returns the first one (Native's). Whether the XML merge replaces the node
  before that was not checked; a new id avoids the question.

Sentence texts (`On {DAY_OF_YEAR}, {YEAR}, X married Y`) receive the year as an `int`:
24 sites call `GameTexts.SetVariable("YEAR", time.GetYear)`, 5 call `TextObject.SetTextVariable` and 1 passes
`GetYear.ToString()`. Two ways to handle the era there:

| Way | Result | Cost |
|---|---|---|
| Swap only `get_GetYear` (6.1) | `On 3 January, 1085, X married Y.` No era in sentences. | none; recommended default |
| Also swap the following `SetVariable(string, int)` call for the `(string, string)` overload | `On 3 January, 1085 AD, ...` | transpiler must match a two-instruction pattern and fall back to the first way when it does not match |

A year before the era start cannot be shown correctly as an `int` (`-50`). The second way is needed only if a mod
uses years before year 1.

### 12.2 Year offset

`displayYear = engineYear + (January or February ? 1 : 0) + YearOffset`.

- Pure display. The save is not touched; it works on any save and reverts when the setting is removed.
- This is the safe way for a total-conversion mod to say "this campaign starts in 1257 AD".
- For `displayYear <= 0`, print `1 - displayYear` with the "before" era text.
- Obituary and kingdom-creation texts written while an offset was active keep that year as text (8.3).

## 13. Seasons "every 4 months"

Two readings of this goal. They lead to different mods.

**Reading 1: four seasons in a 12-month year.** Already true in option A. A season is 3 weeks and a week is a month,
so each season is 3 months: Spring = March to May, Summer = June to August, Autumn = September to November,
Winter = December to February. Nothing to build.

**Reading 2: a season lasts 4 months (3 seasons per year).** Possible with a `CampaignTimeModel` subclass returning
`WeeksInSeason = 4`, `SeasonsInYear = 3`. `DaysInYear` stays 7 × 4 × 3 = 84, so years, ages and stored times keep
their meaning. What breaks:

| Area | Effect |
|---|---|
| Season enum | `GetSeasonOfYear` returns 0..2 only. Winter never occurs, or one of the other three must be dropped by remapping. |
| Weather | `GetSeasonTimeFactorOfCampaignTime` uses the literal `% 4f` on `ToSeasons`. Snow would follow a 112-day cycle and drift against the 84-day year. Needs a weather model override. |
| Tournaments | `hash % 3 == GetWeekOfSeason`: no town starts a tournament in week 3 of each season. Needs a model override. |
| `CampaignStartTime` | default formula adds `Weeks(WeeksInSeason)`: 28 days instead of 21. Affects only what reads the start time (14.3). |
| Removal | the model is not saved, so removing the mod restores 4 seasons at once. Safe for the save, but the season jumps. |
| Existing saves | load without damage; the season shown for today's date changes. |

Reading 2 touches game logic (weather, tournaments) and is no longer a text-only mod. Recommended: reading 1.

## 14. Public API for other mods

### 14.1 Shape

One static class in the mod's assembly. A dependent mod references the DLL and lists the module as a dependency:

```xml
<DependedModules>
  <DependedModule Id="WarbandDateTime" DependentVersion="v1.0.0" />
</DependedModules>
```

```csharp
namespace WarbandDateTime.Api
{
    public readonly struct CalendarDate { public int Day, Month, Year; public bool BeforeEra; }   // Month 1..12

    public sealed class CalendarProfile
    {
        public TextObject EraAfter;          // "AD"; null or empty hides the era
        public TextObject EraBefore;         // "BC"
        public int YearOffset;               // added to the calendar year (12.2)
        public int FirstMonthOfSpring = 3;   // month number at engine day-of-year 0
        public TextObject[] MonthNames;      // 12 entries, January first; null keeps the defaults
        public TextObject DateFormat;        // variables DAY, MONTH, YEAR, ERA, HAS_ERA; null keeps the default
        public MonthMode MonthMode;          // WeekIsMonth (A1) or Stretched (A2), section 6.3
        public float PregnancyMonths = 9f;   // 0 turns the pregnancy patch off
    }

    public static class Calendar
    {
        public const int ApiVersion = 1;

        public static CalendarProfile Profile { get; }                       // the active profile, read-only view
        public static void SetProfile(string ownerModuleId, CalendarProfile profile, int priority = 0);
        public static void ClearProfile(string ownerModuleId);
        public static event Action ProfileChanged;

        public static CalendarDate ToDate(CampaignTime time);
        public static CampaignTime FromDate(int day, int month, int year);  // inverse of ToDate, start of that day
        public static string Format(CampaignTime time);                     // same text as the patched ToString()
        public static TextObject MonthName(int month);
        public static int DisplayYear(CampaignTime time);
    }
}
```

Rules that keep the API save-neutral:

- The API holds no campaign state. A profile lives in a static field and is set again by its owner on every start
  (`OnSubModuleLoad` or `OnGameStart`). Nothing is written to the save.
- `FromDate` returns a plain `CampaignTime`. A caller may store it in its own save data; it is an absolute tick count
  and stays valid if the profile changes later. Only its label moves.
- Highest priority wins; equal priority, last caller wins. The winner's module id is logged once.
- Every public method catches its own errors and falls back to the vanilla text.
- A user setting (config file or MCM, if present) sits at the lowest priority, so a total conversion can override it.

### 14.2 What "change the time" can mean

| Request from another mod | Offered | How |
|---|---|---|
| Different era name, month names, word order | yes | `CalendarProfile` |
| Campaign reads as another year (1257 AD) | yes | `YearOffset`, display only |
| Year starts in another month (Southern hemisphere, custom world) | yes | `FirstMonthOfSpring` |
| Convert between date and `CampaignTime` (schedule an event on 25 December) | yes | `ToDate`, `FromDate` |
| Different pregnancy length | yes | `PregnancyMonths` |
| New campaign really starts on another tick (start in Winter) | not in version 1 | see 14.3 |
| Move the clock of a running campaign | no | see 14.4 |
| Different year or season length | no | breaks saves (5.1) or game logic (13) |

### 14.3 Real start date

`CampaignTimeModel.CampaignStartTime` sets the first tick of a new campaign (`Campaign.cs:1302`). It is not saved; the
game asks the model again on every load. Its readers:

| Reader | Use |
|---|---|
| `Campaign.cs:757` | weekly tick phase: `ElapsedDaysUntilNow % DaysInWeek` |
| `Campaign.cs:948` | phase of the daily, hourly and quarter-hourly events |
| `SaveHandler.cs:179` | save list "Day N" |
| `StatisticsCampaignBehavior.cs:669` | total time played |
| `FoodConsumptionBehavior.cs:163` | skips food use on the first day |
| `KingdomDecisionProposalBehavior.cs:63` | no proposals in the first 5 days |
| `LocateAndRescueTravellerTutorialQuest.cs:444` | tutorial timing |

A model that changes the start time must stay installed: when it is removed, the start time reverts and "Day N", time
played and the tick phases shift. That conflicts with the remove-at-will goal, so the mod itself should not ship one.
A dependent mod can add its own `CampaignTimeModel` and take that responsibility. `YearOffset` covers the common case
without it.

### 14.4 Moving the clock

Not offered. `MapTimeTracker` is internal and `_numTicks` is private (`MapTimeTracker.cs:9`). The game has no method
that sets the time, and every deadline, birthday, due date and log time in the save is an absolute tick count. A jump
forward would expire all of them in one tick; a jump back would make ages and elapsed times negative.

## 15. Save compatibility of the new parts

| Part | Stored in save | Add mid-campaign | Remove |
|---|---|---|---|
| Era text, month names, date format | nothing | safe | safe |
| Year offset | nothing (frozen year text in new obituaries, 8.3) | safe | safe |
| API profile set by another mod | nothing | safe | safe; removing that mod returns the user's own settings |
| Dates a dependent mod stores from `FromDate` | that mod's own data | its concern | its concern |
| 3-season model (13, reading 2) | nothing | loads; season jumps | loads; season jumps |
| Real start date model (14.3) | nothing, but re-read on every load | new campaigns only | shifts day counter and tick phases |

The rule from 8.6 still holds: no saveable type, no campaign behavior with `SyncData`.

## 16. Licence

`LICENSE` holds the AGPLv3 text (from gnu.org). It replaced GPLv3 so that a service built on this code, such as a
co-op server that players pay to use, has to offer its source to the players who use it over the network (AGPLv3
section 13). Plain GPLv3 asks for source only when the program itself is distributed. Notes, not legal advice:

- Harmony (`Lib.Harmony`) is MIT, which AGPLv3 accepts.
- The mod links to the game's proprietary assemblies. The usual practice for GPL-family game mods is an additional
  permission under section 7 that allows combining the mod with the game and its official modules. Without it,
  the licence text read strictly does not allow distributing the combined work.
- **Open decision:** a mod that only calls the API from its own DLL. Under plain AGPLv3 it is arguably a combined
  work and would have to be AGPL-compatible. If the intent is "copying this code requires open source, calling the
  API does not", add a second section 7 permission for use of the `WarbandDateTime.Api` namespace, or put the API in
  a small LGPLv3 assembly. If the intent is that dependents are open source too, plain AGPLv3 already says so.

## 17. `System.DateTime`, leap years and the Julian calendar

Not built or run; reasoning from the engine constraints in section 5.1 and the .NET calendar classes.

### 17.1 What the engine allows

The engine year has a fixed length (`DaysInWeek * WeeksInSeason * SeasonsInYear`). A year that is one day longer every
fourth year cannot exist in game time. Leap years can only exist in the **mapping** from ticks to a date label. That
keeps them display-only: nothing is stored, and the save rules of section 15 are unchanged.

### 17.2 Per month mode

| Month mode | Leap day | `DateTime` fields | `DateTime` arithmetic |
|---|---|---|---|
| A1, week = month | never shown (a month has 7 days) | valid, equal to the label | wrong (section 14, `AddDays` leaves the calendar) |
| Stretched (A2/A3) | shown in leap years | valid, equal to the label | correct in calendar terms |

### 17.3 Stretched mapping through `DateTime`

Use `DateTime` as the linear axis and let .NET supply month lengths and leap years:

```csharp
// engine year N runs from the first month of spring of display year Y to the same day one year later
DateTime start = new DateTime(Y, FirstMonthOfSpring, 1);
DateTime end   = start.AddYears(1);                        // 365 or 366 days later
DateTime date  = start + TimeSpan.FromTicks((long)((end - start).Ticks * yearFraction));
```

- No leap-year code is needed. With spring on 1 March the leap day is the last day of the engine year.
- The mapping is monotonic and one-to-one, so `FromDateTime` is its exact inverse and every `DateTime` in range has a
  game time. One game tick is about 4,350 `DateTime` ticks, so a round trip from game time is exact after rounding.
- `AddMonths`, `AddYears` and date comparison then work. `AddMonths(9)` is 0.75 of a year in game time, which is the
  pregnancy length.
- A `TimeSpan` between two such values is calendar time, not game time: one game day is 365 / 84 = 4.35 calendar days.
  Durations in game days must still come from `CampaignTime`.
- The time of day of the stretched `DateTime` is not the game hour (a game day spans about 104 calendar hours). The
  game hour stays `CampaignTime.GetHourOfDay`.
- Display: take the label at the start of each game day (variant A2), so the date changes at midnight and skips 4 or 5
  dates. The API mapping stays continuous.

### 17.4 Requirements for `DateTime` compatibility

| Requirement | Reason |
|---|---|
| Month mode Stretched | A1 dates are valid `DateTime` values but arithmetic on them is not |
| Display year between 1 and 9999 | `DateTime` range; years before the era need `CalendarDate` |
| Game hour kept separate from the `DateTime` time of day | see 17.3 |
| Text through `Calendar.Format`, not `DateTime.ToString` | month names and era come from the game language and the profile |
| Target framework API only | the game runs on .NET Framework 4.7.2: `DateTime` and `System.Globalization` calendars exist, `DateOnly` does not |

### 17.5 Julian and Gregorian

`DateTime` is always proleptic Gregorian: it has no gap, and 4 October 1582 is followed by 5 October. The historical
skip (4 October 1582 → 15 October 1582; 2 September 1752 → 14 September in Britain) exists only as a labelling rule.

- A campaign in 1084 would historically use the Julian calendar. In that century Julian dates are 6 days behind the
  proleptic Gregorian ones (7 days from 1100), and the leap rule differs: every fourth year, so 1100 is a leap year in
  Julian and not in Gregorian.
- .NET has `System.Globalization.JulianCalendar`. `new DateTime(y, m, 1, julian)` gives the anchor of 17.3 and
  `julian.GetYear/GetMonth/GetDayOfMonth(date)` gives the label. `DateTime` stays the linear axis.
- A switch-over can use the same code: anchors and labels from the Julian calendar before the cut-over date and from
  the Gregorian one after it. The engine year that contains the cut-over then has 355 label days, and the skipped
  dates never appear.
- Profile setting: `CalendarSystem = Gregorian | Julian | JulianUntil(cutOverDate)`.
- A caller that receives a `DateTime` from a Julian profile must read it with the same calendar; `dt.Month` would give
  the Gregorian month. `ToDate` (returning `CalendarDate`) hides this.
- A vanilla campaign needs 498 game years to go from 1084 to 1582. The cut-over matters only for a mod that sets a
  year offset near it.
- In mode A1 none of this is visible: no leap day, no skipped days.

## 18. One calendar day per game day ("Warband style")

Requested 2026-12-03: the stretched mode (dates skipping 4 or 5 days each midnight) was rejected as odd. This is
option 1 of the three in section 6.3 held fixed, so one of the other two must give. Not built or run.

### 18.1 Variant W: detached calendar

The calendar ignores the engine year. One anchor ties a tick to a date, and every game day after it is the next
calendar day:

```csharp
long gameMs   = (time.NumTicks - AnchorTicks) / CampaignTime.TimeTicksPerMillisecond;
DateTime date = AnchorDate.AddMilliseconds(gameMs);          // one game day = one calendar day
```

- Anchor: the vanilla start tick (`CampaignStartTime`) = a configurable date, default 1 June 1084. It is a constant,
  not saved, so it works on existing saves and the mod stays removable.
- Real month lengths and leap years come from `DateTime`. Julian and the cut-over (17.5) work the same way.
- `DateTime` compatibility is complete: the mapping is linear, so `AddDays`, `TimeSpan`, time of day and comparison
  are all exact. This replaces the requirements in 17.4.
- The engine still runs its 84-day year underneath. A calendar year is 365 / 84 = 4.35 engine years:

| Engine system | Seen against the calendar | Can it follow the calendar? |
|---|---|---|
| Ageing (`Hero.Age`) | a hero ages 4.35 years per calendar year | no. Age is derived from stored birthday ticks; rescaling it changes every existing hero's age |
| Seasons and weather | snow comes and goes 4.35 times per calendar year | yes: a `MapWeatherModel` subclass that takes the season from the calendar month. Models are not saved, so it stays removable. A winter then lasts about 90 game days (2 h of play at 1x) |
| Other season readers | `MapAudioManager`, 2 incidents, villager rumors, mission season | small patches, or left on the engine season |
| Pregnancy | 9 calendar months = 273 game days (6 h at 1x), during which the mother ages 3.25 years | choose: 273 days, or keep 63 days (about 2 calendar months) |
| Obituary "died in 1085 at the age of 61" | year from the calendar, age from the engine | consistent per line, not across lines |

### 18.2 Variant Y: real year length (option B, section 5.3)

Engine year of 364 days (7 × 13 × 4). Age, seasons, pregnancy and dates all agree. New campaigns only, the mod cannot
be removed, and the campaign is rebalanced (one year = 8.1 h at 1x; a child reaching 18 = about 146 h).
The calendar label can still be detached as in 18.1 to get 365 and 366-day years; it then drifts from the engine
season by 1.25 days per year.

A 365-day engine year is only possible as 5 × 73 × 1 (one season per year), which removes seasons from the engine.

### 18.3 Choice

| | W: detached | Y: real year |
|---|---|---|
| One date per game day, real months, leap years, `DateTime` | yes | yes |
| Add to and remove from a running save | yes | no |
| Age matches the calendar | **no** | yes |
| Seasons match the calendar | with a weather model | yes |
| Game balance | unchanged (W with engine seasons) | fully changed |

## 19. Variant W design (superseded by section 20)

Decisions: detached calendar with one date per game day (18.1); seasons follow the calendar; pregnancy is 9 calendar
months and the length can be set through the API. This replaces the recommendation in section 7 and the default month
mode in section 14 (`WeekIsMonth` and `Stretched` become optional modes). Not built or run.

Known and accepted: ageing stays on the 84-day engine year, so a hero ages 4.35 years per calendar year (18.1).

### 19.1 Calendar

- `date = AnchorDate + (game days since AnchorTicks)`, time of day unchanged.
- Default anchor: vanilla `CampaignStartTime` = 1 June 1084, 09:00. Both values are constants in the profile.
- On an existing save the date is computed from the same anchor. A vanilla save on the first day of engine year 1090 (483 days after
  the start) reads 27 September 1085.
- Profile additions: `AnchorDate`, `CalendarSystem` (17.5). `YearOffset` is no longer needed; a mod sets `AnchorDate`.
- The `GetYear` display transpiler (6.1) stays, with `DisplayYear` returning the calendar year.

### 19.2 Seasons from the calendar

Season position, in seasons since a fixed spring start:

```csharp
// Y = the year whose 1 March is the last one at or before `date`
DateTime start = new DateTime(Y, 3, 1), end = start.AddYears(1);
double calendarSeasons = Y * 4.0 + 4.0 * (date - start).Ticks / (end - start).Ticks;
// season index = (int)(calendarSeasons % 4): 0 Spring, 1 Summer, 2 Autumn, 3 Winter
```

Each season is a quarter of the year (91.25 days), so the boundaries fall within 2 days of 1 June, 1 September and
1 December.

A `MapWeatherModel` subclass is not enough: three of the four season readers in `DefaultMapWeatherModel` are private.
Use the call-swap transpiler of 6.1 instead, with three replacement functions:

| Original call | Replacement returns |
|---|---|
| `get_ToSeasons` | `calendarSeasons` |
| `get_GetSeasonOfYear` | calendar season index |
| `get_GetDayOfSeason` | `fraction of season * CampaignTime.DaysInSeason` (callers compare it with `DaysInSeason / 2`) |
| `get_GetDayOfYear` (rumors only) | `season index * CampaignTime.DaysInSeason` (caller divides by `DaysInSeason`) |

Methods to patch (all season readers found by the scan, 11.2):

| Method | Effect |
|---|---|
| `DefaultMapWeatherModel.GetSeasonTimeFactorOfCampaignTime` (`:543`) | snow and rain cover on the map; drives `Snowy` and `Blizzard` events and so the snow speed penalty (`DefaultPartySpeedCalculatingModel:277`) |
| `DefaultMapWeatherModel.GetWinterTimeFactor`, `GetDrynessFactor` (`:513, :523`) | mission atmosphere |
| `DefaultMapWeatherModel.GetSeasonRainAndSnowDataForOpeningMission` (`:273`) | mission season |
| `MapAudioManager.OnVisualTick` | map sound |
| `IncidentsCampaignBehaviour` lambdas `b__18_2`, `b__18_544` | two season-gated incidents; compiler-generated names, find them by scanning the nested class for `get_GetSeasonOfYear` |
| `CommonVillagersCampaignBehavior.GetPossibleRumors` | rumor text matches the season |

- Nothing is stored. With the mod removed, weather returns to the engine season on the next weather update.
- If another mod replaces `MapWeatherModel` with a class that does not call the default one, these patches do nothing
  for the weather and the calendar and the snow disagree. Detect a foreign model at game start and log it.
- Gameplay: a winter lasts about 91 game days instead of 21, so the snow speed penalty (-12.5% on snow terrain) applies
  for long stretches in the north. Seasons no longer line up with ageing years.
- `DefaultTournamentModel` uses `GetWeekOfSeason` of the engine season. It is not a season effect and stays as is.

### 19.3 Pregnancy

- Length: `PregnancyMonths` (default 9) in calendar months, or `PregnancyDays` when a mod wants a fixed number of game
  days. API: both are profile fields; 0 months and 0 days turns the patch off.
- Delivery date: `conception = DueDate - PregnancyDurationInDays` (the vanilla due date is kept in the save, 8.4a),
  `delivery = FromDateTime(ToDateTime(conception).AddMonths(PregnancyMonths))`. Nine months is 273 to 276 game days.
- The prefix on `CheckOffspringToDeliver` (8.4a) and its assertions (8.4b) are unchanged; only `extra` grows from 27 to
  about 237 days. The `PregnancyLogEntry.KeepInHistoryTime` postfix adds the same amount.
- Checked in `PregnancyCampaignBehavior`: a mother who dies has her pregnancy removed (`OnHeroKilled`, `:177`); a
  delivery after the father died is already possible in vanilla; `IsPregnant` is read only by the clan and
  encyclopedia screens, one issue check (`IssuesCampaignBehavior:587`) and cheats. Nothing depends on the length.
- Effect on play: a pregnancy takes about 6 h at 1x (1.5 h at fast-forward) and the mother ages 3.25 engine years
  during it. The fertile span (18 to 45) is 2,268 game days, so a woman can carry at most 8 pregnancies; clans grow
  more slowly than in vanilla. Rough estimate, not simulated.
- Removing the mod: every pregnancy older than 36 days delivers on the next daily tick (8.4a). With 273-day pregnancies
  that is most of them, so expect a burst of births on that day.

### 19.4 Parts list

| Part | Kind |
|---|---|
| Calendar mapping (anchor, Gregorian or Julian, `DateTime` both ways) | pure functions |
| Prefix on `CampaignTime.ToString()` | display |
| Prefix on `GetFormalDayAndSeasonText` | display |
| Transpiler: `GetYear` on the 29 display sites | display |
| Transpiler: season readers on the 8 methods in 19.2 | weather, sound, 2 incidents, rumors |
| Prefix on `CheckOffspringToDeliver`, postfix on `PregnancyLogEntry.KeepInHistoryTime`, startup assertions | pregnancy |
| `WarbandDateTime.Api` | public API |

No saveable type, no `SyncData`, no model replacement. Section 15 still applies.

## 20. Decided design: long year by default, saves kept in vanilla form (2026-12-03)

Decisions: the long year is the default mode, so sunrise changes the date, no date is skipped, and age matches the
calendar. The user asked for a console command that converts a save back to vanilla. The research below found a way
that needs no command for removal. Read from code only; nothing was built or run.

### 20.1 What a longer year changes in a save

Time is stored as ticks, and a day has the same number of ticks in every mode. So every stored value that is used in
days or hours (deadlines, cooldowns, due dates, log times, periodic events) means the same in both modes.

Stored values that the game reads **in years**:

| Reader | Stored value |
|---|---|
| `Hero.Age` (`Hero.cs:427`): `_birthDay.ElapsedYearsUntilNow`, or `(DeathDay - _birthDay).ToYears` for the dead | `Hero._birthDay`, `Hero._deathDay` |

That is the whole list: the call index shows `get_ElapsedYearsUntilNow` is called only by `Hero.get_Age` and
`Hero.SetBirthDay`, and `get_ToYears` only by `Hero.get_Age` and the end-of-game statistics. Two persuasion cooldowns
read `ElapsedSeasonsUntilNow`; they only get longer.

Numbers saved outside `CampaignTime` that hold an absolute time (`Army._armyGatheringStartTime`,
`Hero.LastTimeStampForActivity`, `Settlement.LastVisitTimeOfOwner`, `Village.LastDemandSatisfiedTime`,
`KingdomManager.PlayerMercenaryServiceNextRenewalDay`) are in hours or days. They stay valid as long as the current
tick is never shifted. This rules out any conversion that moves "now".

### 20.2 Rules

1. **Never shift the clock.** The long-year model returns the vanilla start tick for `CampaignStartTime`
   (`(1084 * 84 + 21)` days + 9 h; the Fast-mode value in Fast mode). "Day N", the tick phases and all absolute hour
   values are then identical with and without the mod.
2. **The year number is display only.** With a 364-day year the engine year at the start is 250.
   `displayYear = engineYear + (1084 - engineYearAtStart)`; the offset is computed from the model, so it is the same
   for every save and nothing is stored. All display sites of `GetYear` are already redirected (6.1, 11.2).
3. **Birthdays are stored in vanilla form.** In memory they are in long-year form.
   - Save: Harmony postfix on `Hero.AutoGeneratedGetMemberValue_birthDay` and `..._deathDay` (`Hero.cs:1045, 1050`),
     the getters the save system calls (`FieldDefinition.GetValue`, `FieldDefinition.cs:26`). It returns
     `now - (now - t) * 84 / DaysInYear`. `CampaignTime.Never` and `Zero` pass through unchanged.
   - Load: for every hero, `t = now - (now - t) * DaysInYear / 84`, written to the private fields. Candidate hook:
     the submodule's `OnGameLoaded`, called at `Campaign.cs:1321`, after the units are set (`:1297`) and before the
     after-load passes (`:1333`).
   - The live objects are never changed for saving, so a save on a background thread reads consistent values.

Result:

| Action | What happens |
|---|---|
| Remove the mod | The save is a valid vanilla save. Ages are unchanged; ageing continues at vanilla speed. No command needed. |
| Add the mod to a vanilla save | Works on load. Ages are unchanged; ageing continues at long-year speed. |
| Switch the year length in settings (84, 168, 336, 364) | Same mechanism. Takes effect on the next load. |
| Year shown after removal | Vanilla computes `ticks / 84 days`: a campaign played for 3 long years shows 1097, not 1087. |
| Year shown after adding to an old vanilla save | Counted from the start in long years: a save at vanilla 1090 shows about 1085. |
| Obituary and kingdom-creation text | Frozen with the year of the mode they were written in (8.3). |

The mod still adds no saveable type and no `SyncData`.

### 20.3 Console command

Not needed for removal. The engine supports one if wanted: a public static method returning `string`, taking
`List<string>`, with `[CommandLineFunctionality.CommandLineArgumentFunction("name", "warbanddatetime")]`.
`CollectCommandLineFunctions` (`CommandLineFunctionality.cs:57`) scans every loaded assembly that references
`TaleWorlds.Library`. Useful commands: `warbanddatetime.status` (mode, year length, offset, whether the save getters
are hooked) and `warbanddatetime.check_ages` (list heroes whose age is outside 0 to 128).

### 20.4 Calendar in long-year mode

`date = 1 March + day of engine year`, `displayYear` from rule 2. With 364 days: real month lengths, with one day
dropped (proposal: no 31 December) and no 29 February.

- Every shown date is a valid `DateTime`. `DateTime` arithmetic is off by at most one day per year crossed.
- The vanilla start tick is day 77 of its engine year, so a new campaign starts on **17 May 1084**. A different
  start date needs a different start tick, which breaks rule 1.
- Seasons need no patch: engine seasons are 91 days and start on 1 March, 31 May, 30 August, 29 November.
- Exact leap years and Julian dates need the detached calendar (18.1) plus the season patches (19.2), because a real
  year is 365.25 days and the engine year is 364. Then the calendar drifts 1.25 days per year against ageing, which
  is invisible, and the start date becomes free. **Open decision**; the fixed 364-day calendar is the simpler first
  version.

### 20.5 Still needed in long-year mode (section 5.3)

Not save-related. Each is a model subclass or patch that removal undoes.

| Area | Vanilla assumption | Fix |
|---|---|---|
| Pregnancy chance | per day; 4.3 times more days per fertile year | divide `GetDailyChanceOfPregnancyForHero` by `DaysInYear / 84` |
| Pregnancy length | 36 days | 9 months = `0.75 * DaysInYear` (273 days) through the postpone patch (8.4a) |
| Tournaments | `hash % 3 == GetWeekOfSeason` | use `% WeeksInSeason` |
| Winter | 91 days of snow | accepted; it is the point of the mode |
| Durations in years | peace and trade agreements `Years(1)`, story first phase `Years(20)` | longer in days. After removal the story limit is 20 vanilla years (1,680 days) from the start, so a campaign played longer than that in long-year mode hits the limit at once |
| `LordsNeedsTutorIssue` | `23 - 200 / DaysInYear` | cosmetic |
| Ageing speed | one year = 1.9 h at 1x | 8.1 h at 1x with 364 days; the price of this mode |

### 20.6 To verify first in a prototype

1. `FieldDefinition.GetFieldValueMethod` is set for `Hero._birthDay` at run time (otherwise the save system reads the
   field by reflection and the postfix never runs). Check at startup; if not set, refuse long-year mode.
2. The load hook runs before anything reads `Hero.Age`. If a hero's age is read while still in vanilla form, an adult
   looks like a child for that moment.
3. Round trip: load, save, load. Ages must be equal to within rounding.
4. A save made in long-year mode loads in the unmodded game with correct ages.
5. `IsLifeDeathCycleDisabled` campaigns: `Hero.Age` returns `_defaultAge` and birthdays are not read.

## 21. Fast acceleration mode

Design notes on top of section 20. Not built or run.

Vanilla Fast mode (`CampaignOptions.AccelerationMode == Fast`, saved with the campaign) uses a 3-day week and 2 weeks
per season: a 24-day year, 3.5 times shorter than the normal 84. Pregnancy is 18 days. The start tick is
`(1084 * 24 + 6)` days + 9 h = day 26,022.

### 21.1 Nothing may assume 84 or 364

Every constant in section 20 becomes a value read at campaign start:

| Value | Source |
|---|---|
| Mode | `Campaign.Current.Options.AccelerationMode`, as `DefaultCampaignTimeModel` does |
| Vanilla year length for this campaign (84 or 24) | a `DefaultCampaignTimeModel` instance: `DaysInWeek * WeeksInSeason * SeasonsInYear`. Follows game updates |
| Start tick (rule 1) | `DefaultCampaignTimeModel.CampaignStartTime` evaluated with the vanilla units, kept as ticks |
| Year offset (rule 2) | `1084 - startTick / ticksPerYear` |
| Birthday scale (rule 3) | `vanillaDaysInYear / DaysInYear` |
| Month length | `DaysInYear / 12` |
| Pregnancy | `0.75 * DaysInYear`; chance divided by `DaysInYear / vanillaDaysInYear` |

### 21.2 Year length in Fast mode

A separate setting from the normal one. It must be `DaysInWeek * WeeksInSeason * 4`.

| Fast year | Week × weeks per season | Month | One year at 1x | Start date (from the fixed start tick) |
|---|---|---|---|---|
| 24 (vanilla Fast) | 3 × 2 | 2 days | 32 min | 1 June 1084 |
| 72 | 3 × 6 | 6 days | 1.6 h | 1 August 1084 |
| 84 | 7 × 3 | 7 days | 1.9 h | 4 December 1084 (winter) |
| **96** | 4 × 6 | 8 days | 2.1 h | 7 March 1084 |
| 120 | 5 × 6 | 10 days | 2.7 h | 3 January 1085 (winter) |

- Proposed default: 96 days. It is 3.8 times shorter than 364, close to vanilla's 3.5 ratio, and the campaign starts
  in early spring. Pregnancy is 72 days.
- The start date is a side effect of rule 1 (the start tick is fixed), so some year lengths start in winter.
- With any of these except 24, "Fast" with the mod is about as fast as vanilla normal mode (1.9 h per year). Only a
  24-day year keeps the vanilla Fast pace, and then a month has 2 days.
- The week length sets the weekly tick. Vanilla Fast uses 3 days; 96 days uses 4.

### 21.3 Existing Fast saves

Same mechanism as 20.2 with 24 in place of 84. A vanilla Fast save loads with ages unchanged, and a save made with the
mod loads in the unmodded game. The acceleration mode is a campaign start option; if it cannot be changed later (not
checked), the mod never has to convert between the two vanilla forms.

## 22. Decisions and risk check (2026-12-03, later)

Decided:

- First version uses the fixed 364-day calendar (20.4). Exact leap years and Julian dates are a later, optional mode.
- Fast mode defaults to a 96-day year (21.2), with its consequences accepted: about the pace of vanilla normal mode,
  a fixed start date, a 4-day weekly tick.

Two of the risks in 20.6 were checked in the decompiled code:

**Risk 1, the save system uses the patched getters: confirmed in code.**
`TaleWorlds.CampaignSystem/AutoGeneratedSaveManager.cs:285-286` registers `Hero.AutoGeneratedGetMemberValue_birthDay`
and `..._deathDay` as the value getters of fields 440 and 450 (`InitializeForAutoGeneration`).
`DefinitionContext` (`:486-496`) creates every `IAutoGeneratedSaveManager` it finds and runs it, and
`FieldDefinition.GetValue` (`:26`) calls the registered getter in preference to reflection. The startup check stays,
because a game update could change the registration.

**Risk 2, conversion on load runs before any age is read: better hook found.**
Use a Harmony postfix on `CampaignTime.Initialize()` (`CampaignTime.cs:173`, public static) instead of the
submodule's `OnGameLoaded`:

- On a load, the campaign object is already deserialized when `Campaign.OnInitialize` runs. `MapTimeTracker` exists
  (it is only created at `:1302` for a new campaign) and the heroes are in the two saved lists of
  `CampaignObjectManager`, `_aliveHeroes` and `_deadOrDisabledHeroes` (saveable fields 30 and 20).
- `Initialize()` (`:1297`) is the instant the year length takes effect. Converting the birthdays in its postfix
  leaves no moment in which the units and the birthdays disagree.
- The postfix converts only when `MapTimeTracker` is not null (a load). On a new campaign there is nothing to convert.
- No `[LoadInitializationCallback]` in the campaign assemblies reads `Age`, `IsChild`, `BirthDay` or `DeathDay`
  (grep over the 25 lines after each callback attribute), so nothing reads an age during deserialization either.
- `CampaignTime.Initialize()` has one caller, `Campaign.OnInitialize` (call index), so it runs once per start or load.
  Not checked: whether every hero is in one of those two lists.

Risks 3 and 4 (round trip, loading without the mod) need a prototype.

## 23. Prototype and in-game result (2026-12-03)

`src/WarbandDateTime` implements section 20.2 only: `LongYearTimeModel` (week and season length, vanilla start tick),
`BirthdayStore` (the three Harmony patches and the conversion on load), `YearMath`, a JSON config and the two
console commands. No date text, no pregnancy or tournament changes, no public API yet.

The unattended in-game run (`docs/TESTING.md`, run `20261203-085818`) passed in all three phases. It settles the
open points of sections 20.6 and 22 for normal acceleration mode and the Native + SandBoxCore + Sandbox module set:

| Point | Result |
|---|---|
| 20.6 #1: the save system uses the patched getters | confirmed at run time: 2 calls per hero on every save |
| 20.6 #2: the load conversion runs before ages are read | the `CampaignTime.Initialize` postfix converted all 1,731 heroes on each load; no age out of range afterwards |
| 20.6 #3: load, save, load keeps ages | largest difference 0 within one process |
| 20.6 #4: a save made with the mod loads in the unmodded game | confirmed without the mod and without Harmony: largest age difference 0.0000076 year |
| Adding the mod to a vanilla save | confirmed: largest age difference 0.0000038 year |
| Rule 1: same start tick | `CampaignStartTime` identical in all phases |
| 22: every hero is in `AliveHeroes` or `DeadOrDisabledHeroes` | no hero missing or with a wrong age in any phase, which a hero outside those lists would have shown |
| Ageing speed | 1/364 year per game day with the mod, 1/84 without |
| 20.3: console command | `warbanddatetime.status` is registered and callable |

Still unverified: Fast mode (section 21), a campaign with the life and death cycle disabled, StoryMode and NavalDLC,
a save that moves after years of play (the year number and the story time limit, section 20.2), and another mod
that replaces `CampaignTimeModel`.

## 24. Date text in game, and absolute year constants (2026-12-03)

Implemented and run in game (`docs/TESTING.md`, four profiles): the calendar of section 20.4, the `ToString` prefix,
the day-text prefix and the `GetYear` transpiler of sections 6 and 11. Confirmed in game:

| Point from section 9 | Result |
|---|---|
| Harmony can patch `CampaignTime.ToString()` (an override on a struct) | works; the prefix takes `ref CampaignTime __instance` |
| The call-swap transpiler of 6.1 | works on all 29 methods found by the scan (27 notification builders, obituary, kingdom creation) |
| Texts | `17 May 1084 AD`; `On 1 January, 1085, Zerosica married Lucon.`; `... died of natural causes in 1084 at the age of 23.` with engine year 250 |
| Encyclopedia | history lines of hero, clan, kingdom and settlement pages show the new format; the screen opens and closes |
| Fast mode | 96-day year, 8-day months, start on 7 March 1084; saves move to and from the 24-day vanilla year with ages kept |

The era is shown in dates and left out of sentences (the first way of section 12.1).

### 24.1 Absolute year constants

Section 20.1 listed the saved values the game reads in years and missed a second kind: code that **builds** an
absolute time from a year number of the vanilla calendar. Found by the in-game encyclopedia check, then by grep over
every `CampaignTime.Years(` call:

| Site | Code | With a 364-day year, unpatched |
|---|---|---|
| `BackstoryCampaignBehavior.OnNewGameCreated` (`:25-49`) | log entries at `Years(1075) + Weeks(3) + Days(2)` and `Years(1080) + Weeks(4) + Days(2)` | dated 825 engine years after the start: `23 March 1909 AD`, and never purged from the log |
| `NavalDLC ... FreeTheSeaHoundsCaptivesQuest.CreateSeaHoundParty` (`:1012`) | `IgnoreByOtherPartiesTill(Years(999))` | year 999 is in the past in vanilla and in the future with a long year: the party would be ignored by everyone |

All other `Years(` calls are durations or are relative to the engine year (`HeroHelper`), which is consistent.

Fix (`AbsoluteYearPatches`): in those two methods the calls to `CampaignTime.Years` and `CampaignTime.Weeks` are
redirected to factories that use the vanilla unit sizes, so the tick is the one the unmodded game produces. This
keeps the rule that a save holds vanilla ticks.

Consequence for display: the backstory events sit 327 and 754 days before the start, as in vanilla. Vanilla calls
that 4 and 9 years; the long calendar calls it less than three years: the insult of "Summer 2, 1075" reads
`20 April 1082 AD`. This is the same compression that an existing vanilla save shows when the mod is added
(section 20.2), and the price of never changing ticks.

A game update or another mod can add such a constant. The in-game test `date_text` fails when any log entry is dated
after today, which catches the log case; other uses would need the grep again.

## 25. Fast-forward scaled with the year (2026-12-03)

A longer year makes everything counted in years take longer in real time (4.33 times with 364 days). To let the
calendar pass as fast as in vanilla when the player wants it to, the fast-forward speed is raised by the same factor.

Game facts:

- `Campaign.SpeedUpMultiplier` (`Campaign.cs:377`) is a public property, default 4. `TickMapTime` (`:810-841`)
  multiplies the frame time by it in the fast-forward modes. It is not saved, and it is set to 4 in the constructor
  and again in the load callback (`:610`), so it has to be set for every campaign start and load.
- The game's own console command `campaign.set_campaign_speed_multiplier` limits it to 15 outside development mode
  (`CampaignCheats.cs:2590-2610`).

Implementation (`FastForward`, `FastForwardMath`): when the time units are set, the multiplier becomes
`min(maxFastForward, 4 * DaysInYear / vanillaDaysInYear)`: 15 for the 364-day year (17.3 uncapped), 8 for a 168-day
year, 15 for Fast mode's 96 days. Nothing is patched and nothing is saved. Settings: `scaleFastForward` (default
true), `maxFastForward` (default 15, the game's own limit).

The mod leaves the multiplier alone when something else controls it:

- another loaded assembly whose image names the setter: `set_SpeedUpMultiplier` as a member reference, or
  `SpeedUpMultiplier` as a string literal (reflection). Checked once per session by a byte search of the assembly
  files of non-game assemblies. Reading the property does not count.
- the value is already not 4 when the mod looks.

Better Time (github.com/OrderWOPower/BetterTime, read 2026-12-03) is the known case: it has no Harmony patch and
only assigns `campaign.SpeedUpMultiplier` from its buttons and hotkeys (defaults 4, 8 and 16) and compares it with
its own setting to highlight a button. It would be detected by the member reference; this was not run with Better
Time installed. Of the 36 workshop mods on the development machine none writes the property (grep over their DLLs).

Measured in game (run `20261203-100200`, default profile): one game day takes 6.1 to 6.4 real seconds at the scaled
multiplier of 15 (5.3 in theory) and 20.7 seconds without the mod (20 in theory). All tests of the three phases
still pass at that speed.

Effect: with the cap at 15, a 364-day year takes 32 minutes of fast-forward (vanilla: 28). Everything counted in days
also runs 3.75 times faster during fast-forward, so parties cross the map that much faster while it is on; normal
speed (1x) is unchanged.

## 26. Modes "Fun" and "Canonical", and every game rule that depends on the week, season or year (2026-12-03)

Written before any of it is coded. Nothing in this section is implemented except where it says so.

### 26.1 The two modes

| Mode | Year | Week × weeks per season | Month | Slower than vanilla | New campaign starts | Fast-forward |
|---|---|---|---|---|---|---|
| Fun | 168 days | 7 × 6 | 14 days (two weeks) | 2× | 8 April 1084 | 8× |
| Canonical | 364 days | 7 × 13 | 28 to 31 days | 4.33× | 17 May 1084 | 15× (17.3 capped) |
| (vanilla, for reference) | 84 days | 7 × 3 | 7 days with the mod's date text | 1× | 1 June 1084 | 4× |

Because saves are kept in vanilla form (section 20.2), a campaign can change mode between two sessions; ages are
kept and the year number shown jumps (section 20.2 table).

Dynasty pace, from `tools/DynastySim` (one player couple, 20,000 runs each, the game's formulas, with the tuning of
26.3 rows 1 and 2): first child adult after 1,553 days in vanilla, 3,161 in Fun, 6,849 in Canonical; children per
mother 6.1, 5.8 and 5.8. Without that tuning the same couple has 7.9 children in Fun and 10.4 in Canonical.

Proposed rule for Fast acceleration mode: **the week keeps its vanilla length in every preset** (7 days, or 3 in Fast
mode), and only the number of weeks per season changes. Then nothing that runs weekly changes (26.4). The current
Fast preset uses a 4-day week (4 × 6) and should become 3 × 8, which is the same 96-day year and the same start date.

| Fast-mode preset | Year | Week × weeks per season | Month | Start |
|---|---|---|---|---|
| Fun | 48 days | 3 × 4 | 4 days | 3 April 1084 |
| Canonical | 96 days | 3 × 8 | 8 days | 7 March 1084 |
| (vanilla Fast) | 24 days | 3 × 2 | 2 days | 1 June 1084 |

### 26.2 Principle

A longer year should change what the year means, not how the game plays day to day:

- **Follows the year (scaled):** biology (age, pregnancy, old-age death, education by age), the seasons and the
  weather, and the calendar text.
- **Keeps its vanilla length in days:** cooldowns and durations of game mechanics, and anything with a cadence
  (tournaments). A player should not wait four times longer to retry a persuasion because the calendar is longer.

Rows marked "decision" below are where this principle and "a year is a year" disagree.

### 26.3 Year and season

Found by grep over every use of `Years`, `YearsFromNow`, `ToYears`, `ToSeasons`, `Elapsed*`, `DaysInYear`,
`DaysInSeason`, `WeeksInSeason`, `GetWeekOfSeason` in the decompile. Days are given as vanilla / Fun / Canonical.

| # | Rule | Code | Unpatched effect | Plan |
|---|---|---|---|---|
| 1 | Chance of pregnancy per day | `DefaultPregnancyModel.GetDailyChanceOfPregnancyForHero` | fertile years have 2× / 4.33× more days: 7.9 and 10.4 children per mother instead of 6.1 | divide the chance by `DaysInYear / vanillaDaysInYear` (model subclass or postfix) |
| 2 | Pregnancy length | `PregnancyDurationInDays` = 36 | 36 days = 2.6 months in Fun, 1.2 months in Canonical | 9 months = `0.75 * DaysInYear` (63 / 126 / 273 days) through the postpone patch (section 8.4a) |
| 3 | Death of old age | `DefaultHeroDeathProbabilityCalculationModel:22` | none: the yearly chance is already spread over `DaysInYear` | nothing |
| 4 | Education stages | `EducationCampaignBehavior:539`, `birthday + Years(age)` | follow age | nothing |
| 5 | **Tournaments** | `DefaultTournamentModel.GetTournamentStartChance:26`: a town may start one only when `hash(town) % 3 == GetWeekOfSeason` | the test can only be true in weeks 0 to 2 of a season. Vanilla: every town is eligible 7 days in every 21. Fun (6 weeks): all tournaments start in the first 21 days of a season, then 21 days with none. Canonical (13 weeks): 21 days with, 70 days without | compare with `GetWeekOfSeason % 3` (call swap in that method): every town is again eligible 7 days in every 21 |
| 6 | Persuasion retry: courtship | `RomanceCampaignBehavior:188`, `ElapsedSeasonsUntilNow < 1` | 21 / 42 / 91 days | keep 21 days (call swap to a vanilla-season getter) |
| 7 | Persuasion retry: defection | `LordDefectionCampaignBehavior:896`, same test | 21 / 42 / 91 days | keep 21 days |
| 8 | Trade agreement length | `DefaultTradeAgreementModel:280`, `Years(1)` | 84 / 168 / 364 days | keep 84 days (vanilla-unit `Years`, as in section 24.1) |
| 9 | Peace barter duration | `DiplomaticBartersBehavior:181`, `LordConversationsCampaignBehavior:2446`, `Years(1)` | none: the value is stored in `PeaceBarterable.Duration` and never read (section 28) | nothing |
| 10 | **Story mode time limit** (decision) | `FirstPhase.FirstPhaseEndTime` = start + `Years(20)`, the due date of the first-phase quests | 1,680 / 3,360 / 7,280 days | recommended: keep 1,680 days. The due date is stored in the quests, so a mode change would otherwise leave old and new quests with different limits; and removing the mod after long play would not hit the limit at once (section 20.2). The other choice is "20 years is 20 years" |
| 11 | Log retention | 5 entries `Years(4)`, `CharacterBornLogEntry` `Years(27)`; the others are in days (the game itself writes `Days(1680)` and `Days(84)` elsewhere) | kept 2× / 4.33× longer | leave |
| 12 | Incident "never again" cooldown | 69 incidents with `Years(1000)` | even longer | leave |
| 13 | `LordsNeedsTutorIssue` age window | `:142`, `23 - 200 / DaysInYear` | 21 / 22 / 23 | leave |
| 14 | Seasons, snow, rain | `DefaultMapWeatherModel` (section 3) | a winter lasts 21 / 42 / 91 days | intended |
| 15 | Two season-gated incidents, village rumors, map sound | section 3 | follow the season | intended |
| 16 | End-of-game statistics "N years, N seasons, N days" | `GameOverStatsProvider` | uses the current units | leave |
| 17 | Absolute year constants | section 24.1 | fixed | done |
| 18 | Fast-forward | section 25 | scaled | done |

### 26.4 Week (only matters if a preset changes the week length)

All of these keep working unchanged when the week stays 7 days (3 in Fast mode), which is why 26.1 fixes it:
the weekly campaign tick (`Campaign.cs:757`), notable respawn (`NotablesCampaignBehavior:170`), alley recruitment
and its weekly random seed (`AlleyCampaignBehavior:75-79`), board-game champion reset (`BoardGameCampaignBehavior:927`),
the one-week defection retry (`LordDefectionCampaignBehavior:882`), caravan ambush clean-up
(`CaravanAmbushIssueBehavior:827`), prisoner ransom growth per week (`SetPrisonerFreeBarterable:41`), weekly random
seeds (`DefaultTargetScoreCalculatingModel:106`, `DefaultTradeAgreementModel:224`), the conspiracy peace offers
(`DefeatTheConspiracyQuestBehavior:239`) and the NavalDLC "sister returns in 3 weeks" timer
(`NavalStorylineCampaignBehavior:859`).

### 26.5 Open decisions

1. Which mode is the default: Fun (recommended for a public release) or Canonical.
2. Row 10, the story mode limit: 1,680 days in every mode (recommended), or 20 calendar years.
3. Rows 6 to 9: keep the vanilla day counts (recommended by the principle in 26.2), or let "a season" and "a year"
   mean the longer season and year.
4. The Fast-mode presets of 26.1 (48 and 96 days with a 3-day week).

## 27. Mode presets implemented (2026-12-03)

`warbanddatetime.json` has `mode`: `fun` (default), `canonical`, `vanilla` or `custom` (section 26.1). The week keeps
its vanilla length in every preset; the earlier Fast preset with a 4-day week is gone. Decision recorded from the
user: Fun and Canonical are the two modes, Canonical being the fit for large-map total conversions (a map on the
scale of 1257 AD), where one conquest is long enough for a generation to matter. Fun is the default.

Run in game for both modes in normal and Fast acceleration (`docs/TESTING.md`, runs `105450` to `111105`): year
length, start date, date text, fast-forward multiplier, ageing rate and the save moving to and from the unmodded game
all pass.

Not implemented yet from section 26.3: rows 1, 2 and 5 to 10 (pregnancy chance and length, tournaments, persuasion
retries, trade agreement and peace durations, the story mode limit). The three open decisions of 26.5 other than the
default mode are still open; the plan is to use the recommended options unless told otherwise.

For a total conversion that wants its own start year, the public API needs a way to set the mode and the year
shown at the campaign start; today that year is derived from the vanilla start (section 20.2 rule 2).

## 28. Rule patches and how the API exposes them (design, 2026-12-03)

Design for rows 1, 2, 5 to 8 and 10 of section 26.3. Nothing here is implemented yet. Decided by the user: these
rules are patched, and they are to be reachable through the mod's API.

Correction to section 26.3 row 9: `PeaceBarterable.Duration` is assigned in the constructor and read nowhere in the
decompile (grep over all assemblies), so the `Years(1)` passed to it has no effect. Row 9 needs no patch.

### 28.1 Three mechanisms

All are Harmony patches on vanilla methods. None adds a model, a behavior or saved data, so removing the mod removes
them (section 15).

| Mechanism | Used for | How |
|---|---|---|
| **Vanilla-unit call swap** | durations and cadences that should keep their vanilla length in days | a transpiler replaces one call inside one method: `CampaignTime.Years` / `Weeks` by factories using the vanilla unit sizes, `get_ElapsedSeasonsUntilNow` and `get_GetWeekOfSeason` by getters computed with the vanilla season length. The same transpiler as `AbsoluteYearPatches` (section 24.1), which becomes one entry of this table |
| **Result postfix** | the pregnancy chance | multiplies the returned value |
| **Guard prefix** | the pregnancy length | skips the original while the delivery is not due yet (section 8.4a) |

Each rule reads its setting when it runs, so a setting can change during a session, and with the setting at "follow
the calendar" the replacement returns exactly what the original would.

### 28.2 Rules

`V` = vanilla year length for the campaign (84, or 24 in Fast mode), `Y` = current year length.

| Rule | Setting | Default | Hook | With the default |
|---|---|---|---|---|
| Pregnancy chance | `scalePregnancyChance` | true | postfix on `DefaultPregnancyModel.GetDailyChanceOfPregnancyForHero` | result × `V / Y`: children per mother stay at about 6 (26.1) |
| Pregnancy length | `pregnancyMonths` | 9 (0 = vanilla length) | prefix on `PregnancyCampaignBehavior.CheckOffspringToDeliver`, postfix on `PregnancyLogEntry.KeepInHistoryTime` (sections 8.4a, 8.4b) | delivery `months / 12 × Y` days after conception: 63 days in vanilla mode, 126 in Fun, 273 in Canonical. The save keeps the vanilla due date |
| Tournament cadence | `tournaments` | vanillaDays | call swap of `get_GetWeekOfSeason` in `DefaultTournamentModel.GetTournamentStartChance` | week of season modulo the vanilla weeks per season (3; 2 in Fast mode): a town is eligible 7 days in every 21, as in vanilla |
| Persuasion retry, courtship | `persuasionRetry` | vanillaDays | call swap of `get_ElapsedSeasonsUntilNow` in `RomanceCampaignBehavior.IsPersuiasionAttemptInCooldown` | one vanilla season: 21 days |
| Persuasion retry, defection | `persuasionRetry` | vanillaDays | the same in `LordDefectionCampaignBehavior.IsPersuiasionAttemptInCooldown` | 21 days |
| Trade agreement length | `tradeAgreement` | vanillaDays | call swap of `CampaignTime.Years` in `DefaultTradeAgreementModel.GetTradeAgreementDurationInYears` | one vanilla year: 84 days |
| Story mode time limit | `storyTimeLimit` | vanillaDays | call swap of `CampaignTime.Years` in `StoryMode ... FirstPhase.get_FirstPhaseEndTime` (only when StoryMode is loaded) | 20 vanilla years: 1,680 days, in every mode |
| Backstory log dates, NavalDLC quest | none (always on) | | section 24.1 | vanilla ticks |

Policy values: `vanillaDays` (keep the vanilla day count) or `calendar` (a season is the long season, a year is the
long year). In vanilla mode (`Y = V`) both give the same result.

What another mod replacing the model does: the hooks are on the `Default*` classes. A mod that subclasses a default
model and calls `base` keeps the patch; a mod that replaces the model outright is in charge of that rule.

### 28.3 Settings file

```json
{
  "mode": "fun",
  "rules": {
    "scalePregnancyChance": true,
    "pregnancyMonths": 9,
    "tournaments": "vanillaDays",
    "persuasionRetry": "vanillaDays",
    "tradeAgreement": "vanillaDays",
    "storyTimeLimit": "vanillaDays"
  }
}
```

### 28.4 API surface (extends section 14)

The API is not written yet. This is the part of it that concerns modes and rules.

```csharp
namespace WarbandDateTime.Api
{
    public enum RulePolicy { VanillaDays, Calendar }

    /// The values of 28.2. A mod changes them through Calendar.ConfigureRules.
    public sealed class CalendarRules
    {
        public bool ScalePregnancyChance = true;
        public float PregnancyMonths = 9f;                 // 0 = the vanilla length in days
        public RulePolicy Tournaments, PersuasionRetry, TradeAgreement, StoryTimeLimit;   // default VanillaDays
    }

    public static class Calendar
    {
        // --- read, any time during a campaign ---
        public static string Mode { get; }                 // "fun", "canonical", "vanilla", "custom"
        public static int DaysInYear { get; }
        public static int VanillaDaysInYear { get; }       // 84, or 24 in Fast acceleration mode
        public static float YearScale { get; }             // DaysInYear / VanillaDaysInYear
        public static CalendarRules Rules { get; }         // the values in effect (a copy)

        // --- configure; highest priority wins, the user's file has the lowest ---
        public static void RequestMode(string ownerModuleId, string mode, int priority = 0);            // before a campaign starts
        public static void RequestYearShape(string ownerModuleId, int weeksPerSeason, int fastWeeksPerSeason, int priority = 0);
        public static void RequestStartYear(string ownerModuleId, int yearShownAtCampaignStart, int priority = 0);
        public static void ConfigureRules(string ownerModuleId, Action<CalendarRules> change, int priority = 0);  // any time

        // --- helpers for a mod's own code: durations that must not grow with the year ---
        public static CampaignTime VanillaYears(float years);
        public static CampaignTime VanillaSeasons(float seasons);
        public static CampaignTime VanillaWeeks(float weeks);
        public static float ElapsedVanillaYears(CampaignTime since);
        public static float ElapsedVanillaSeasons(CampaignTime since);

        // --- ask the mod to apply the call swap of 28.1 to one more method ---
        // For a compatibility patch: a method (of the game or of a third mod) that builds a time from an absolute
        // year, or that should keep its vanilla length. Returns false when the method uses none of the swapped calls.
        public static bool KeepVanillaUnits(System.Reflection.MethodBase method);
    }
}
```

Rules for the API, on top of section 14.1:

- Nothing set through it is saved. A mod sets what it needs on every game start; the values live in static fields.
- `RequestMode`, `RequestYearShape` and `RequestStartYear` take effect at the next campaign start or load, because the
  year length is read once per campaign (section 1.2). Called during a campaign they apply to the next one. Changing
  the year length between sessions is safe for the save (section 20.2).
- `RequestYearShape` takes weeks per season only. The week length is not offered (section 26.1).
- `RequestStartYear` is display only: it replaces the 1084 that the year offset is anchored to (section 20.2 rule 2).
- `ConfigureRules` and `KeepVanillaUnits` work at any time.
- A total conversion with a large map would call, for example, `RequestMode(id, "canonical")` and
  `RequestStartYear(id, 1257)`.

### 28.5 How each rule will be tested in game

| Rule | Test |
|---|---|
| Pregnancy chance | for several married women, the model's result equals the vanilla formula recomputed in the test, times `V / Y` |
| Pregnancy length | make a hero pregnant; with the stored due date moved to the past by less than the extra days, a delivery check must not deliver; moved further back, it must. Checked in the vanilla phase too, where the first case delivers |
| Tournament cadence | the replacement getter over every day of one season: each of the three residues is selected on a third of the days, in runs of 7 days |
| Persuasion retry | the two public `IsPersuiasionAttemptInCooldown` methods with attempt times 20 and 22 days ago: true, then false, in every mode |
| Trade agreement | `GetTradeAgreementDurationInYears(...)` is 84 days (24 in Fast mode) |
| Story limit | with StoryMode loaded: the patch is attached. The value itself needs a story campaign, which the harness does not start |
| Policy `calendar` | one run with the policies switched, expecting the long values |

## 29. Rules implemented and run in game (2026-12-03)

The rules of section 28.2 are implemented as designed and pass in game (`docs/TESTING.md`, test `rules`).

Code layout, decided with the user: grouped by rule, not by mode.

| Namespace | Content |
|---|---|
| `WarbandDateTime.Modes` | `ModePreset`: a mode is data, the year shape for normal and Fast acceleration plus the rule values it starts from |
| `WarbandDateTime.Settings` | the settings file, and `ActiveRules`: the rule values in effect, in three layers (mode preset, then the `rules` object of the file, then run-time overrides for the future API) |
| `WarbandDateTime.Rules` | `CalendarRule` (one class per rule, each with its Harmony patch), `CallSwap` (the shared transpiler), `VanillaUnits` (years, weeks and seasons in the unmodded unit sizes) |
| `WarbandDateTime.Time` | year length, save conversion, fast-forward |
| `WarbandDateTime.Dates` | calendar and date text |

A rule reads `ActiveRules.Current` each time the game calls it, so the API can change a value during a session
without re-patching. The story mode rule is one rule that reports "not applicable" when StoryMode is not loaded.

Measured through the game's own models and behaviours:

| Rule | Vanilla | Fun (168) | Canonical (364) | Fun in Fast mode (48) | Fun, policies `calendar` |
|---|---|---|---|---|---|
| Trade agreement | 84 days | 84 | 84 | 24 | 168 |
| Persuasion retry (both) | 21 days | 21 | 21 | 6 | 42 |
| Tournament week used per day of a season | 0,1,2 | 0,1,2,0,1,2 | 0,1,2 repeating over 13 weeks | 0,1,0,1 | 0,1,2,3,4,5 (no town eligible from week 3) |
| Pregnancy chance factor | 1 | 0.5 | 0.231 | 0.5 | 1 (rule off) |
| Pregnancy length | 36 days | 126 | 273 | 36 (vanilla Fast: 18) | 36 (rule off) |
| Stored due date | conception + 36 | + 36 | + 36 | + 18 | + 36 |
| Story limit patch | - | attached with StoryMode | attached with StoryMode | - | - |

The pregnancy length was checked with the game's delivery check on a real pregnancy: one day past the stored due
date the unmodded game delivers and the mod holds it back; past the full length the mod delivers.

Not verified: the value of the story mode limit (needs a story campaign), a full pregnancy played through in real
game time, and the long-term effect on clan sizes (only simulated, section 26.1).
