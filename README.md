![NetWorth logo](docs/logo.svg)

# NetWorth

A desktop app that shows the bank and investment accounts of a household in one place: what is there, where it goes and what changes. It runs on your own PC, in Dutch or English, and opens no network connection.

A bar on top holds the filters (person, account, category and period), a button that hides every amount until you turn it off, and the language; on Import and Household the filters are away. The period list holds "All", with the date it starts, and then 5 years, 3 years, 24, 12 and 6 months, each only when it is shorter than "All"; the app starts on the period you picked last. "All" starts at the first payment of the picked account or person, and for the household at the later of the two people's first payments on their own accounts. The Overview screen shows a strip with the main numbers on top (the net worth now and against 12 months ago, what was left over in the last full month, the savings rate over the last 12 full months, the fixed costs per month, the expected balance before the next salary and, when money moved to an investment platform, what went out), three charts in a row under it (the net worth per month as stacked areas for House, Savings, Current and Investments with their names and amounts beside the plot and the same numbers in a table, income against spending per month, and the expected balance until the next salary), and three lists under them (the accounts with their balances, that month's spending per category, and what to look at). A euro account whose data stops more than 14 days behind the newest euro account shows amber on its account. The filters choose the person, the account, the period and the category, and a joint account counts for half when one person is picked. On the overview the period changes only the net worth chart and which waiting payments count, and the category only the spending per category. The Spending screen shows the last full month per category against the average of the 12 months before, the picked category per month with its payments, and 12 months per category in a table. A month the payments do not reach shows a dash, and the Overview, Spending, Fixed costs and Shared account screens say how far the payments go when that is before the end of the month shown. A payment without a category counts by its direction (money in is income, money out is spending), a move between own accounts counts as neither, the category Moved (money sent to an investment platform, still yours) counts as neither in both directions, only euro accounts count, and an account that shares only the balance per month adds no payments. The Import screen reads Rabobank CSV exports (a Dutch or English header, UTF-8 or Windows-1252, several accounts in one file) and Trade Republic CSV exports into the database, skipping rows that are already there and reporting where a Rabobank balance does not add up. An import also saves how far the file's data goes for each account it holds, and an account's data counts up to the later of that date and its newest row. Importing a file again also saves the category anew for payments already there, on an account that keeps only amounts and categories; a choice you made stays. The app works out whose a new account is from what the files hold, never from their names: an IBAN of one person or a name it knows for one person in the transfers of a Trade Republic file, or on the payments to a new Rabobank account. It fills that owner in, with the reason, and you can change it; without proof you choose the owner, and Import waits until you have. A Trade Republic file names no account and no balance: each person has one account, and the balance is the sum of all rows, so export from the day the account was opened. Its trades count as a move between own accounts, its dividends and interest as income. The Household screen sets for each account a name (also asked at import; without one it is the bank and the last four digits), its kind (current or savings), the owner and what the household sees of it, and it takes the names of the two people, which then replace "Me" and "Partner"; a stricter level deletes what it hides from the rows already saved, and the rules learned from that account's payments (those rules work on every account). It also takes the IBAN of a Trade Republic account, so money sent to it is not spending. A second list there takes own IBANs of accounts you import no file for, each with a name if you like and the number of payments to or from it: every such payment is an own transfer, also one imported before (on an account that keeps only amounts and categories, after you import its file again). The Transactions screen lists the payments under the filters, with the category of each and the step that gave it: an own transfer, a choice you made, a rule, or the category saved with the row (from a Trade Republic row type, or computed at a level that hides the texts). A rule never changes a saved category. Where none of those steps gives a category to money going out, a small classifier on this PC may suggest one: it learns from the payments of all accounts that do have a spending category, and reads the words of the payee and the description. A suggestion counts in the category numbers, is marked Suggestion on the Transactions screen until you answer it and is never saved with the payment. Only euro accounts get one. The payments that wait are listed with how sure the app is, their number shows next to Transactions and on the overview, and the list says how many of the suggestions you answered were right. A correction sets the category for one payment or makes a rule for its payee, after showing how many payments the rule changes, and a rule never overrules a choice you made. Where two rules of the same sort match a payment, the one you saved last wins. A rule on an IBAN or creditor ID also holds the payee name, so two shops on one IBAN keep their own rule. When the payee is only a payment service, the rule keys on words of the description, which you can change in a text box. To mark an investment platform, give one of its payments the category Moved, with Always for the later ones. The Overview then shows what you moved in the last full month, and the Spending screen lists per platform what went out and what came back; the net worth counts such money only once you type today's value as Investments on the Values screen. Own transfer is one of the categories you can pick; a payment found by its IBAN cannot be corrected. The Values screen takes the value of a house, a mortgage, investments, savings (one total per owner, for accounts without a file) and a pension by hand, each with its date, and lists the balances on 1 January of a chosen year. Typed values count in the net worth when all accounts are picked; a pension is an amount per year and stays out. On this screen the period and category filters change nothing, and a picked account changes only the 1 January table. The Fixed costs screen lists the costs the app finds itself: the same payee on the same account, about the same amount, every month, 4 weeks, quarter, half year or year (3 payments, 2 for a yearly one), with what each costs per month and per year and how it compares with a year ago. It needs an account that saves payees, and the period filter changes nothing on it. The overview adds the fixed costs per month and, when there is something, a list to look at: payments that wait for a category, a price rise, a category at least € 50 and 25% above its average, or a euro account whose data stops more than 14 days behind the newest euro account, with the month to import its file from. It also shows the expected balance until the next salary, per day, as a chart and a table. A salary is money in every month or 4 weeks, at least half as large as the largest such money in of the last two months, and the forecast runs to the first one expected; holiday pay, a bonus or early December pay do not break it, and a salary paid into the joint account counts whoever is picked. It counts the accounts with a salary or a fixed cost, subtracts the fixed costs and regular transfers to other accounts that are still to come, and the usual spending per day of the last 13 weeks. An account whose data stops more than 14 days before the newest one is left out, an account that saves no payee shows no salary or fixed cost, and when the salary should already be there, it asks for newer files. The filters pick the accounts and shares; the period and category filters change nothing on it. The Shared account screen shows, for the accounts in euro that both own, what they paid for per category, who paid in, and each person's fair share, half each and by income side by side. Money from a person's own account counts as paid in by that person, minus what goes back to it; for an account you import no file of, say whose it is in that list on the Household screen. Money in from anyone else is its own line, unless it has a spending category: then it lowers that cost. Money in the category Moved is no cost, and what comes back from a platform is not in that line. By income uses what the Spending screen counts as income on each person's own accounts, over the months both have payments, and shows a dash with the reason when it cannot. The period filter picks the full months, the account filter picks one joint account, and the category filter narrows only the costs; the person filter only moves where "All" starts there. The data lives in an encrypted database on this PC, and the Household screen makes and restores backups. Texts on screen stay short: a longer explanation opens behind an (i) button, whose text key in `Texts.cs` ends in `More`.

## Run it

You need Windows and the .NET 10 SDK, exactly 10.0.405 (`global.json` pins it). Installing also needs Git and the Visual Studio C++ build tools (the "Desktop development with C++" workload). To install the app for your own account, without administrator rights, run this in the repository folder:

```powershell
powershell -ExecutionPolicy Bypass -File scripts/install.ps1
```

It builds the release version with native AOT (the app is compiled to machine code, so it runs without a .NET install), puts it in `%LOCALAPPDATA%\Programs\NetWorth`, makes a Start menu shortcut and lists NetWorth under Windows' installed apps. It installs merged code only: it stops on uncommitted changes and on a commit that is not in `origin/main`.

- **Update:** close NetWorth, pull `main` and run the same command.
- **Remove:** Settings, Apps, Installed apps, NetWorth, Uninstall. Your data stays in `%LOCALAPPDATA%\NetWorth`: delete that folder by hand only when you no longer want it.

To run the code you are working on, without installing:

```powershell
dotnet run --project src/NetWorth.App
```

## The database

The data lives in `%LOCALAPPDATA%\NetWorth\data`, outside every repo: one encrypted database (`networth.db`), two key files and `start-times.txt`, the log of start times (see Check it). The encryption is SQLite3MC (chacha20). The database key is 32 random bytes, wrapped twice:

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
