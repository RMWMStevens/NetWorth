# NetWorth

A desktop app that shows the bank and investment accounts of a household in one place: what is there, where it goes and what changes. It runs on your own PC, in Dutch or English, and opens no network connection.

This is the first step: the window with its navigation and the language switch. The screens are still empty.

## Run it

You need the .NET 10 SDK on Windows.

```powershell
dotnet run --project src/NetWorth.App
```

## Check it

```powershell
dotnet restore NetWorth.slnx --locked-mode
dotnet format NetWorth.slnx --verify-no-changes --no-restore
dotnet build NetWorth.slnx -c Release --no-restore
dotnet test NetWorth.slnx -c Release --no-build
```

The tests use made-up data only, in code or in `tests/NetWorth.Tests/TestData/`. Never put a real bank file in this folder.

## Data guard

No bank data goes into this repository:

- `.gitignore` is a list of what is allowed. A new kind of file needs its own line.
- The hooks in `.githooks` refuse a commit or push with a file that is not on that list (also after `git add -f`), a binary file, a line that looks like a data row, or an IBAN with right check digits. Made-up accounts start with `NL00`, which never passes that check. The made-up test CSVs in `tests/NetWorth.Tests/TestData/` are on the list by exact name, one line per file: they skip the data-row rule, and the IBAN rule still applies to them.
- A build turns the hooks on (`git config core.hooksPath .githooks`).
- CI runs the same check over every commit of a pull request or push.
- The app's `DataPath` refuses a path inside a git folder, for the database, backups and imports to come.

It does **not** stop:

- a file uploaded or text typed on github.com (pull requests and issues too);
- `git commit --no-verify` with `git push --no-verify`: CI then fails, but the data is already on GitHub;
- a clone that was never built, or a branch from before the hooks: they have no hooks;
- a change to `.gitignore` or the hooks themselves;
- a screenshot, a name or an amount in ordinary text, or data that is zipped into text or otherwise disguised;
- a data row without an IBAN, other than one of 9 or more fields split by `,` or `;` with no space after them, all in quotes or with a date written as `2026-01-31`;
- a data row in one of the named test CSVs in `tests/NetWorth.Tests/TestData/`: they skip that rule on purpose;
- a branch name or the message of a tag.

A false alarm: rewrite the line (write the IBAN as `NL00…`, or split the made-up value in code).

## CI

A run has one of two profiles: **fast** (data check and build) while the repository is private, **full** (data check, build and tests) when it is public. The repository variable `CI_PROFILE` set to `fast` or `full` overrides this. A draft pull request runs only the data check.

## No network

`tests/NetWorth.Tests/OfflineTests.cs` fails when the app's own code refers to a network API, or when a package or a new version of one appears that is not on its list. Check it for network code before it goes on the list.

## Privacy

Windows is told to send no crash report for the app: a report holds parts of the app's memory. The app remembers your language in `%LOCALAPPDATA%\NetWorth\language.txt`.

## Decisions

Why the app is built this way: [`docs/decisions/`](docs/decisions/README.md).

## Licence

All rights reserved: see [`LICENSE`](LICENSE). Code from others is not merged.
