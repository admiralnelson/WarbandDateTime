# WarbandDateTime automated testing

Layer 2 is a port of Ironflesh's in-game harness (`D:\Reverse Engineer\Ironflesh\docs\TESTING.md`,
`tests/IronfleshTests`, `tools/Invoke-IronTest.ps1`): runner, menu driver, scripted character creation and the
runner script. That document holds the launch, load-order and API research; it is not repeated here.

## 1. Two layers

| Layer | What | Command |
|---|---|---|
| 1. Offline | `YearMath` (the birthday rescale), `DateTimeConfigLoader.Parse`, shipped JSON in sync with `DateTimeConfig` | `dotnet test tests/WarbandDateTime.Tests` |
| 2. In game | the long year in a real campaign, and saves moving between the modded and the unmodded game | `tools\Invoke-DateTest.cmd` |

## 2. What layer 2 proves

The design keeps saves in vanilla form (`docs/RESEARCH.md` section 20.2): hero birthdays are scaled to the long year
in memory and to the vanilla year in the save file. The run checks this with three unattended launches that hand a
save to each other:

| Phase | Modules | What it does |
|---|---|---|
| `long1` | Harmony, Native, SandBoxCore, Sandbox, WarbandDateTime, tests | new campaign, one game day, save, reload |
| `vanilla` | Native, SandBoxCore, Sandbox, tests | loads the save of `long1` **without the mod and without Harmony**, one game day, save, reload |
| `long2` | as `long1` | loads the save of `vanilla`, one game day, save, reload |

Each phase writes every hero's age at the moment it saves (`ages_<phase>.json` in the run folder). The next phase
compares its own ages with that file right after loading, before any game time passes. So:

- `vanilla` passing means a save made with the mod is a valid vanilla save (RESEARCH 20.6, risk 4).
- `long2` passing means the mod can be added to a vanilla save.
- The reload inside each phase is the same-process round trip (risk 3).

A later phase is not run when an earlier one did not pass.

## 3. Running layer 2

```powershell
# full run: unit tests, build, deploy both modules, three launches, collect, restore
powershell -NoProfile -ExecutionPolicy Bypass -File tools\Invoke-DateTest.ps1
# first phase only
powershell -NoProfile -ExecutionPolicy Bypass -File tools\Invoke-DateTest.ps1 -Phases long1
# show the plan without writing, building, deploying or launching anything
powershell -NoProfile -ExecutionPolicy Bypass -File tools\Invoke-DateTest.ps1 -DryRun -SkipBuild -SkipUnitTests
# after a runner that died without its finally block
powershell -NoProfile -ExecutionPolicy Bypass -File tools\Invoke-DateTest.ps1 -RestorePending
```

`-Profile` selects the module set and the campaign options; each profile is a full three-phase run:

| Profile | Modules (besides Harmony, the mod and the test module) | Campaign | Year with the mod / without |
|---|---|---|---|
| `default` | Native, SandBoxCore, Sandbox | sandbox, normal acceleration | 364 / 84 |
| `fast` | the same | sandbox, Fast acceleration mode | 96 / 24 |
| `story` | + StoryMode | sandbox (the story campaign itself is not driven) | 364 / 84 |
| `naval` | + StoryMode, NavalDLC | sandbox | 364 / 84 |

`-Mode fun|canonical` picks the year preset and `-Rules default|calendar` the rule values (`calendar` switches every
policy over and turns the pregnancy rules off, to prove that the settings reach the rules). Both are written into
the deployed copy of `warbanddatetime.json` only.

Other parameters: `-Tests`, `-TimeoutMinutes` (per phase, default 20), `-GameDir`, `-Configuration Debug|Release`,
`-SkipBuild`, `-SkipUnitTests`, `-KeepTestModule`, `-KeepSaves`.

**Before a run:** close Bannerlord and start Steam (Harmony is a workshop module and is only found through Steam).
Each launch takes the screen with the game window.

**What the script touches:**

- `Modules\WarbandDateTime` (redeployed) and `Modules\WarbandDateTimeTests` (created, removed afterwards). Both are
  our own folders; a junction or symlink there is refused.
- `Documents\Mount and Blade II Bannerlord\Configs\BannerlordConfig.txt`: `AutoSaveInterval=-1`, so the campaign
  never overwrites the user's autosave slots. `engine_config.txt`: `display_mode = 1`. Both files are backed up into
  the run folder first and always restored in `finally`; `out/test-runs/pending-restore.txt` marks an unfinished
  restore.
- `Documents\Mount and Blade II Bannerlord\Game Saves\wdt_test_<run>_long1.sav`, `..._vanilla.sav`, `..._long2.sav`:
  written by the phases and deleted at the end. Only files whose name starts with the prefix of the current run are
  deleted. `-KeepSaves` keeps them.
- Nothing else.

**Results:** `out/test-runs/<yyyyMMdd-HHmmss>/` holds `harness.log`, `summary.txt`, the config backups, the three
`ages_*.json` files and one folder per phase with `job.txt`, `results.jsonl` (one JSON object per line: `result`,
`info`, `fail`, `stage`, `summary`), `done.txt` (`PASS`/`FAIL`), `summary.txt` and copies of that launch's `rgl_log`,
`rgl_log_errors`, `watchdog_log` and new crash dumps. Exit code 0 = every phase passed, 1 = test failures,
2 = incomplete (timeout, crash, no summary, preflight or harness error), 3 = build or unit-test failure.

## 4. The test module

`tests/WarbandDateTimeTests` (net472, game references `Private=false`). Without `WARBANDDATETIME_TEST_JOB` it does
nothing. It has **no reference to `WarbandDateTime.dll`**, because the `vanilla` phase starts the game without it;
`ModAccess` reaches the mod by reflection through its public console command class (`DateTimeCommands.Status`,
`CheckAges`).

- `src/Runner/`: job file, JSON-lines writer, step runner. Ported from Ironflesh. Added: the job keys `phase`,
  `expect_mod`, `expect_days_in_year`, `load_save`, `ages_in`, `save_as`, `ages_out`, and one setup group
  (`TestSetup.Campaign`) that starts a new campaign or loads `load_save`.
- `src/Driver/MenuDriver.cs`, `CreationDriver.cs`: ported unchanged except for the removed custom-battle and
  hit-point parts. `LoadSavedGame` calls `MBSaveLoad.LoadSaveGameData` directly, so no "module mismatch" dialog can
  block the run.
- `src/Driver/TimeDriver.cs`: stops the campaign clock, or runs it for a number of game hours with
  `UnstoppableFastForward`. While it runs, other parties are told to ignore the main party, so no encounter menu
  can hold the clock.
- `src/Tests/AgeSnapshot.cs`: every hero's age (living and dead), the current campaign time and the campaign start
  time in hours; writes, reads and compares. Tolerance 0.002 year.

## 5. Tests

Run order in every phase: the menu test, then the campaign group.

| Test | Checks |
|---|---|
| `harness_loaded` | the mod assembly and Harmony are loaded exactly when the phase expects them; with the mod: one copy, from `Modules\WarbandDateTime`, patches attached, long year on, no config warnings |
| `ages_match_previous_phase` | first in the campaign group, clock stopped: same campaign time, same start time, no hero missing or added, alive state kept, every age equal to the previous phase's file. Skipped with an info line in `long1` |
| `year_units` | `CampaignTime.DaysInYear` is 364 with the mod and 84 without; the fast-forward multiplier is 15 with the mod (state `scaled`) and 4 without; life and death cycle enabled; living heroes exist, all ages within 0..max age, median age between 20 and 55; without the mod the start time equals the default model's; with the mod: no errors, and heroes were converted on load exactly when a save was loaded |
| `date_text` | with the mod: today reads like `17 May 1084 AD` and a new campaign starts on the expected date; the year changes on 1 January; two years of days give distinct, well-formed dates; the scene notification sentence reads `On 1 January, 1085, X married Y.`; a wanderer is killed and his obituary carries the calendar year, not the engine year. Without the mod: the vanilla text is back. In both: no log entry is dated in the future; encyclopedia page view models (dead hero, ruler, clan, kingdom, town) show history dates in the right format and the hero page shows the obituary; the real encyclopedia screen opens on a ruler and closes |
| `rules` | section 28 of the research notes, through the game's own models and behaviours: trade agreement length; courtship and defection retry (locked just inside one season, free just past it); tournaments (no town outside its week has a chance, towns in their week do, and with the mod the week number for every day of a season); pregnancy chance for 40 women against the vanilla formula recomputed in the test; pregnancy length by making a woman pregnant, moving the stored due date into the past and running the game's delivery check; the pregnancy log entry's retention; with the mod, every rule attached and the story rule attached exactly when StoryMode is loaded |
| `ageing_rate` | after one game day every living hero aged `1 / DaysInYear` years; the real seconds the day took are reported as information |
| `save_roundtrip` | writes the ages file, saves, checks the save went through the patched getters (with the mod), ends the game, loads the save and compares every age again |

## 6. Not covered

A real story-mode campaign (the `story` and `naval` profiles load the modules but play a sandbox campaign) and the
NavalDLC storyline quests, a campaign with the life and death cycle disabled, a campaign played for years before the
save moves, a non-English game language (sentences are then not compared word for word), the map bar widget itself
(it shows `CampaignTime.ToString`, which is tested), another mod that replaces `CampaignTimeModel`, and everything
not implemented yet (pregnancy, tournaments, the public API).

## 7. Runs

### 2026-12-03, rules: six runs PASS, three phases each, 7/7 per phase

| Mode | Profile | Rules | Run |
|---|---|---|---|
| fun | `default` | default | `20261203-122144` |
| canonical | `default` | default | `20261203-122739` |
| fun | `fast` | default | `20261203-123254` |
| canonical | `story` | default | `20261203-123820` |
| fun | `naval` | default | `20261203-124342` |
| fun | `default` | calendar | `20261203-125005` |

The measured values are in `docs/RESEARCH.md` section 29.

### 2026-12-03, mode presets: both modes PASS in normal and Fast acceleration, three phases each, 6/6 per phase

| Mode | Profile | Run | Year with the mod | New campaign starts | Fast-forward, one game day |
|---|---|---|---|---|---|
| fun | `default` | `20261203-105450` | 168 days (7 x 6) | 8 April 1084 AD | 8x, 10.6 s |
| fun | `fast` | `20261203-110016` | 48 days (3 x 4) | 3 April 1084 AD | 8x, 11.2 s |
| canonical | `default` | `20261203-110539` | 364 days (7 x 13) | 17 May 1084 AD | 15x, 6.3 s |
| canonical | `fast` | `20261203-111105` | 96 days (3 x 8) | 7 March 1084 AD | 15x, 6.1 s |

Ages equal across the three phases in all four (largest difference 0.0000076 year). `-Mode fun|canonical` writes the
mode into the deployed copy of `warbanddatetime.json`.

### 2026-12-03, fast-forward scaling: all four profiles PASS, three phases each, 6/6 tests per phase

| Profile | Run | One game day (with mod / vanilla / with mod) |
|---|---|---|
| `default` | `20261203-100200` | 6.1 s / 20.7 s / 6.4 s |
| `fast` | `20261203-101056` | multiplier 15 (16 capped) with the mod |
| `story` | `20261203-103114` | 6.8 s / 20.7 s / 6.3 s |
| `naval` | `20261203-103630` | 6.8 s / 21.7 s / 7.2 s |

Run `20261203-101614` (`story`) failed in its vanilla phase and showed a weakness of the test, not of the mod: while
the clock ran for a game day, looters engaged the standing main party and the encounter menu held the clock until it
was answered by hand (one game day took 110 s). The same happened in `20261203-102122` (`naval`), which still passed.
Since then `TimeDriver.Advance` makes other parties ignore the main party for the wait
(`MobileParty.IgnoreByOtherPartiesTill`), and the real seconds per game day are reported as information instead of
being a pass condition. The two runs above are with that change.

### `20261203-100200` (default profile, fast-forward scaling): PASS, 6/6 per phase

Multiplier 15 with the mod and 4 without; one game day took 6.1 s, 20.7 s and 6.4 s in the three phases.

### 2026-12-03, date text build: all four profiles PASS, three phases each, 6/6 tests per phase

| Profile | Run | Notes |
|---|---|---|
| `default` | `20261203-091541` | new campaign starts `17 May 1084 AD`; vanilla phase reads `Summer 2, 1084`; `long2` reads `19 May 1084 AD` |
| `fast` | `20261203-092142` | 96-day year, starts `7 March 1084 AD`; vanilla phase runs a 24-day year; one game day adds 1/96 and 1/24 year; `long2` reads `1 April 1084 AD` (8-day months) |
| `story` | `20261203-092733` | StoryMode assembly loaded in all phases |
| `naval` | `20261203-093314` | StoryMode and NavalDLC loaded; 1,937 heroes compared; the NavalDLC quest patch attached (2 absolute-year methods) |

In every profile: 29 year call sites patched, largest age difference between phases 0.0000076 year, no log entry in
the future, obituary year 1084 while the engine year is 250 (271 in Fast mode), the encyclopedia opened and closed.

Found by `date_text` in run `20261203-091218` and fixed before the runs above: a ruler's encyclopedia history line
read `23 March 1909 AD`. The game writes backstory log entries with `CampaignTime.Years(1075)` and `Years(1080)`
(RESEARCH section 24). The same run showed that a dead wanderer is not a valid encyclopedia link, so the test opens
the screen on a living ruler.

### `20261203-085818`: PASS, all three phases 5/5

About 5.5 minutes for the three launches (112 s, 108 s, 113 s), clean exits, configs restored, the three test saves
and the test module removed.

| Phase | Year | Result |
|---|---|---|
| `long1` | 364 days (`LongYearTimeModel`) | new campaign: 1,724 living heroes, none out of range, median age 30. One game day adds 0.00275 year (1/364). Save: 3,444 calls of the patched getters for 1,731 heroes. Reload: 1,731 heroes converted, largest age difference 0 |
| `vanilla` | 84 days (`DefaultCampaignTimeModel`), mod and Harmony not loaded | loads the `long1` save: same campaign time, same start time, 1,731 heroes compared, none missing, largest age difference 0.0000076 year. One game day adds 0.0119 year (1/84). Save and reload: difference 0 |
| `long2` | 364 days | loads the `vanilla` save: 1,731 heroes converted, largest age difference 0.0000038 year. One game day adds 0.00275 year. Save (3,447 getter calls) and reload: difference 0 |

Also seen: `warbanddatetime.status` is found by the console (`CommandLineFunctionality.CallFunction`), and the
campaign start time is 2,185,856.999 hours in all three phases (the vanilla value, including its single-precision
rounding).

### `20261203-085207`: `long1` only, PASS 5/5

First run. It waited three minutes on the engine's "enable safe mode?" dialog, because `engine_config.txt` had
`safely_exited = 0` from an earlier session, until the dialog was answered by hand. The script now sets
`safely_exited = 1` before every launch (the file is backed up and restored), and the second run started without
the dialog.
