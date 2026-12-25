using NetWorth.App;
using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.Tests;

/// <summary>
/// Importing Trade Republic files: whose account a file goes to, its balance as the sum of all rows,
/// the categories its row types settle, and the preview that asks whose it is.
/// </summary>
public sealed class TradeRepublicImportTests : IDisposable
{
    private static readonly DateOnly January = new(2026, 1, 10);
    private static readonly DateOnly February = new(2026, 2, 10);
    private static readonly Dictionary<AccountKey, NewAccountChoice> NoChoices = [];

    private readonly TempFolder _temp = new();
    private readonly Texts _texts = Texts.For(Language.English);
    private readonly VaultSession _session;

    public TradeRepublicImportTests()
    {
        _session = MemoryDatabase.Open();
    }

    public void Dispose()
    {
        _session.Dispose();
        _temp.Dispose();
    }

    private FileImportReport Import(string path, AccountOwner owner = AccountOwner.Me, AccountLevel level = AccountLevel.Everything) =>
        new BankImporter().ImportFile(_session, path, NoChoices, new NewAccountChoice(owner, level));

    private string File(string name, params string[] rows) => TradeRepublicFile.Write(_temp, name, rows);

    private static string Deposit(int id, DateOnly date, string amount = "100.00") =>
        TradeRepublicFile.Row(id, date, "TRANSFER_INBOUND", amount);

    [Fact]
    public void Import_TheFixtureTwice_AddsTheRowsOnceAndSumsTheBalance()
    {
        // The importer refuses a file inside a git folder, as the fixture is.
        var path = _temp.PathTo("trade-republic.csv");
        System.IO.File.Copy(TestFiles.PathOf("trade-republic.csv"), path);

        var first = Assert.Single(Import(path).Accounts);
        var second = Assert.Single(Import(path).Accounts);

        Assert.Equal((5, 0), (first.Imported, first.AlreadyThere));
        Assert.Equal((0, 5), (second.Imported, second.AlreadyThere));
        Assert.True(first.SumsAllRows);
        var account = Assert.Single(_session.ListAccounts());
        Assert.Equal((TradeRepublicCsvReader.AccountName, Bank.TradeRepublic), (account.Iban, account.Bank));
        Assert.Equal(23_294, _session.ListBalanceRows(account)[^1].BalanceAfterCents);
    }

    [Fact]
    public void Import_AnOlderRowInALaterFile_MovesTheBalancesAfterIt()
    {
        Import(File("february.csv", Deposit(2, February, "50.00")));
        Import(File("both.csv", Deposit(1, January), Deposit(2, February, "50.00")));

        var account = Assert.Single(_session.ListAccounts());
        Assert.Equal([10_000L, 15_000L], _session.ListBalanceRows(account).Select(row => row.BalanceAfterCents!.Value));
    }

    [Fact]
    public void Import_GoesToTheAccountThatHoldsARow_ElseToTheOneOfTheOwner()
    {
        Import(File("mine.csv", Deposit(1, January)));
        Import(File("hers.csv", Deposit(2, January)), AccountOwner.Partner);
        // Holds a row of the first account, so the picked owner does not move it.
        Import(File("mine-again.csv", Deposit(1, January), Deposit(3, February)), AccountOwner.Partner);
        // No row in common: the account of the picked owner.
        Import(File("hers-again.csv", Deposit(4, February)), AccountOwner.Partner);

        var accounts = _session.ListAccounts();
        Assert.Equal(
            [("Trade Republic", AccountOwner.Me), ("Trade Republic 2", AccountOwner.Partner)],
            accounts.Select(account => (account.Iban, account.Owner)));
        Assert.Equal(2, _session.ListTransactions(accounts[0].Id).Count);
        Assert.Equal(2, _session.ListTransactions(accounts[1].Id).Count);
    }

    [Fact]
    public void Import_AtAmountsAndCategories_KeepsTheFixedCategoryAlsoAtAWiderLevel()
    {
        var path = File("trade.csv", TradeRepublicFile.Row(1, January, "BUY", "-250.00", "TRADING"), Deposit(2, January));
        Import(path, level: AccountLevel.AmountsAndCategories);
        var account = Assert.Single(_session.ListAccounts());
        Assert.Equal(Category.OwnTransfer, _session.ListTransactions(account.Id).Single(row => row.AmountCents < 0).SavedCategory);

        _session.UpdateAccount(new Account { Id = account.Id, Iban = account.Iban, Currency = account.Currency, Owner = account.Owner, Level = AccountLevel.Everything, Bank = account.Bank });
        Import(path);

        var payments = _session.ListTransactions(account.Id);
        Assert.Equal(Category.OwnTransfer, payments.Single(row => row.AmountCents < 0).SavedCategory);
        Assert.Null(payments.Single(row => row.AmountCents > 0).SavedCategory);
    }

    [Fact]
    public void Import_AtBalancesOnly_SavesTheSummedBalancePerMonthAndNoPayment()
    {
        Import(File("balances.csv", Deposit(1, January), Deposit(2, February, "-30.00")), level: AccountLevel.BalancesOnly);

        var account = Assert.Single(_session.ListAccounts());
        Assert.Empty(_session.ListTransactions(account.Id));
        Assert.Equal([10_000L, 7_000L], _session.ListMonthlyBalances(account.Id).Select(month => month.BalanceCents));
    }

    [Fact]
    public void Save_ATypedTransferIban_IsOneOfTheHouseholdsAccounts()
    {
        Import(File("mine.csv", Deposit(1, January)));
        var model = new HouseholdViewModel(() => _session, () => _texts);
        model.Refresh();
        Assert.True(model.AsksTransferIban);

        model.LevelIndex = (int)AccountLevel.BalancesOnly;
        model.TransferIban = "not an iban";
        model.Save();
        Assert.Equal(_texts.NotAnIban, model.Error);
        Assert.Equal(_texts.LevelStricterNote, model.Note);
        Assert.Null(Assert.Single(_session.ListAccounts()).TransferIban);

        // Picking an account drops the error of the last save.
        model.Selected = model.Accounts[0];
        Assert.Null(model.Error);

        model.TransferIban = "nl00 test 0000 0000 07";
        model.Save();

        Assert.Null(model.Error);
        Assert.Equal("NL00TEST0000000007", Assert.Single(_session.ListAccounts()).TransferIban);
        Assert.Contains("NL00TEST0000000007", CategorizationInputs.Of(_session).IbanKeys);
    }

    [Fact]
    public void Preview_AsksWhoseAFileIs_UntilAnAccountHoldsItsRows()
    {
        var model = new ImportViewModel(() => _session, () => _texts);
        var path = File("mine.csv", Deposit(1, January));
        model.UseFiles([path]);
        var preview = Assert.Single(model.Accounts);
        Assert.True(preview.IsNew);
        // The file proves nothing, so nothing is filled in and Import waits.
        Assert.False(preview.OwnerChosen);
        Assert.False(preview.AsksLevel);
        Assert.False(model.CanImport);
        Assert.Equal("mine.csv, Trade Republic", preview.BlockTitle);

        preview.ChooseOwner(AccountOwner.Me);
        Assert.True(preview.AsksLevel);
        Assert.True(model.CanImport);

        model.Import();

        Assert.Contains(model.LookAtEntries, entry => entry.Title == _texts.NoBalanceEntryTitle);
        Assert.Contains(model.LookAtEntries, entry => entry.ActionText == _texts.FillInIban);
        model.UseFiles([path]);
        Assert.False(Assert.Single(model.Accounts).IsNew);
    }

    [Fact]
    public void Preview_TwoFilesOfOneNewOwner_AsksTheLevelOnce()
    {
        var model = new ImportViewModel(() => _session, () => _texts);
        model.UseFiles([File("2025.csv", Deposit(1, January)), File("2026.csv", Deposit(2, February))]);
        Assert.Equal([false, false], model.Accounts.Select(preview => preview.AsksLevel).ToList());

        model.Accounts[1].ChooseOwner(AccountOwner.Partner);
        Assert.Equal([false, true], model.Accounts.Select(preview => preview.AsksLevel).ToList());

        model.Accounts[1].ChooseOwner(AccountOwner.Me);
        model.Accounts[0].ChooseOwner(AccountOwner.Me);
        // The first file of the owner asks the level; the second keeps it.
        Assert.Equal([true, false], model.Accounts.Select(preview => preview.AsksLevel).ToList());
        model.Accounts[0].LevelIndex = (int)AccountLevel.BalancesOnly;
        model.Import();

        var account = Assert.Single(_session.ListAccounts());
        Assert.Equal(AccountLevel.BalancesOnly, account.Level);
        Assert.Empty(_session.ListTransactions(account.Id));
    }

    [Fact]
    public void Import_TheFileThatAskedTheLevelIsGone_KeepsThatLevelForTheNextOne()
    {
        var model = new ImportViewModel(() => _session, () => _texts);
        var first = File("2025.csv", Deposit(1, January));
        model.UseFiles([first, File("2026.csv", Deposit(2, February))]);
        model.Accounts[0].ChooseOwner(AccountOwner.Me);
        model.Accounts[1].ChooseOwner(AccountOwner.Me);
        model.Accounts[0].LevelIndex = (int)AccountLevel.BalancesOnly;
        System.IO.File.Delete(first);

        model.Import();

        var account = Assert.Single(_session.ListAccounts());
        Assert.Equal(AccountLevel.BalancesOnly, account.Level);
        Assert.Empty(_session.ListTransactions(account.Id));
    }

    [Fact]
    public void Preview_OfAnotherFile_AsksTheOwnerAndSaysWhenItJoinsThatOwnersAccount()
    {
        Import(File("hers.csv", Deposit(1, January)), AccountOwner.Partner);
        var model = new ImportViewModel(() => _session, () => _texts);

        model.UseFiles([File("other.csv", Deposit(2, February))]);

        var preview = Assert.Single(model.Accounts);
        // Without proof nothing is filled in, also not the owner there is.
        Assert.False(preview.OwnerChosen);
        Assert.False(model.CanImport);
        Assert.Equal("other.csv, Trade Republic", preview.BlockTitle);

        // Choosing the person who has an account says the file joins it and asks no level.
        preview.ChooseOwner(AccountOwner.Partner);
        Assert.False(preview.AsksLevel);
        Assert.Equal(string.Format(_texts.OwnerAddedToAccount, _texts.OwnerPartner), preview.Note);

        // Choosing the other person asks a level for the new account.
        preview.ChooseOwner(AccountOwner.Me);
        Assert.True(preview.AsksLevel);
        Assert.Null(preview.Note);

        model.Import();

        Assert.Equal([AccountOwner.Partner, AccountOwner.Me], _session.ListAccounts().Select(account => account.Owner));
    }

    [Fact]
    public void UseFiles_TwoFilesOfTwoPeople_InOnePick_EndInTwoAccounts()
    {
        var model = new ImportViewModel(() => _session, () => _texts);
        // The names a browser gives two downloads; the content decides, not the name.
        var mine = File("Transaction export.csv", Deposit(1, January));
        var hers = File("Transaction export(1).csv", Deposit(2, January));

        model.UseFiles([mine, hers]);

        Assert.Equal(2, model.Accounts.Count);
        Assert.All(model.Accounts, preview => Assert.False(preview.OwnerChosen));
        Assert.False(model.CanImport);

        model.Accounts[0].ChooseOwner(AccountOwner.Me);
        model.Accounts[1].ChooseOwner(AccountOwner.Partner);
        model.Import();

        Assert.Equal(
            [("Trade Republic", AccountOwner.Me), ("Trade Republic 2", AccountOwner.Partner)],
            _session.ListAccounts().Select(account => (account.Iban, account.Owner)).ToList());
        // The report names the owner of each account.
        Assert.Contains(model.ReportRows, row => row.AccountName == "Trade Republic" && row.OwnerName == _texts.OwnerMe);
        Assert.Contains(model.ReportRows, row => row.AccountName == "Trade Republic 2" && row.OwnerName == _texts.OwnerPartner);
    }

    [Fact]
    public void Import_TwoFilesOfTwoPeople_AfterEachOther_EndInTwoAccounts()
    {
        var model = new ImportViewModel(() => _session, () => _texts);
        model.UseFiles([File("Transaction export.csv", Deposit(1, January))]);
        model.Accounts[0].ChooseOwner(AccountOwner.Me);
        model.Import();

        model.UseFiles([File("Transaction export(1).csv", Deposit(2, January))]);
        var preview = Assert.Single(model.Accounts);
        Assert.True(preview.IsNew);
        Assert.False(preview.OwnerChosen);
        preview.ChooseOwner(AccountOwner.Partner);
        model.Import();

        Assert.Equal(
            [("Trade Republic", AccountOwner.Me), ("Trade Republic 2", AccountOwner.Partner)],
            _session.ListAccounts().Select(account => (account.Iban, account.Owner)).ToList());
    }

    [Fact]
    public void UseFiles_WithAnIbanOfOnePerson_FillsTheOwnerWithTheReason()
    {
        _session.AddAccount(1);
        var model = new ImportViewModel(() => _session, () => _texts);
        var path = File("mine.csv", TradeRepublicFile.Row(1, January, "TRANSFER_INBOUND", "100.00", counterpartyIban: FakeData.Account(1)));

        model.UseFiles([path]);

        var preview = Assert.Single(model.Accounts);
        Assert.True(preview.OwnerChosen);
        Assert.Equal(AccountOwner.Me, preview.Owner);
        Assert.Equal(
            string.Format(_texts.OwnerProvenByIban, "NL00 TEST 0000 0000 01", _texts.OwnerMe),
            preview.Note);
        Assert.True(model.CanImport);
    }

    [Fact]
    public void UseFiles_WithANameKnownForOnePerson_FillsTheOwner()
    {
        // A payment to the partner's account names her, so the name is known for her.
        var mine = _session.AddAccount(1);
        _session.AddAccount(2, AccountOwner.Partner);
        _session.Pay(mine, new DateOnly(2026, 1, 5), -1_000, null, "S. Voorbeeld", FakeData.Account(2));
        var model = new ImportViewModel(() => _session, () => _texts);

        model.UseFiles([File("other.csv",
            TradeRepublicFile.Row(2, February, "TRANSFER_INBOUND", "50.00", counterpartyName: "S. Voorbeeld"),
            TradeRepublicFile.Row(3, February, "TRANSFER_INBOUND", "25.00", counterpartyName: "S. voorbeeld"))]);

        var preview = Assert.Single(model.Accounts);
        Assert.True(preview.OwnerChosen);
        Assert.Equal(AccountOwner.Partner, preview.Owner);
        Assert.Equal(string.Format(_texts.OwnerProvenByName, "S. Voorbeeld", _texts.OwnerPartner), preview.Note);
    }

    [Fact]
    public void UseFiles_WithAnIbanOfAJointAccount_ProvesNothing()
    {
        _session.AddAccount(1, AccountOwner.Both);
        var model = new ImportViewModel(() => _session, () => _texts);

        model.UseFiles([File("joint.csv", TradeRepublicFile.Row(1, January, "TRANSFER_INBOUND", "100.00", counterpartyIban: FakeData.Account(1)))]);

        var preview = Assert.Single(model.Accounts);
        Assert.False(preview.OwnerChosen);
        Assert.False(model.CanImport);
    }

    [Fact]
    public void UseFiles_TwoFilesThatShareAPayment_AskTheOwnerOnce()
    {
        var model = new ImportViewModel(() => _session, () => _texts);
        // Two exports of one account: the second holds the same transaction id.
        model.UseFiles([
            File("Transaction export.csv", Deposit(1, January)),
            File("Transaction export(1).csv", Deposit(1, January), Deposit(2, February))]);

        Assert.Equal(2, model.Accounts.Count);
        model.Accounts[0].ChooseOwner(AccountOwner.Me);

        Assert.All(model.Accounts, preview => Assert.True(preview.OwnerChosen));
        Assert.True(model.CanImport);

        model.Import();

        var account = Assert.Single(_session.ListAccounts());
        Assert.Equal(2, _session.ListTransactions(account.Id).Count);
    }

    [Fact]
    public void UseFiles_AFundBoughtInBothFiles_ProvesNothing()
    {
        static string Buy(int id) =>
            TradeRepublicFile.Row(id, January, "BUY", "-50.00", category: "TRADING", name: "Fonds Voorbeeld");
        Import(File("mine.csv", Buy(1)));
        var model = new ImportViewModel(() => _session, () => _texts);

        model.UseFiles([File("hers.csv", Buy(2), Buy(3))]);

        var preview = Assert.Single(model.Accounts);
        Assert.False(preview.OwnerChosen);
        Assert.False(model.CanImport);
        Assert.Null(preview.Note);
    }

    [Fact]
    public void UseFiles_WithoutProof_ShowsTheNameFoundAndWaitsForAChoice()
    {
        var model = new ImportViewModel(() => _session, () => _texts);

        model.UseFiles([File("other.csv",
            TradeRepublicFile.Row(1, January, "TRANSFER_INBOUND", "50.00", counterpartyName: "Onbekend Voorbeeld"))]);

        var preview = Assert.Single(model.Accounts);
        Assert.False(preview.OwnerChosen);
        Assert.False(model.CanImport);
        Assert.Equal(string.Format(_texts.OwnerUnknownNameFound, "Onbekend Voorbeeld"), preview.Note);
    }

    [Fact]
    public void UseFiles_AnAccountNamedInTheSamePick_IsProvenByThePaymentsToIt()
    {
        // The name is known for the partner from a payment to their stored account.
        var mine = _session.AddAccount(1);
        _session.AddAccount(2, AccountOwner.Partner);
        _session.Pay(mine, new DateOnly(2026, 1, 5), -1_000, null, "S. Voorbeeld", FakeData.Account(2));
        var model = new ImportViewModel(() => _session, () => _texts);

        // The fixture's second account is new here, and the first one pays to it in the same pick.
        var path = _temp.PathTo("new-account.csv");
        var lines = System.IO.File.ReadAllLines(TestFiles.PathOf("rabobank-two-accounts.csv"));
        var newIban = FakeData.Account(7);
        System.IO.File.WriteAllLines(path, lines.Select(line => line
            .Replace(FakeData.Account(2), newIban, StringComparison.Ordinal)
            .Replace(FakeData.Account(4), newIban, StringComparison.Ordinal)
            .Replace("Vriend Voorbeeld", "S. Voorbeeld", StringComparison.Ordinal)));
        model.UseFiles([path]);

        var preview = model.Accounts.Single(account => account.Account.Iban == newIban);
        Assert.Equal(AccountOwner.Partner, preview.Owner);
        Assert.Equal(string.Format(_texts.OwnerProvenByPayments, "S. Voorbeeld", _texts.OwnerPartner), preview.Note);
    }

    [Fact]
    public void UseFiles_TwoFilesThatShareAPayment_TheProofWithAnIbanFillsBoth()
    {
        _session.AddAccount(1);
        var model = new ImportViewModel(() => _session, () => _texts);

        model.UseFiles([
            File("Transaction export.csv", Deposit(1, January)),
            File("Transaction export(1).csv",
                Deposit(1, January),
                TradeRepublicFile.Row(2, February, "TRANSFER_INBOUND", "100.00", counterpartyIban: FakeData.Account(1)))]);

        var reason = string.Format(_texts.OwnerProvenByIban, "NL00 TEST 0000 0000 01", _texts.OwnerMe);
        Assert.All(model.Accounts, preview =>
        {
            Assert.Equal(AccountOwner.Me, preview.Owner);
            Assert.Equal(reason, preview.Note);
        });
    }

    [Fact]
    public void Import_AFileWithAKnownAccountAndANewOne_SavesTheChosenOwnerOfTheNewOne()
    {
        Import(File("first.csv", Deposit(1, January)));
        var model = new ImportViewModel(() => _session, () => _texts);
        model.UseFiles([File("both.csv",
            Deposit(1, January),
            TradeRepublicFile.Row(2, February, "TRANSFER_INBOUND", "10.00", currency: "USD"))]);

        model.Accounts.Single(preview => preview.IsNew).ChooseOwner(AccountOwner.Partner);
        model.Import();

        Assert.Equal(
            [("EUR", AccountOwner.Me), ("USD", AccountOwner.Partner)],
            _session.ListAccounts().Select(account => (account.Currency, account.Owner)).Order().ToList());
    }

    [Fact]
    public void Preview_OfTheSecondOwnersFileAgain_ReadsHerOwnAccount()
    {
        Import(File("mine.csv", Deposit(1, January)));
        Import(File("hers.csv", Deposit(2, January)), AccountOwner.Partner);
        // The first account saves no payments; hers does, so the level tells the accounts apart.
        var mine = _session.ListAccounts().First(account => account.Owner == AccountOwner.Me);
        _session.UpdateAccount(new Account { Id = mine.Id, Iban = mine.Iban, Currency = mine.Currency, Owner = mine.Owner, Level = AccountLevel.BalancesOnly, Bank = mine.Bank });
        var model = new ImportViewModel(() => _session, () => _texts);

        model.UseFiles([File("hers-again.csv", Deposit(2, January), Deposit(3, February))]);

        // Her file holds one of her rows, so it reads her account, not the first one named alike.
        var row = Assert.Single(model.ReadyRows);
        Assert.Equal("Trade Republic 2", row.AccountName);
        Assert.Equal((1, 1), (row.New, row.Known));
        Assert.False(row.NoPaymentsSaved);
    }

    [Fact]
    public void Preview_JoiningAnOwnersAccount_UsesThatAccountsNameAndLevel()
    {
        Import(File("hers.csv", Deposit(1, January)), AccountOwner.Partner, AccountLevel.BalancesOnly);
        var model = new ImportViewModel(() => _session, () => _texts);
        model.UseFiles([File("other.csv", Deposit(2, February))]);
        var preview = Assert.Single(model.Accounts);
        Assert.True(preview.IsNew);

        preview.ChooseOwner(AccountOwner.Partner);

        // Her account saves no payments, so the row shows its name and level, not a new account.
        var row = Assert.Single(model.ReadyRows);
        Assert.Equal("Trade Republic", row.AccountName);
        Assert.True(row.NoPaymentsSaved);
        Assert.Equal("-", row.NewText);
        Assert.True(model.CanImport);

        preview.ChooseOwner(AccountOwner.Me);

        // The other owner has no account, so the file makes a new one at its own level.
        row = Assert.Single(model.ReadyRows);
        Assert.Equal(string.Format(_texts.NewAccountName, "Trade Republic"), row.AccountName);
        Assert.False(row.NoPaymentsSaved);
        Assert.Equal(1, row.New);
    }

    [Fact]
    public void Preview_AtAmountsAndCategories_WithOnlyFixedCategoryRows_KeepsImportOff()
    {
        // A BUY settles its category by type, so the import recomputes nothing on a re-import.
        var path = File("trade.csv", TradeRepublicFile.Row(1, January, "BUY", "-250.00", "TRADING"));
        Import(path, level: AccountLevel.AmountsAndCategories);
        var model = new ImportViewModel(() => _session, () => _texts);

        model.UseFiles([path]);

        var row = Assert.Single(model.ReadyRows);
        Assert.Equal((0, 1), (row.New, row.Known));
        Assert.False(model.CanImport);
        Assert.Equal(_texts.NothingNewToImport, model.ImportHint);
    }

    [Fact]
    public void Preview_AtAmountsAndCategories_WithARowWithoutFixedCategory_KeepsImportOn()
    {
        // A transfer goes through the rules, so a re-import recomputes its saved category.
        var path = File("trade.csv", Deposit(1, January));
        Import(path, level: AccountLevel.AmountsAndCategories);
        var model = new ImportViewModel(() => _session, () => _texts);

        model.UseFiles([path]);

        var row = Assert.Single(model.ReadyRows);
        Assert.Equal((0, 1), (row.New, row.Known));
        Assert.True(model.CanImport);
        Assert.Equal(_texts.NothingNewToImport, model.ImportHint);
    }
}
