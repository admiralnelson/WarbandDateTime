# WarbandDateTime

A Mount & Blade II: Bannerlord mod that shows campaign dates as `3 January 1085 AD` instead of `Summer 1, 1084`, with
seasons on the real-world months, a nine-month pregnancy, and an API other mods can use to set the era, month names,
start date and pregnancy length, and to convert to and from `System.DateTime`.

Status: prototype. The long year, the save conversion, the date text, the two modes and the rules that depend on the
year (pregnancy, tournaments, cooldowns) work and pass the in-game tests; the public API is not written yet.

## Design in short

- Two year presets: **Fun** (default, 168 days, 14-day months, twice as slow as vanilla in everything counted in
  years) and **Canonical** (364 days, real month lengths, 4.3 times as slow; meant for large-map mods). Fast-forward
  is raised with the year so a calendar year passes in about half an hour, as in vanilla.
- `mode` in `Module/warbanddatetime.json` picks the preset; `vanilla` keeps the 84-day year and changes only the text.
- Saves stay in vanilla form: only hero birthdays depend on the year length, and they are converted on save and
  load. The mod can be added to a running campaign and removed again without a conversion step.
- Pregnancy is nine calendar months, by postponing delivery, not by changing stored due dates; the chance per day is
  scaled so families stay the size they are in vanilla. Tournaments, persuasion retries, trade agreements and the
  story mode time limit keep their vanilla length in days (each can be switched to follow the calendar).
- The era text ("AD"), month names and word order are settings, and other mods can set them through
  `WarbandDateTime.Api`.
- The mod adds no data of its own to the save.

## Contents

- [docs/RESEARCH.md](docs/RESEARCH.md): how campaign time works in the game, the options considered, the chosen
  design, every place the game shows a date, the API, save compatibility, and what is still open or unverified.
- [docs/TESTING.md](docs/TESTING.md): the offline tests and the unattended in-game run (`tools/Invoke-DateTest.cmd`), which moves a
  save between the modded and the unmodded game and compares every hero age.
- `src/WarbandDateTime`, `Module/`: the mod. `deploy.ps1` builds it and copies it into the game.
- [tools/DateSiteScan](tools/DateSiteScan/Program.cs): IL scan that lists every place the game turns a campaign time
  into text. Run it again after a game update: `dotnet run Program.cs -- "<game install path>"`.

## Licence

AGPLv3, see [LICENSE](LICENSE). Section 16 of the research notes lists one open decision about API-only use.
