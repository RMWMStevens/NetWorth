using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using NetWorth.App;
using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.Tests;

/// <summary>The import of one file into the database: dedup, conflicts, levels, guards.</summary>
public sealed class BankImporterTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    private static VaultSession OpenSession() => MemoryDatabase.Open();

    private string CopyOf(string name)
    {
        var target = _temp.PathTo(name);
        File.Copy(TestFiles.PathOf(name), target);
        return target;
    }

    private static Dictionary<AccountKey, NewAccountChoice> NoChoices() => new();

    [Fact]
    public void ImportFile_DutchFile_CreatesTheAccountAndImportsEveryRow()
    {
        using var session = OpenSession();

        var report = new BankImporter().ImportFile(session, CopyOf("rabobank.csv"), NoChoices());

        Assert.False(report.Stopped);
        var account = Assert.Single(report.Accounts);
        Assert.Equal(5, account.Imported);
        Assert.Equal(0, account.AlreadyThere);
        Assert.Empty(account.BalanceGaps);
        var stored = session.FindAccount("NL00TEST0000000001", "EUR");
        Assert.NotNull(stored);
        Assert.Equal(AccountOwner.Me, stored.Owner);
        Assert.Equal(AccountLevel.Everything, stored.Level);
        Assert.Equal(5, session.ListTransactions(stored.Id).Count);
    }

    [Fact]
    public void ImportFile_EnglishFile_GivesTheSameRowsAsTheDutchFile()
    {
        using var session = OpenSession();
        var importer = new BankImporter();

        importer.ImportFile(session, CopyOf("rabobank.csv"), NoChoices());
        var dutch = Dump(session);
        using var other = OpenSession();
        importer.ImportFile(other, CopyOf("rabobank-english.csv"), NoChoices());
        var english = Dump(other);

        Assert.Equal(dutch, english);
    }

    [Fact]
    public void ImportFile_SameFileAgain_SkipsEveryRow()
    {
        using var session = OpenSession();
        var importer = new BankImporter();
        var path = CopyOf("rabobank.csv");
        importer.ImportFile(session, path, NoChoices());

        var report = importer.ImportFile(session, path, NoChoices());

        var account = Assert.Single(report.Accounts);
        Assert.Equal(0, account.Imported);
        Assert.Equal(5, account.AlreadyThere);
        var stored = session.FindAccount("NL00TEST0000000001", "EUR")!;
        Assert.Equal(5, session.ListTransactions(stored.Id).Count);
    }

    [Fact]
    public void ImportFile_SetsTheFilesCoverageOnEveryTouchedAccount()
    {
        using var session = OpenSession();

        new BankImporter().ImportFile(session, CopyOf("rabobank-two-accounts.csv"), NoChoices());

        // The file's newest row is 6 January; the first account's own newest row is 4 January.
        // Both accounts count as covered to the file's end, not only to their own newest row.
        var first = session.FindAccount("NL00TEST0000000001", "EUR")!;
        var second = session.FindAccount("NL00TEST0000000002", "EUR")!;
        Assert.Equal(new DateOnly(2026, 1, 6), first.FileDataUpTo);
        Assert.Equal(new DateOnly(2026, 1, 6), second.FileDataUpTo);
    }

    [Fact]
    public void ImportFile_AtBalancesOnly_SetsTheCoverageToo()
    {
        using var session = OpenSession();
        var choices = new Dictionary<AccountKey, NewAccountChoice>
        {
            [new AccountKey("NL00TEST0000000001", "EUR")] = new(AccountOwner.Me, AccountLevel.BalancesOnly),
        };

        new BankImporter().ImportFile(session, CopyOf("rabobank.csv"), choices);

        var account = session.FindAccount("NL00TEST0000000001", "EUR")!;
        Assert.Equal(new DateOnly(2026, 1, 31), account.FileDataUpTo);
    }

    [Fact]
    public void ImportFile_WithAnOlderFileAfterANewerOne_KeepsTheNewerCoverage()
    {
        using var session = OpenSession();
        var importer = new BankImporter();
        // The same export with one more row, in February, so the file reaches 2 February.
        var path = _temp.PathTo("rabobank-february.csv");
        var lines = File.ReadAllLines(TestFiles.PathOf("rabobank.csv"));
        var february = lines[1]
            .Replace("\"1\",\"2026-01-02\"", "\"6\",\"2026-02-02\"", StringComparison.Ordinal)
            .Replace("\"+1000,00\",\"+1000,00\"", "\"+100,00\",\"+925,75\"", StringComparison.Ordinal);
        File.WriteAllLines(path, [.. lines, february]);
        importer.ImportFile(session, path, NoChoices());

        importer.ImportFile(session, CopyOf("rabobank.csv"), NoChoices());

        var account = session.FindAccount("NL00TEST0000000001", "EUR")!;
        Assert.Equal(new DateOnly(2026, 2, 2), account.FileDataUpTo);
    }

    [Fact]
    public void ImportFile_MonthThenYearThenBothAgain_GivesTheSameDatabase()
    {
        var lines = File.ReadAllLines(TestFiles.PathOf("rabobank.csv"));
        var month = _temp.PathTo("month.csv");
        File.WriteAllLines(month, lines.Take(4));
        var year = CopyOf("rabobank.csv");

        using var first = OpenSession();
        var importer = new BankImporter();
        importer.ImportFile(first, month, NoChoices());
        importer.ImportFile(first, year, NoChoices());
        importer.ImportFile(first, month, NoChoices());
        importer.ImportFile(first, year, NoChoices());
        var dumpFirst = Dump(first);

        using var second = OpenSession();
        importer.ImportFile(second, year, NoChoices());
        importer.ImportFile(second, month, NoChoices());
        var dumpSecond = Dump(second);

        Assert.Equal(dumpFirst, dumpSecond);
        Assert.Equal(5, dumpFirst.Count);
    }

    [Fact]
    public void ImportFile_SameKeyWithOtherContent_StopsTheFileAndSavesNothing()
    {
        using var session = OpenSession();
        var importer = new BankImporter();
        importer.ImportFile(session, CopyOf("rabobank.csv"), NoChoices());
        var changed = _temp.PathTo("changed.csv");
        File.WriteAllText(changed, File.ReadAllText(TestFiles.PathOf("rabobank.csv")).Replace("-42,17", "-43,17", StringComparison.Ordinal));

        var report = importer.ImportFile(session, changed, NoChoices());

        Assert.True(report.Stopped);
        Assert.Equal(new DateOnly(2026, 1, 5), report.ConflictDate);
        var stored = session.FindAccount("NL00TEST0000000001", "EUR")!;
        Assert.Equal(5, session.ListTransactions(stored.Id).Count);
    }

    [Fact]
    public void ImportFile_ConflictInOneAccount_RollsBackTheWholeFile()
    {
        using var session = OpenSession();
        var importer = new BankImporter();
        // Only the second account is in the database, so the next file conflicts on it after
        // inserting the first account: the rollback must take those inserts back.
        var lines = File.ReadAllLines(TestFiles.PathOf("rabobank-two-accounts.csv"));
        var onlySecond = _temp.PathTo("only-second.csv");
        File.WriteAllLines(onlySecond, new[] { lines[0] }.Concat(lines.Skip(4)));
        importer.ImportFile(session, onlySecond, NoChoices());
        var changed = _temp.PathTo("changed.csv");
        File.WriteAllText(changed, File.ReadAllText(TestFiles.PathOf("rabobank-two-accounts.csv")).Replace("-25,00", "-26,00", StringComparison.Ordinal));

        var report = importer.ImportFile(session, changed, NoChoices());

        Assert.True(report.Stopped);
        var account = Assert.Single(session.ListAccounts());
        Assert.Equal("NL00TEST0000000002", account.Iban);
        Assert.Equal(2, session.ListTransactions(account.Id).Count);
    }

    [Fact]
    public void ImportFile_NewAccountWithAChoice_UsesTheChosenOwnerAndLevel()
    {
        using var session = OpenSession();
        var choices = new Dictionary<AccountKey, NewAccountChoice>
        {
            [new AccountKey("NL00TEST0000000001", "EUR")] = new(AccountOwner.Partner, AccountLevel.AmountsAndCategories),
        };

        new BankImporter().ImportFile(session, CopyOf("rabobank.csv"), choices);

        var account = session.FindAccount("NL00TEST0000000001", "EUR")!;
        Assert.Equal(AccountOwner.Partner, account.Owner);
        Assert.Equal(AccountLevel.AmountsAndCategories, account.Level);
        var transactions = session.ListTransactions(account.Id);
        Assert.Equal(5, transactions.Count);
        Assert.All(transactions, transaction =>
        {
            Assert.Null(transaction.Description);
            Assert.Null(transaction.CounterpartyName);
            Assert.Null(transaction.CounterpartyIban);
        });
        Assert.Equal(100000, transactions[0].AmountCents);
    }

    [Fact]
    public void ImportFile_AtTheLevelThatHidesTheTexts_SavesTheComputedCategory()
    {
        using var session = OpenSession();
        // A rule from another account works everywhere, so the shop row gets its category now,
        // while the full row is still at hand.
        var other = new Account { Iban = "NL00TEST0000000009", Currency = "EUR", Owner = AccountOwner.Me, Level = AccountLevel.Everything };
        session.AddAccount(other);
        session.AddOrUpdateRule(other.Id, RuleKind.Name, "Supermarkt Voorbeeld", Category.Groceries);
        var choices = new Dictionary<AccountKey, NewAccountChoice>
        {
            [new AccountKey("NL00TEST0000000001", "EUR")] = new(AccountOwner.Me, AccountLevel.AmountsAndCategories),
        };

        new BankImporter().ImportFile(session, CopyOf("rabobank.csv"), choices);

        var account = session.FindAccount("NL00TEST0000000001", "EUR")!;
        var transactions = session.ListTransactions(account.Id);
        Assert.All(transactions, transaction => Assert.Null(transaction.Description));
        var shop = transactions.Single(transaction => transaction.AmountCents == -4217);
        Assert.Equal(Category.Groceries, shop.SavedCategory);
        Assert.All(
            transactions.Where(transaction => transaction.AmountCents != -4217),
            transaction => Assert.Null(transaction.SavedCategory));
    }

    [Fact]
    public void ImportFile_BalancesOnly_SavesOneBalancePerMonthAndNoPayments()
    {
        using var session = OpenSession();
        var choices = new Dictionary<AccountKey, NewAccountChoice>
        {
            [new AccountKey("NL00TEST0000000001", "EUR")] = new(AccountOwner.Me, AccountLevel.BalancesOnly),
        };

        var report = new BankImporter().ImportFile(session, CopyOf("rabobank.csv"), choices);

        var accountReport = Assert.Single(report.Accounts);
        Assert.True(accountReport.NoPaymentsSaved);
        var account = session.FindAccount("NL00TEST0000000001", "EUR")!;
        Assert.Empty(session.ListTransactions(account.Id));
        var balance = Assert.Single(session.ListMonthlyBalances(account.Id));
        Assert.Equal("2026-01", balance.Month);
        Assert.Equal(82575, balance.BalanceCents);
        Assert.Equal(new DateOnly(2026, 1, 31), balance.BalanceDate);
    }

    [Fact]
    public void ImportFile_TwoAccounts_CreatesBoth()
    {
        using var session = OpenSession();

        var report = new BankImporter().ImportFile(session, CopyOf("rabobank-two-accounts.csv"), NoChoices());

        Assert.Equal(2, report.Accounts.Count);
        Assert.Equal(2, session.ListAccounts().Count);
        Assert.All(report.Accounts, account => Assert.Empty(account.BalanceGaps));
    }

    [Fact]
    public void ImportFile_ABalanceBreak_ReportsTheGapWithItsDate()
    {
        using var session = OpenSession();
        var changed = _temp.PathTo("changed.csv");
        File.WriteAllText(changed, File.ReadAllText(TestFiles.PathOf("rabobank.csv")).Replace("+832,33", "+800,00", StringComparison.Ordinal));

        var report = new BankImporter().ImportFile(session, changed, NoChoices());

        var account = Assert.Single(report.Accounts);
        Assert.Contains(new DateOnly(2026, 1, 10), account.BalanceGaps);
    }

    [Fact]
    public void ImportFile_BalancesOnlyWithABalanceBreak_ReportsTheGap()
    {
        using var session = OpenSession();
        var choices = new Dictionary<AccountKey, NewAccountChoice>
        {
            [new AccountKey("NL00TEST0000000001", "EUR")] = new(AccountOwner.Me, AccountLevel.BalancesOnly),
        };
        var changed = _temp.PathTo("changed.csv");
        File.WriteAllText(changed, File.ReadAllText(TestFiles.PathOf("rabobank.csv")).Replace("+832,33", "+800,00", StringComparison.Ordinal));

        var report = new BankImporter().ImportFile(session, changed, choices);

        var account = Assert.Single(report.Accounts);
        Assert.True(account.NoPaymentsSaved);
        Assert.Contains(new DateOnly(2026, 1, 10), account.BalanceGaps);
    }

    [Fact]
    public void ImportFile_LeavesTheFileUntouchedAndUnlocked()
    {
        using var session = OpenSession();
        var path = CopyOf("rabobank.csv");
        var before = SHA256.HashData(File.ReadAllBytes(path));

        new BankImporter().ImportFile(session, path, NoChoices());

        Assert.Equal(before, SHA256.HashData(File.ReadAllBytes(path)));
        using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
        }
    }

    [Fact]
    public void ImportFile_PathInsideAGitFolder_IsRefused()
    {
        using var session = OpenSession();
        var folder = _temp.PathTo("repo");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, ".git"), "gitdir: elsewhere");
        var path = Path.Combine(folder, "rabobank.csv");
        File.Copy(TestFiles.PathOf("rabobank.csv"), path);

        var error = Assert.Throws<KnownErrorException>(() => new BankImporter().ImportFile(session, path, NoChoices()));

        Assert.Equal(ErrorKind.InsideGitFolder, error.Kind);
        Assert.Empty(session.ListAccounts());
    }

    [Fact]
    public void ImportFile_PathInAStackFolder_IsRefused()
    {
        using var session = OpenSession();
        var stack = _temp.PathTo("stack");
        Directory.CreateDirectory(stack);
        var path = Path.Combine(stack, "rabobank.csv");
        File.Copy(TestFiles.PathOf("rabobank.csv"), path);
        var importer = new BankImporter(p => DataPath.OutsideStack(p, new[] { stack }));

        var error = Assert.Throws<KnownErrorException>(() => importer.ImportFile(session, path, NoChoices()));

        Assert.Equal(ErrorKind.InsideStackFolder, error.Kind);
        Assert.Empty(session.ListAccounts());
    }

    [Fact]
    public void ImportFile_TenThousandRows_ImportsThemAll()
    {
        // A real file with the app's own settings: the time a user waits is what this measures.
        var vault = new Vault(_temp.PathTo("data"), new FakeKeyProtector());
        vault.Create(RecoveryKey.Generate());
        using var session = vault.OpenWithWindowsKey();
        var path = GenerateBigFile();

        var started = Stopwatch.StartNew();
        var report = new BankImporter().ImportFile(session, path, NoChoices());
        started.Stop();

        var account = Assert.Single(report.Accounts);
        Assert.Equal(10000, account.Imported);
        Assert.Empty(account.BalanceGaps);
        var stored = session.FindAccount("NL00TEST0000000001", "EUR")!;
        Assert.Equal(10000, session.ListTransactions(stored.Id).Count);
        Console.WriteLine($"10000 rows imported in {started.ElapsedMilliseconds} ms");
        Assert.True(started.Elapsed < TimeSpan.FromSeconds(10), $"took {started.Elapsed}");
    }

    private string GenerateBigFile()
    {
        var path = _temp.PathTo("big.csv");
        var header = File.ReadAllLines(TestFiles.PathOf("rabobank.csv"))[0];
        var lines = new List<string> { header };
        long balance = 0;
        for (var number = 1; number <= 10000; number++)
        {
            var euros = number % 200 - 100;
            balance += euros * 100;
            var fields = new string[26];
            fields[0] = "NL00TEST0000000001";
            fields[1] = "EUR";
            fields[2] = "RABONL2U";
            fields[3] = number.ToString(CultureInfo.InvariantCulture);
            fields[4] = new DateOnly(2026, 1, 1).AddDays(number / 34).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            fields[6] = Signed(euros) + ",00";
            fields[7] = Signed(balance / 100) + ",00";
            fields[19] = "Row " + number.ToString(CultureInfo.InvariantCulture);
            lines.Add(string.Join(",", fields.Select(field => "\"" + field + "\"")));
        }

        File.WriteAllLines(path, lines);
        return path;

        static string Signed(long value) => value >= 0 ? "+" + value.ToString(CultureInfo.InvariantCulture) : value.ToString(CultureInfo.InvariantCulture);
    }

    private static List<string> Dump(VaultSession session) =>
        session.ListAccounts()
            .SelectMany(account => session.ListTransactions(account.Id).Select(transaction =>
                string.Create(CultureInfo.InvariantCulture, $"{transaction.DedupKey}|{transaction.ContentHash}|{transaction.BookingDate:yyyy-MM-dd}|{transaction.AmountCents}|{transaction.BalanceAfterCents}|{transaction.Description}")))
            .OrderBy(line => line, StringComparer.Ordinal)
            .ToList();
}
