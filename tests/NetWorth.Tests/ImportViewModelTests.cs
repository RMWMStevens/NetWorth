using System.Globalization;
using NetWorth.App;
using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.Tests;

/// <summary>The Import screen logic: the ready table, the report, the button and its reason, the language switch.</summary>
public sealed class ImportViewModelTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private Language _language = Language.English;
    private VaultSession? _session;

    public void Dispose()
    {
        _session?.Dispose();
        _temp.Dispose();
    }

    private VaultSession Session => _session ??= MemoryDatabase.Open();

    // A fixed year, and the culture of the language as MainViewModel sets it, so dates read the same.
    public ImportViewModelTests() => CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-GB");

    private ImportViewModel NewModel() => new(() => Session, () => Texts.For(_language), new FixedClock(2026, 3, 15));

    private string CopyOf(string name)
    {
        var target = _temp.PathTo(name);
        File.Copy(TestFiles.PathOf(name), target);
        return target;
    }

    private string UnknownFile()
    {
        var path = _temp.PathTo("unknown.csv");
        File.WriteAllText(path, "First,Second\nVoorbeeldregel,1\n");
        return path;
    }

    [Fact]
    public void UseFiles_DutchFile_ShowsOneNewAccountWithFiveRows()
    {
        var model = NewModel();

        model.UseFiles([CopyOf("rabobank.csv")]);

        Assert.Null(model.Error);
        var preview = Assert.Single(model.Accounts);
        Assert.True(preview.IsNew);
        Assert.Equal("NL00TEST0000000001", preview.Account.Iban);
        Assert.Equal(["rabobank.csv"], model.FileNames);
        // The ready table: one row, all new, and the balance adds up over the file's own rows.
        var row = Assert.Single(model.ReadyRows);
        Assert.Equal("rabobank.csv", row.FileName);
        Assert.Equal("New: NL00 TEST 0000 0000 01", row.AccountName);
        Assert.Equal("2 Jan - 31 Jan", row.PeriodText);
        Assert.Equal((5, 0), (row.New, row.Known));
        Assert.Equal(model.Texts.AddsUpAllRows, row.BalanceText);
        // Nothing proves whose the account is, so nothing is filled in and Import waits.
        Assert.False(preview.OwnerChosen);
        Assert.False(model.CanImport);
        Assert.Equal(string.Format(model.Texts.ChooseOwnerFirst, "NL00 TEST 0000 0000 01"), model.ImportHint);
        // Nothing is saved before the import.
        Assert.Empty(Session.ListAccounts());

        preview.ChooseOwner(AccountOwner.Me);
        Assert.True(model.CanImport);
        Assert.Null(model.ImportHint);
    }

    [Fact]
    public void UseFiles_UnknownHeader_ShowsTheFileNameAndTheErrorAndNoRow()
    {
        var model = NewModel();

        model.UseFiles([UnknownFile()]);

        Assert.NotNull(model.Error);
        Assert.Contains("unknown.csv", model.Error, StringComparison.Ordinal);
        Assert.Contains("misses these standard columns", model.Error, StringComparison.Ordinal);
        Assert.DoesNotContain("Voorbeeldregel", model.Error, StringComparison.Ordinal);
        Assert.False(model.CanImport);
        Assert.Empty(model.ReadyRows);
    }

    [Fact]
    public void UseFiles_AfterAGoodPick_ARefusedPickClearsTheEarlierOne()
    {
        var model = NewModel();
        model.UseFiles([CopyOf("rabobank.csv")]);
        model.Accounts[0].ChooseOwner(AccountOwner.Me);
        Assert.True(model.CanImport);

        model.UseFiles([UnknownFile()]);

        Assert.NotNull(model.Error);
        Assert.False(model.CanImport);
        Assert.Empty(model.FileNames);
        Assert.Empty(model.Accounts);
        Assert.Empty(model.ReadyRows);
    }

    [Fact]
    public void UseFiles_PathInsideAGitFolder_ShowsTheError()
    {
        var model = NewModel();
        var folder = _temp.PathTo("repo");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, ".git"), "gitdir: elsewhere");
        var path = Path.Combine(folder, "rabobank.csv");
        File.Copy(TestFiles.PathOf("rabobank.csv"), path);

        model.UseFiles([path]);

        Assert.NotNull(model.Error);
        Assert.Contains("git", model.Error, StringComparison.Ordinal);
        Assert.False(model.CanImport);
    }

    [Fact]
    public void UseFiles_WithAnUnreadableFile_KeepsTheGoodFilesAndShowsTheRefused()
    {
        var model = NewModel();

        model.UseFiles([CopyOf("rabobank.csv"), UnknownFile()]);

        Assert.Null(model.Error);
        Assert.Equal(["rabobank.csv"], model.FileNames);
        Assert.Equal(2, model.ReadyRows.Count);
        var refused = model.ReadyRows[1];
        Assert.Equal("unknown.csv", refused.FileName);
        Assert.Equal(model.Texts.NotImported, refused.AccountName);
        Assert.True(refused.Stopped);
        Assert.Contains("misses these standard columns", refused.BalanceText, StringComparison.Ordinal);

        model.Accounts[0].ChooseOwner(AccountOwner.Me);
        Assert.True(model.CanImport);
        model.Import();

        // The report keeps the refused file, after the imported one, and says what to do.
        Assert.Equal(2, model.ReportRows.Count);
        Assert.Equal("unknown.csv", model.ReportRows[1].FileName);
        Assert.True(model.ReportRows[1].Stopped);
        var entry = Assert.Single(model.LookAtEntries);
        Assert.Equal(string.Format(model.Texts.FileNotReadTitle, "unknown.csv"), entry.Title);
        Assert.Contains("misses these standard columns", entry.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void Import_AfterUseFiles_ImportsAndReports()
    {
        var model = NewModel();
        model.UseFiles([CopyOf("rabobank.csv")]);
        model.Accounts[0].ChooseOwner(AccountOwner.Me);

        model.Import();

        Assert.Null(model.Error);
        var row = Assert.Single(model.ReportRows);
        Assert.Equal("rabobank.csv", row.FileName);
        Assert.Equal((5, 0), (row.New, row.Known));
        Assert.Equal(model.Texts.OwnerMe, row.OwnerName);
        Assert.True(model.HasReport);
        Assert.False(model.HasPreview);
        var account = Session.FindAccount("NL00TEST0000000001", "EUR")!;
        Assert.Equal(5, Session.ListTransactions(account.Id).Count);
        Assert.False(model.CanImport);
        Assert.Empty(model.Accounts);
    }

    [Fact]
    public void UseFiles_ThenImport_ThePreviewCountsEqualTheReport()
    {
        var model = NewModel();
        // A known account with two new rows appended, so new and known both show.
        var extended = _temp.PathTo("extended.csv");
        var lines = File.ReadAllLines(TestFiles.PathOf("rabobank.csv")).ToList();
        var sixth = lines[2].Replace("\"2\",\"2026-01-05\"", "\"6\",\"2026-02-02\"", StringComparison.Ordinal)
            .Replace("\"-42,17\",\"+957,83\"", "\"+100,00\",\"+925,75\"", StringComparison.Ordinal);
        var seventh = sixth.Replace("\"6\",\"2026-02-02\"", "\"7\",\"2026-02-05\"", StringComparison.Ordinal)
            .Replace("\"+100,00\",\"+925,75\"", "\"-25,00\",\"+900,75\"", StringComparison.Ordinal);
        lines.Add(sixth);
        lines.Add(seventh);
        File.WriteAllLines(extended, lines);
        new BankImporter().ImportFile(Session, CopyOf("rabobank.csv"), new Dictionary<AccountKey, NewAccountChoice>());

        model.UseFiles([extended]);

        var preview = Assert.Single(model.ReadyRows);
        Assert.Equal((2, 5), (preview.New, preview.Known));
        Assert.Equal(model.Texts.AddsUpAllRows, preview.BalanceText);
        Assert.True(model.CanImport);

        model.Import();

        var report = Assert.Single(model.ReportRows);
        Assert.Equal((preview.New, preview.Known), (report.New, report.Known));
        Assert.Equal(preview.BalanceText, report.BalanceText);
    }

    [Fact]
    public void Import_WithABalanceGap_ReportsTheDate()
    {
        var model = NewModel();
        var changed = _temp.PathTo("changed.csv");
        File.WriteAllText(changed, File.ReadAllText(TestFiles.PathOf("rabobank.csv")).Replace("+832,33", "+800,00", StringComparison.Ordinal));
        model.UseFiles([changed]);

        // The preview already shows the gap, before anything is saved.
        var row = Assert.Single(model.ReadyRows);
        Assert.Equal(string.Format(model.Texts.GapOn, "10 Jan"), row.BalanceText);
        Assert.Equal(ImportTableRow.BalanceKind.Gap, row.Kind);

        model.Accounts[0].ChooseOwner(AccountOwner.Me);
        model.Import();

        var report = Assert.Single(model.ReportRows);
        Assert.Equal(row.BalanceText, report.BalanceText);
        Assert.Contains(model.LookAtEntries, entry => entry.Title == string.Format(model.Texts.GapEntryTitle, report.AccountName, "10 Jan"));
    }

    [Fact]
    public void Import_WithAnEarlierFailedFile_KeepsEachFilesOwnError()
    {
        var model = NewModel();
        var bad = CopyOf("rabobank-two-accounts.csv");
        var good = CopyOf("rabobank.csv");
        model.UseFiles([bad, good]);
        foreach (var preview in model.Accounts)
        {
            preview.ChooseOwner(AccountOwner.Me);
        }

        // The first file becomes unreadable after the preview, so only the import itself fails on it.
        File.Delete(bad);

        model.Import();

        Assert.Null(model.Error);
        Assert.Equal(2, model.ReportRows.Count);
        Assert.True(model.ReportRows[0].Stopped);
        Assert.Contains("NetWorth cannot do that.", model.ReportRows[0].BalanceText, StringComparison.Ordinal);
        Assert.Equal((5, 0), (model.ReportRows[1].New, model.ReportRows[1].Known));
        var account = Session.FindAccount("NL00TEST0000000001", "EUR")!;
        Assert.Equal(5, Session.ListTransactions(account.Id).Count);
    }

    [Fact]
    public void ImportButton_SaysHowManyTransactionsAndWaitsWithItsReason()
    {
        var model = NewModel();
        model.UseFiles([CopyOf("rabobank.csv")]);

        Assert.Equal(string.Format(model.Texts.ImportCount, "5"), model.ImportButtonText);
        Assert.False(model.CanImport);
        Assert.Equal(string.Format(model.Texts.ChooseOwnerFirst, "NL00 TEST 0000 0000 01"), model.ImportHint);

        model.Accounts[0].ChooseOwner(AccountOwner.Me);

        Assert.True(model.CanImport);
        Assert.Null(model.ImportHint);
    }

    [Fact]
    public void ImportButton_WithNoNewRows_SaysSoAndWaits()
    {
        var model = NewModel();
        var path = CopyOf("rabobank.csv");
        new BankImporter().ImportFile(Session, path, new Dictionary<AccountKey, NewAccountChoice>());

        model.UseFiles([path]);

        Assert.Equal((0, 5), (model.ReadyRows[0].New, model.ReadyRows[0].Known));
        Assert.False(model.CanImport);
        Assert.Equal(model.Texts.NothingNewToImport, model.ImportHint);
        Assert.Equal(model.Texts.ImportButton, model.ImportButtonText);
    }

    [Fact]
    public void LevelChoice_AtBalancesOnly_ShowsADashAndKeepsImportForTheBalances()
    {
        var model = NewModel();
        model.UseFiles([CopyOf("rabobank.csv")]);
        var preview = model.Accounts[0];
        preview.ChooseOwner(AccountOwner.Me);

        preview.LevelIndex = (int)AccountLevel.BalancesOnly;

        var row = Assert.Single(model.ReadyRows);
        Assert.True(row.NoPaymentsSaved);
        Assert.Equal("-", row.NewText);
        Assert.Equal("-", row.KnownText);
        Assert.Equal(0, model.TotalNew);
        // The import still saves the month balances, so Import stays on, without a count.
        Assert.True(model.CanImport);
        Assert.Equal(model.Texts.ImportButton, model.ImportButtonText);

        preview.LevelIndex = (int)AccountLevel.Everything;

        Assert.Equal("5", row.NewText);
        Assert.Equal(string.Format(model.Texts.ImportCount, "5"), model.ImportButtonText);
    }

    [Fact]
    public void UseFiles_WithAConflict_ShowsTheFileAsStopped()
    {
        var model = NewModel();
        var path = CopyOf("rabobank.csv");
        new BankImporter().ImportFile(Session, path, new Dictionary<AccountKey, NewAccountChoice>());
        // The same keys with other content: the file stops, as the import will do.
        var changed = _temp.PathTo("changed.csv");
        File.WriteAllText(changed, File.ReadAllText(path).Replace("+832,33", "+800,00", StringComparison.Ordinal));

        model.UseFiles([changed]);

        var row = Assert.Single(model.ReadyRows);
        Assert.True(row.Stopped);
        Assert.Equal("-", row.NewText);
        Assert.Contains("Same key, other content", row.BalanceText, StringComparison.Ordinal);

        model.Import();

        var report = Assert.Single(model.ReportRows);
        Assert.True(report.Stopped);
        var entry = Assert.Single(model.LookAtEntries);
        Assert.Equal(string.Format(model.Texts.FileNotImportedTitle, "changed.csv"), entry.Title);
        Assert.Empty(Session.ListTransactions(Session.FindAccount("NL00TEST0000000001", "EUR")!.Id).Skip(5));
    }

    [Fact]
    public void Import_ReportShowsTheOwnerTheDatesAndToLookAt()
    {
        var model = NewModel();
        model.UseFiles([CopyOf("rabobank.csv"), CopyOf("trade-republic.csv")]);
        foreach (var preview in model.Accounts)
        {
            preview.ChooseOwner(AccountOwner.Me);
        }

        model.Import();

        Assert.Equal(2, model.ReportRows.Count);
        Assert.All(model.ReportRows, row => Assert.Equal(model.Texts.OwnerMe, row.OwnerName));
        Assert.Equal(string.Format(model.Texts.ImportedCount, "10"), model.ReportTitle);
        Assert.True(model.HasImportedCheck);
        Assert.Contains("2 Jan", model.DataCovers, StringComparison.Ordinal);
        Assert.Contains("31 Jan", model.DataCovers, StringComparison.Ordinal);
        // The Trade Republic account: no balance in the file, and no IBAN yet, with a way to fill it in.
        var trade = model.ReportRows[1];
        Assert.Equal(model.Texts.NotInThisFile, trade.BalanceText);
        Assert.Contains(model.LookAtEntries, entry => entry.Title == model.Texts.NoBalanceEntryTitle);
        var iban = Assert.Single(model.LookAtEntries, entry => entry.ActionText == model.Texts.FillInIban);
        Assert.Equal(string.Format(model.Texts.NoIbanEntryTitle, trade.AccountName), iban.Title);
        Assert.NotNull(iban.AccountId);
    }

    [Fact]
    public void RefreshTexts_AfterALanguageSwitch_RebuildsEveryText()
    {
        var model = NewModel();
        model.UseFiles([CopyOf("rabobank.csv")]);
        var english = model.ReadyRows[0].BalanceText;

        _language = Language.Dutch;
        model.RefreshTexts();

        Assert.Equal("✓ Klopt, alle rijen", model.ReadyRows[0].BalanceText);
        Assert.NotEqual(english, model.ReadyRows[0].BalanceText);
        Assert.Equal("Nieuw: NL00 TEST 0000 0000 01", model.ReadyRows[0].AccountName);
        Assert.Equal("Eigenaar", model.Accounts[0].Texts.OwnerLabel);
    }

    [Fact]
    public void UseFiles_WithANameOnPaymentsToTheNewIban_FillsTheOwner()
    {
        var mine = Session.AddAccount(1);
        Session.AddAccount(2, AccountOwner.Partner);
        // A payment to the partner's account names her, so the name is known for her.
        Session.Pay(mine, new DateOnly(2026, 1, 5), -1_000, null, "Partner Voorbeeld", FakeData.Account(2));
        // A payment to the new account names her too.
        Session.Pay(mine, new DateOnly(2026, 1, 6), -1_000, null, "Partner Voorbeeld", FakeData.Account(9));
        var model = NewModel();
        var path = _temp.PathTo("rabobank-new.csv");
        File.WriteAllText(path, File.ReadAllText(TestFiles.PathOf("rabobank.csv")).Replace("NL00TEST0000000001", "NL00TEST0000000009", StringComparison.Ordinal));

        model.UseFiles([path]);

        var preview = Assert.Single(model.Accounts);
        Assert.True(preview.IsNew);
        Assert.True(preview.OwnerChosen);
        Assert.Equal(AccountOwner.Partner, preview.Owner);
        Assert.Equal(
            string.Format(model.Texts.OwnerProvenByPayments, "Partner Voorbeeld", model.Texts.OwnerPartner),
            preview.Note);
        Assert.False(preview.NoteIsWarning);
        Assert.True(model.CanImport);
    }

    [Fact]
    public void UseFiles_WithoutProof_ShowsTheNameFoundAndWaitsForAChoice()
    {
        var model = NewModel();
        var path = _temp.PathTo("rabobank-new.csv");
        File.WriteAllText(path, File.ReadAllText(TestFiles.PathOf("rabobank.csv")).Replace("NL00TEST0000000001", "NL00TEST0000000009", StringComparison.Ordinal));

        model.UseFiles([path]);

        var preview = Assert.Single(model.Accounts);
        Assert.False(preview.OwnerChosen);
        Assert.False(model.CanImport);
        Assert.Equal(string.Format(model.Texts.ChooseOwnerFirst, "NL00 TEST 0000 0000 09"), model.ImportHint);
    }
}
