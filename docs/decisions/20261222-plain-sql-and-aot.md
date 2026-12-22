# Plain SQL and native AOT

Source: the design of 2026-12-22 and the owner's answers. Only the owner's decisions are here.

## 1. How does the app talk to its database?

**Decision:** plain SQL on Microsoft.Data.Sqlite, as an experiment; EF Core may come back later (the owner, 2026-12-22: "Use simple SQL then for now, as an experiment, while keeping the possibility open for EF Core later").

**Alternatives**
- **Plain SQL (chosen):** all SQL stays in NetWorth.DAL, every value goes in as a parameter, and the table and column names are what EF Core mapped, so EF Core can return without a data change.
- Keep EF Core: less own code, but EF Core cannot publish with native AOT (Microsoft calls its own AOT route "highly experimental"), and the app used it in one place, for one table.

**Why:** native AOT needs the way out of EF Core. Measured on the owner's PC on 2026-12-22 (8 starts, median): the normal build with EF Core starts in 1.78 s, native AOT without it in 0.18 s. **Undo:** EF Core can come back; the stored data does not change.

## 2. How is the app published?

**Decision:** native AOT (`PublishAot`), proposed by Claude and chosen by the owner on 2026-12-22: "I really like the idea of small and fast".

**Alternatives**
- **Native AOT (chosen):** 0.18 s start, 105 MB memory, 16 MB zip.
- ReadyToRun: 0.79 s, 163 MB, 60 MB; one build setting, and it also works for Linux later.
- Normal build: 1.78 s, 179 MB, 50 MB; the .NET runtime is included.

(Measured on the owner's PC on 2026-12-22, 8 starts, median.)

**Why:** small and fast. **Undo:** one build setting; the code stays the same.

## 3. How is the start time checked?

**Decision:** the app records each start itself (the owner, 2026-12-22).

**Alternatives**
- **The app records each start (chosen):** one line per start in `start-times.txt` in the data folder, from the first line of `Main` to the second drawn frame; a script reports the median and flags the starts over 2 seconds.
- A measure script in the repo: it publishes the app with a temporary timing hook and measures on made-up data when needed; the shipped app stays unchanged.
- The app warns when slow: a warning only when a start takes over 2 seconds; nothing is recorded.

**Why:** numbers from real use, so every later change can be checked against them. **Undo:** easy, the recording is a few lines.

**Narrowed (2026-12-22, review round 1):** only Release builds record a start; a Debug start (`dotnet run`) writes nothing to `start-times.txt`, so Debug starts do not mix into the log of the published app.
