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

The tests use made-up data only. Never put a real bank file in this folder.

## CI

A run has one of two profiles: **fast** (build only) while the repository is private, **full** (build and tests) when it is public. The repository variable `CI_PROFILE` set to `fast` or `full` overrides this. A draft pull request runs nothing.

## No network

`tests/NetWorth.Tests/OfflineTests.cs` fails when the app's own code refers to a network API, or when a package appears that is not on its list. A new or updated package is checked for network code before it goes on the list.

## Privacy

Windows is told to send no crash report for the app: a report holds parts of the app's memory. The app remembers your language in `%LOCALAPPDATA%\NetWorth\language.txt`.

## Decisions

Why the app is built this way: [`docs/decisions/`](docs/decisions/README.md).
