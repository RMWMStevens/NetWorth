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
    public void DropWithoutFiles_AfterAPick_SaysSoAndLeavesThePickUntouched()
    {
        var model = NewModel();
        model.UseFiles([CopyOf("rabobank.csv")]);

        model.DropWithoutFiles();

        Assert.Equal(model.Texts.NoFilesDropped, model.Error);
        Assert.True(model.HasPreview);
        Assert.Single(model.Accounts);
        Assert.Single(model.ReadyRows);
    }

    [Fact]
    public void UseFiles_UnknownHeader_ShowsTheFileNameAndTheErrorAndNoRow()
    {
        var model = NewModel();

        model.UseFiles([UnknownFile()]);

        Assert.NotNull(model.Error);
        Assert.Contains("unknown.csv", model.Error, StringComparison.Ordinal);
        Assert.Contains(string.Format(model.Texts.MissingColumns, 6), model.Error, StringComparison.Ordinal);
        Assert.Equal("unknown.csv", model.ErrorAbout);
        Assert.Contains("IBAN/BBAN", model.ErrorMore, StringComparison.Ordinal);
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
        Assert.Equal(["rabobank.csv", "unknown.csv"], model.ReadyRows.Select(row => row.FileName).ToList());
        Assert.Equal(2, model.ReadyRows.Count);
        var refused = model.ReadyRows[1];
        Assert.Equal("unknown.csv", refused.FileName);
        Assert.Equal(model.Texts.NotImported, refused.AccountName);
        Assert.True(refused.Stopped);
        Assert.Equal("-", refused.BalanceText);
        var line = Assert.Single(model.RefusedLines);
        Assert.Equal("unknown.csv", line.FileName);
        Assert.Contains(string.Format(model.Texts.MissingColumns, 6), line.Text, StringComparison.Ordinal);
        Assert.Contains("IBAN/BBAN", line.More, StringComparison.Ordinal);

        model.Accounts[0].ChooseOwner(AccountOwner.Me);
        Assert.True(model.CanImport);
        model.Import();

        // The report keeps the refused file, after the imported one, and says what to do once, in "To look at".
        Assert.Equal(2, model.ReportRows.Count);
        Assert.Equal("unknown.csv", model.ReportRows[1].FileName);
        Assert.True(model.ReportRows[1].Stopped);
        Assert.Equal("-", model.ReportRows[1].BalanceText);
        var entry = Assert.Single(model.LookAtEntries);
        Assert.Equal(string.Format(model.Texts.FileNotReadTitle, "unknown.csv"), entry.Title);
        Assert.Contains(string.Format(model.Texts.MissingColumns, 6), entry.Detail, StringComparison.Ordinal);
        Assert.Equal("unknown.csv", entry.MoreAbout);
        Assert.Contains("IBAN/BBAN", entry.More, StringComparison.Ordinal);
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

        // The rows are read again, so the count cells show the count again.
        Assert.Equal("5", Assert.Single(model.ReadyRows).NewText);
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
    public void UseFiles_TwoRowsWithTheSameVolgnr_TheSecondCountsAsKnown()
    {
        var model = NewModel();
        // A hand-merged export can hold one Volgnr twice; the import reads its own earlier add, so
        // the second row is known, not new.
        var lines = File.ReadAllLines(TestFiles.PathOf("rabobank.csv")).ToList();
        lines.Add(lines[1]);
        var path = _temp.PathTo("duplicate.csv");
        File.WriteAllLines(path, lines);

        model.UseFiles([path]);

        var row = Assert.Single(model.ReadyRows);
        Assert.Equal((5, 1), (row.New, row.Known));

        model.Accounts[0].ChooseOwner(AccountOwner.Me);
        model.Import();

        var report = Assert.Single(model.ReportRows);
        Assert.Equal((row.New, row.Known), (report.New, report.Known));
        Assert.Equal(row.BalanceText, report.BalanceText);
    }

    [Fact]
    public void UseFiles_TwoRowsWithTheSameVolgnrAndOtherContent_StopsTheFile()
    {
        var model = NewModel();
        var lines = File.ReadAllLines(TestFiles.PathOf("rabobank.csv")).ToList();
        lines.Add(lines[1].Replace("\"+1000,00\",\"+1000,00\"", "\"+999,00\",\"+999,00\"", StringComparison.Ordinal));
        var path = _temp.PathTo("duplicate-changed.csv");
        File.WriteAllLines(path, lines);

        model.UseFiles([path]);

        // The second row has the key of the first with other content, so the whole file stops, as
        // the import will do.
        var row = Assert.Single(model.ReadyRows);
        Assert.True(row.Stopped);
        Assert.Contains("Same key, other content", row.BalanceText, StringComparison.Ordinal);

        model.Accounts[0].ChooseOwner(AccountOwner.Me);
        model.Import();

        Assert.True(Assert.Single(model.ReportRows).Stopped);
        Assert.Empty(Session.ListAccounts());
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
    public void RefreshTexts_AfterALanguageSwitch_ReReadsTheSameLinesAndEntries()
    {
        var model = NewModel();
        model.UseFiles([CopyOf("rabobank.csv"), UnknownFile()]);
        var line = Assert.Single(model.RefusedLines);
        var englishLine = line.Text;

        _language = Language.Dutch;
        model.RefreshTexts();

        // The refused line is the same object with the new words, so an open (i) on it stays open.
        Assert.Same(line, Assert.Single(model.RefusedLines));
        Assert.NotEqual(englishLine, line.Text);
        Assert.Contains("IBAN/BBAN", line.More, StringComparison.Ordinal);

        model.Accounts[0].ChooseOwner(AccountOwner.Me);
        model.Import();
        var entry = Assert.Single(model.LookAtEntries);
        var dutchTitle = entry.Title;

        _language = Language.English;
        model.RefreshTexts();

        // The look-at entry is the same object too.
        Assert.Same(entry, Assert.Single(model.LookAtEntries));
        Assert.NotEqual(dutchTitle, entry.Title);
        Assert.Equal(string.Format(model.Texts.FileNotReadTitle, "unknown.csv"), entry.Title);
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

    [Fact]
    public void Import_AgainAtTheLevelThatHidesTheTexts_UpdatesTheSavedCategory()
    {
        var model = NewModel();
        var path = CopyOf("rabobank-two-accounts.csv");
        model.UseFiles([path]);
        foreach (var preview in model.Accounts)
        {
            preview.ChooseOwner(AccountOwner.Me);
            preview.LevelIndex = (int)AccountLevel.AmountsAndCategories;
        }

        model.Import();

        var account = Session.FindAccount("NL00TEST0000000001", "EUR")!;
        var shop = Session.ListTransactions(account.Id).Single(row => row.AmountCents == -1000);
        Assert.NotEqual(Category.OwnTransfer, shop.SavedCategory);
        // The IBAN of the shop is typed in under Household, so its payments become own transfers.
        Session.AddOwnIban(new OwnIban("NL00TEST0000000005", ""));

        model.UseFiles([path]);

        // Every row is known, but the import recomputes the saved categories, so Import stays on.
        Assert.All(model.ReadyRows, row => Assert.Equal(0, row.New));
        Assert.True(model.CanImport);
        Assert.Equal(model.Texts.NothingNewToImport, model.ImportHint);

        model.Import();

        Assert.Equal(Category.OwnTransfer, Session.ListTransactions(account.Id).Single(row => row.Id == shop.Id).SavedCategory);
    }

    [Fact]
    public void UseFiles_TwoExportsOfOneNewAccount_TheSecondSeesTheFirst()
    {
        var model = NewModel();
        var lines = File.ReadAllLines(TestFiles.PathOf("rabobank.csv"));
        var year = _temp.PathTo("year.csv");
        File.WriteAllLines(year, [.. lines, MonthRow(lines, "6", "2026-02-02", "+100,00", "+925,75")]);
        var month = _temp.PathTo("month.csv");
        File.WriteAllLines(month, [lines[0], lines[1], lines[2]]);

        model.UseFiles([year, month]);

        // The month's rows are in the year's too, so the import adds them once.
        Assert.Equal((6, 0), (model.ReadyRows[0].New, model.ReadyRows[0].Known));
        Assert.Equal((0, 2), (model.ReadyRows[1].New, model.ReadyRows[1].Known));
        Assert.Equal(6, model.TotalNew);

        model.Accounts[0].ChooseOwner(AccountOwner.Me);
        model.Import();

        Assert.Equal((6, 0), (model.ReportRows[0].New, model.ReportRows[0].Known));
        Assert.Equal((0, 2), (model.ReportRows[1].New, model.ReportRows[1].Known));
    }

    [Fact]
    public void UseFiles_MonthsAfterASavedMonth_TheBalanceCheckSeesTheEarlierFile()
    {
        var model = NewModel();
        var lines = File.ReadAllLines(TestFiles.PathOf("rabobank.csv"));
        var january = CopyOf("rabobank.csv");
        new BankImporter().ImportFile(Session, january, new Dictionary<AccountKey, NewAccountChoice>());
        var february = _temp.PathTo("february.csv");
        File.WriteAllLines(february, [lines[0], MonthRow(lines, "6", "2026-02-02", "+100,00", "+925,75")]);
        var march = _temp.PathTo("march.csv");
        File.WriteAllLines(march, [lines[0], MonthRow(lines, "7", "2026-03-02", "+50,00", "+975,75")]);

        model.UseFiles([february, march]);

        // March continues the balance February brings, so there is no gap between them.
        Assert.Equal(model.Texts.AddsUpAllRows, model.ReadyRows[0].BalanceText);
        Assert.Equal(model.Texts.AddsUpAllRows, model.ReadyRows[1].BalanceText);

        model.Import();

        Assert.All(model.ReportRows, row => Assert.Equal(model.Texts.AddsUpAllRows, row.BalanceText));
        Assert.Empty(model.LookAtEntries);
    }

    [Fact]
    public void Import_FilesWithAMissingMonth_ReportTheGapOnce()
    {
        var model = NewModel();
        var lines = File.ReadAllLines(TestFiles.PathOf("rabobank.csv"));
        var january = CopyOf("rabobank.csv");
        var march = _temp.PathTo("march.csv");
        File.WriteAllLines(march, [lines[0], MonthRow(lines, "7", "2026-03-02", "+50,00", "+975,75")]);
        var april = _temp.PathTo("april.csv");
        File.WriteAllLines(april, [lines[0], MonthRow(lines, "8", "2026-04-02", "+25,00", "+1000,75")]);
        model.UseFiles([january, march, april]);
        model.Accounts[0].ChooseOwner(AccountOwner.Me);

        model.Import();

        // February is missing: March and April both leave the same gap, reported once.
        var entry = Assert.Single(model.LookAtEntries);
        Assert.Equal(string.Format(model.Texts.GapEntryTitle, "Rabobank ··0001", "2 Mar"), entry.Title);
    }

    [Fact]
    public void Import_AFileThatClosesTheGap_ReportsNoGap()
    {
        var model = NewModel();
        var lines = File.ReadAllLines(TestFiles.PathOf("rabobank.csv"));
        var january = CopyOf("rabobank.csv");
        var march = _temp.PathTo("march.csv");
        File.WriteAllLines(march, [lines[0], MonthRow(lines, "7", "2026-03-02", "+50,00", "+975,75")]);
        var february = _temp.PathTo("february.csv");
        File.WriteAllLines(february, [lines[0], MonthRow(lines, "6", "2026-02-02", "+100,00", "+925,75")]);
        model.UseFiles([january, march, february]);
        model.Accounts[0].ChooseOwner(AccountOwner.Me);

        model.Import();

        // February closes the gap March left, so the last word of the account has no gap.
        Assert.Empty(model.LookAtEntries);
    }

    [Fact]
    public void ImportButton_WithAKnownFileAndARefusedFile_WaitsWithTheReason()
    {
        var model = NewModel();
        var path = CopyOf("rabobank.csv");
        new BankImporter().ImportFile(Session, path, new Dictionary<AccountKey, NewAccountChoice>());

        model.UseFiles([path, UnknownFile()]);

        Assert.Equal((0, 5), (model.ReadyRows[0].New, model.ReadyRows[0].Known));
        Assert.True(model.ReadyRows[1].Stopped);
        // The refused file saves nothing either way, so it is not a reason to keep Import on.
        Assert.False(model.CanImport);
        Assert.Equal(model.Texts.NothingNewToImport, model.ImportHint);
        Assert.Equal(model.Texts.ImportButton, model.ImportButtonText);
    }

    // One row that continues the balance of the fixture's January, with its own Volgnr and month.
    private static string MonthRow(string[] lines, string volgnr, string date, string amount, string balance) =>
        lines[1].Replace("\"1\",\"2026-01-02\"", $"\"{volgnr}\",\"{date}\"", StringComparison.Ordinal)
            .Replace("\"+1000,00\",\"+1000,00\"", $"\"{amount}\",\"{balance}\"", StringComparison.Ordinal);
}
