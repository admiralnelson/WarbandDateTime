# Agent guide: WarbandDateTime

WarbandDateTime is a Bannerlord 1.5.7 mod that lengthens the campaign year so one game day is one calendar day, and
shows dates as `3 January 1085 AD`. Read `docs/RESEARCH.md` first, from section 20 on for the current design:
every claim there cites decompiled code. The code so far is a prototype of the year length and the save conversion
(section 20.2), the date text (section 24), the modes (section 27) and the rules (sections 28, 29); the public API is
not written yet.

## Where the game knowledge lives

The sibling repo `D:\Reverse Engineer\Bannerlord-RE` indexes the game. Its MCP server **`bannerlord-re`** answers
questions about game code and XML: `search_symbols`, `source`, `callers`, `callees`, `hierarchy`, `type_info`,
`saveables`, `sql`. Use it, or grep, before guessing an API.

- Decompiled game C#: `D:\Reverse Engineer\Bannerlord-RE\out\decompiled\<Assembly>\...`
- Game: `D:\steam\steamapps\common\Mount & Blade II Bannerlord`.
- Sister projects with the same layout: `D:\Reverse Engineer\Ironflesh`, `D:\Reverse Engineer\WarbandKillFeed`. The
  in-game test harness here is a port of Ironflesh's.

## Layout

- `src/WarbandDateTime`: the mod DLL (net472). The build writes into `Module/bin/Win64_Shipping_Client`. Grouped by
  what the code is about (`docs/RESEARCH.md` section 29): `Modes` (a mode is data), `Settings` (the file and the
  layered rule values), `Rules` (one class per game rule, each with its Harmony patch), `Time` (year length, save
  conversion, fast-forward), `Dates` (calendar and text). A new rule is a new `CalendarRule` in `RuleRegistry`.
- `Module/`: the module folder as deployed (`SubModule.xml`, `warbanddatetime.json`).
- `tests/WarbandDateTime.Tests`: offline xUnit tests (`dotnet test tests/WarbandDateTime.Tests`).
- `tests/WarbandDateTimeTests`: in-game test module, run by `tools/Invoke-DateTest.ps1` (see `docs/TESTING.md`). It
  is inert without `WARBANDDATETIME_TEST_JOB` and has no reference to the mod DLL, because one phase of the run
  starts the game without the mod. Results go to `out/test-runs/<run>/` (git-ignored).
- `tools/DateSiteScan`: IL scan that lists every place the game turns a campaign time into text.
- `deploy.ps1`: build, then copy `Module/` into `<Game>\Modules\WarbandDateTime` (`-DryRun`, `-Force`,
  `-Action Uninstall`).

## Rules

- Write code, comments, docs and commit messages in English.
- **Never modify** the game folder (except our own `Modules\WarbandDateTime` and `Modules\WarbandDateTimeTests`
  through the scripts), the workshop folder, or anything in Bannerlord-RE's `out/`. The test runner also writes
  saves named `wdt_test_<run>_*` and deletes only those.
- **Never commit** decompiled code, game assets, `bin/` or `obj/`. Short `file:line` citations in docs are fine.
- **The mod must add nothing of its own to a save**: no saveable type, no `SyncData`. A save made with the mod must
  load in the unmodded game with the same hero ages (`docs/RESEARCH.md` section 20.2). The in-game run checks this.
- Never shift the campaign clock and never change `CampaignStartTime` (rule 1 of section 20.2).
- Keep defaults in one place (`DateTimeConfig`); `Module/warbanddatetime.json` restates them and a test keeps the
  two in sync.
- Keep game-free logic in `YearMath` and `DateTimeConfigLoader.Parse` so it stays testable offline.
- Mark anything not checked against code or in game as unverified.
- Licence: AGPLv3 (`LICENSE`).
