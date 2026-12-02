# WarbandDateTime

A Mount & Blade II: Bannerlord mod that shows campaign dates as `3 January 1085` instead of `Summer 1, 1084`, with
seasons on the real-world months and a nine-month pregnancy.

Status: research only. No code yet.

## Design in short

- The 84-day year, seasons, ageing and day and night are not changed. Only the date text is.
- One week is one month (12 months of 7 days). Spring starts on 1 March.
- Pregnancy is extended to nine months by postponing delivery, not by changing stored due dates.
- The mod stores nothing in the save. It can be added to a running campaign and removed again.

## Docs

- [docs/RESEARCH.md](docs/RESEARCH.md): how campaign time works in the game, the options considered, the chosen
  design, patch points, save compatibility, and what is still unverified.
