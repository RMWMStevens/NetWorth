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
        var vault = new Vault(_temp.PathTo("data"), new FakeKeyProtector());
        vault.Create(RecoveryKey.Generate());
        _session = vault.OpenWithWindowsKey();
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

        // The error belongs to the account it was typed for.
        model.Selected = model.Accounts[0];
        Assert.Null(model.Error);
        model.LevelIndex = (int)AccountLevel.Everything;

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
        Assert.True(preview.AsksLevel);
        Assert.Equal(_texts.NewAccount, preview.NewAccountText);
        Assert.Contains("mine.csv", preview.Summary, StringComparison.Ordinal);

        model.Import();

        Assert.Contains(_texts.TradeRepublicBalanceNote, model.Report, StringComparison.Ordinal);
        Assert.Contains(_texts.TradeRepublicIbanNote, model.Report, StringComparison.Ordinal);
        model.UseFiles([path]);
        Assert.False(Assert.Single(model.Accounts).IsNew);
    }

    [Fact]
    public void Preview_TwoFilesOfOneNewOwner_AsksTheLevelOnce()
    {
        var model = new ImportViewModel(() => _session, () => _texts);
        model.UseFiles([File("2025.csv", Deposit(1, January)), File("2026.csv", Deposit(2, February))]);
        Assert.Equal([true, false], model.Accounts.Select(preview => preview.AsksLevel));

        model.Accounts[1].OwnerIndex = (int)AccountOwner.Partner;
        Assert.Equal([true, true], model.Accounts.Select(preview => preview.AsksLevel));

        model.Accounts[1].OwnerIndex = (int)AccountOwner.Me;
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
        model.Accounts[0].LevelIndex = (int)AccountLevel.BalancesOnly;
        System.IO.File.Delete(first);

        model.Import();

        var account = Assert.Single(_session.ListAccounts());
        Assert.Equal(AccountLevel.BalancesOnly, account.Level);
        Assert.Empty(_session.ListTransactions(account.Id));
    }

    [Fact]
    public void Preview_OfAnotherFile_StartsAtTheOwnerThereIsAndAsksALevelForANewOne()
    {
        Import(File("hers.csv", Deposit(1, January)), AccountOwner.Partner);
        var model = new ImportViewModel(() => _session, () => _texts);

        model.UseFiles([File("other.csv", Deposit(2, February))]);

        var preview = Assert.Single(model.Accounts);
        Assert.Equal(AccountOwner.Partner, preview.Owner);
        Assert.False(preview.AsksLevel);
        Assert.Equal(_texts.TradeRepublicWhose, preview.NewAccountText);
        preview.OwnerIndex = (int)AccountOwner.Me;
        Assert.True(preview.AsksLevel);

        model.Import();

        Assert.Equal([AccountOwner.Partner, AccountOwner.Me], _session.ListAccounts().Select(account => account.Owner));
    }
}
