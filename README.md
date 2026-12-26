![NetWorth logo](docs/logo.svg)

# NetWorth

NetWorth is a desktop app that shows the bank and investment accounts of a household in one place: what is there, where it goes and what changes. It runs on your own PC, in Dutch or English, and opens no network connection.

I made it because I want one picture of what our money does over the years, without that picture living in a cloud service. A bank's app shows that bank's accounts; NetWorth reads the CSV files you download and puts all of them together, here on this PC.

## Run it

You need Windows and the .NET 10 SDK, exactly 10.0.405 (`global.json` pins that version and refuses every other one). Installing also needs Git, because the installer checks that your commit is merged, and the Visual Studio C++ build tools (the "Desktop development with C++" workload), because it builds the app on your PC.

To install the app for your own account, without administrator rights, run this in the repository folder:

```powershell
powershell -ExecutionPolicy Bypass -File scripts/install.ps1
```

It builds the release version with native AOT (the app is compiled to machine code, so it runs without a .NET install), puts it in `%LOCALAPPDATA%\Programs\NetWorth`, makes a Start menu shortcut and lists NetWorth under Windows' installed apps. It installs merged code only: it stops on uncommitted changes and on a commit that is not in `origin/main`, because a newer version can upgrade the database and an older one then refuses it.

- **Update:** close NetWorth, pull `main` and run the same command.
- **Remove:** Settings, Apps, Installed apps, NetWorth, Uninstall. Your data stays in `%LOCALAPPDATA%\NetWorth`: delete that folder by hand only when you no longer want it.

To run the code you are working on, without installing:

```powershell
dotnet run --project src/NetWorth.App
```

## The screens

The app has eight screens. What each one does is written down in [the screens page](docs/screens.md), with a heading per screen; the screens get their own page because a wall of text helps nobody. This README keeps to running and checking the app.

## The database

The data lives in `%LOCALAPPDATA%\NetWorth\data`, outside every repo, so no commit can sweep it up: one encrypted database (`networth.db`), two key files and `start-times.txt`, the log of start times (see Check it). The encryption is SQLite3MC (chacha20). The database key is 32 random bytes, wrapped twice:

- `key.dpapi` is protected with the Windows sign-in of your account (DPAPI), so the app opens without a question.
- `key.recovery` is protected with a recovery key on paper. The first start shows that key once: write it down and keep it off the PC. It opens the data when Windows cannot (a new PC, a reset), and it opens a backup on its own.

The Household screen makes a backup, one encrypted file named with its date, into a folder you pick outside git and outside the folders STACK syncs, shows the date of the last one, and restores one. A restore asks the recovery key and replaces the current database only after the backup copy is proven to open and pass its integrity check; a failure puts the old files back.

The app runs on Windows only: the database key opens with the Windows sign-in, which has no equivalent elsewhere.

## Check it

```powershell
dotnet restore NetWorth.slnx --locked-mode
dotnet format NetWorth.slnx --verify-no-changes --no-restore
dotnet build NetWorth.slnx -c Release --no-restore
dotnet test NetWorth.slnx -c Release --no-build
```

The tests use made-up data only, in code or in `tests/NetWorth.Tests/TestData/`. Never put a real bank file in this folder.

To spare the SSD, a test keeps its database in memory (`MemoryDatabase.Open()`) unless it is about the file, the keys, a backup, a restore or the import time. Those use `FileVault.At(...)`, which does not wait for the disk; the 10,000-row import keeps the app's own settings, because its time is what it tests. A build without `-r` copies only the native libraries of the system that builds, without their debug files (`Directory.Build.props`).

Every start of a Release build appends one line to `start-times.txt` in the data folder: the time and the milliseconds from the first line of `Main` to the second drawn frame. A Debug build (`dotnet run`) records nothing, so its starts do not mix into the log of the published app. `python scripts/report-start-times.py` prints the median and flags the starts over 2 seconds.

## Data guard

No bank data goes into this repository:

- `.gitignore` is a list of what is allowed. A new kind of file needs its own line.
- The hooks in `.githooks` refuse a commit or push with a file that is not on that list (also after `git add -f`), a binary file other than the app icon, a line that looks like a data row, or an IBAN with right check digits. Made-up accounts start with `NL00`, which never passes that check. The made-up test CSVs in `tests/NetWorth.Tests/TestData/` are on the list by exact name, one line per file: they skip the data-row rule, and the IBAN rule still applies to them. The app icon, `src/NetWorth.App/logo.ico`, is allowed by exact name and content: a new icon needs its SHA-256 in `.githooks/check`, in the same commit.
- A build turns the hooks on (`git config core.hooksPath .githooks`).
- CI runs the same check over every commit of a pull request or push.
- The app's `DataPath` refuses a path inside a git folder and a backup target inside a folder STACK syncs; the database, the backups and the imports all go through it. An import also refuses a file inside a folder STACK syncs, and never changes the file it reads.

It does **not** stop:

- a file uploaded or text typed on github.com (pull requests, issues and the wiki too);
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

## Wiki

The wiki on GitHub is generated from `README.md` and `docs/`: every push to `main` that changes them rebuilds it. On the next run, a page edited by hand in the wiki is overwritten and a page added there is deleted. Change the docs, not the wiki. The tests of the script that makes it: `python .github/scripts/tests/test-wiki-from-docs.py`.

## No network

`tests/NetWorth.Tests/OfflineTests.cs` fails when the app's own code refers to a network API, or when a package or a new version of one appears that is not on its list. Check it for network code before it goes on the list.

## Privacy

Windows is told to send no crash report for the app: a report holds parts of the app's memory. The app remembers your language in `%LOCALAPPDATA%\NetWorth\language.txt`; the database, its key files and the start-time log live in `%LOCALAPPDATA%\NetWorth\data`.

## Decisions

Why the app is built this way: [`docs/decisions/`](docs/decisions/README.md).

## Licence

All rights reserved: see [`LICENSE`](LICENSE). Code from others is not merged.
