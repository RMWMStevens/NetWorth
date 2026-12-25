using NetWorth.App;
using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.Tests;

/// <summary>
/// Money between own accounts: the IBANs typed under Household, the choice Own transfer on the
/// Transactions screen, and a new import at the level that hides the texts.
/// </summary>
public sealed class OwnTransfersTests : IDisposable
{
    // The account the shop payments of the test export go to.
    private const string Listed = "NL00TEST0000000005";

    private readonly TempFolder _temp = new();
    private readonly FakeKeyProtector _protector = new();
    private readonly Texts _texts = Texts.For(Language.English);
    private VaultSession? _session;

    public void Dispose()
    {
        _session?.Dispose();
        _temp.Dispose();
    }

    private VaultSession Session
    {
        get
        {
            if (_session is null)
            {
                var vault = new Vault(_temp.PathTo("data"), _protector);
                vault.Create(RecoveryKey.Generate());
                _session = vault.OpenWithWindowsKey();
            }

            return _session;
        }
    }

    private string Import(AccountLevel level = AccountLevel.Everything)
    {
        var path = _temp.PathTo("rabobank-two-accounts.csv");
        if (!File.Exists(path))
        {
            File.Copy(TestFiles.PathOf("rabobank-two-accounts.csv"), path);
        }

        var choices = new Dictionary<AccountKey, NewAccountChoice>
        {
            [new AccountKey("NL00TEST0000000001", "EUR")] = new(AccountOwner.Me, level),
            [new AccountKey("NL00TEST0000000002", "EUR")] = new(AccountOwner.Me, level),
        };
        new BankImporter().ImportFile(Session, path, choices);
        return path;
    }

    private HouseholdViewModel Household()
    {
        var model = new HouseholdViewModel(() => Session, () => _texts);
        model.Refresh();
        return model;
    }

    private static void Add(HouseholdViewModel model, string iban, string name = "")
    {
        model.NewIban = iban;
        model.NewIbanName = name;
        model.AddOwnIban();
    }

    private TransactionsViewModel Transactions()
    {
        var filters = new FiltersViewModel(() => Session, () => _texts);
        var model = new TransactionsViewModel(() => Session, () => _texts, filters, new FixedClock(2026, 3, 15));
        filters.Refresh();
        model.Refresh();
        return model;
    }

    // What Overview and Spending count in January 2026, over both accounts.
    private (long Income, long Spending) January()
    {
        var filters = new FiltersViewModel(() => Session, () => _texts);
        filters.Refresh();
        var flows = SpendingPanels.Read(Session, filters).Flows;
        return (flows.Income("2026-01"), flows.TotalSpending("2026-01"));
    }

    private static TransactionRow ShopRow(TransactionsViewModel model) =>
        model.Rows.First(row => row.Payee == "Winkel Voorbeeld" && row.Account == "NL00TEST0000000001");

    private int PickerIndex(TransactionsViewModel model) => model.PickerNames.ToList().IndexOf(_texts.CategoryOwnTransfer);

    [Fact]
    public void AddOwnIban_WithSpacesAndSmallLetters_SavesItsKeyAndName()
    {
        var model = Household();

        // With a non-breaking space, as text copied from a web page can hold.
        Add(model, $" nl00 test{(char)0xA0}0000 0000 05 ", " Spaarrekening ");

        Assert.Null(model.OwnError);
        Assert.Equal([new OwnIban(Listed, "Spaarrekening")], Session.ListOwnIbans());
        Assert.Equal("", model.NewIban);
        Assert.Equal("", model.NewIbanName);
    }

    [Theory]
    [InlineData("")]
    [InlineData("spaarrekening")]
    [InlineData("NL00TEST")]
    public void AddOwnIban_WithTextThatIsNoIban_IsRefused(string typed)
    {
        var model = Household();

        Add(model, typed);

        Assert.Equal(_texts.NotAnIban, model.OwnError);
        Assert.Empty(Session.ListOwnIbans());
    }

    [Theory]
    [InlineData("NL00TEST0000000001")] // an account from a file
    [InlineData("NL00 TEST 0000 0000 09")] // the typed Trade Republic IBAN
    [InlineData("nl00test0000000005")] // already listed
    public void AddOwnIban_WithAnIbanTheHouseholdHas_IsRefused(string typed)
    {
        Import();
        Session.AddAccount(new Account { Iban = "Trade Republic", Currency = "EUR", Bank = Bank.TradeRepublic });
        var broker = Session.FindAccount("Trade Republic", "EUR")!;
        Session.UpdateAccount(new Account { Id = broker.Id, Iban = broker.Iban, Currency = "EUR", Bank = Bank.TradeRepublic, TransferIban = "NL00TEST0000000009" });
        Session.AddOwnIban(new OwnIban(Listed, ""));
        var model = Household();

        Add(model, typed);

        Assert.Equal(_texts.IbanAlreadyOwn, model.OwnError);
        Assert.Single(Session.ListOwnIbans());
    }

    [Fact]
    public void RemoveOwnIban_AfterAListedIban_BringsTheEarlierCategoryBack()
    {
        Import();
        var before = January();
        var model = Household();

        Add(model, Listed);

        var row = ShopRow(Transactions());
        Assert.Equal(_texts.CategoryOwnTransfer, row.Category);
        Assert.Equal(_texts.CategoryOwnTransfer, row.Why);
        // Without the shop payments of 10 and 25 euro.
        Assert.Equal((before.Income, before.Spending - 3500), January());

        model.SelectedOwnIban = model.OwnIbans.Single();
        model.RemoveOwnIban();

        Assert.Empty(model.OwnIbans);
        Assert.Null(ShopRow(Transactions()).CurrentCategory);
        Assert.Equal(before, January());
    }

    [Fact]
    public void Refresh_WithListedIbans_ShowsThePaymentsPerIban()
    {
        Import();
        var model = Household();

        Add(model, Listed, "Spaarrekening");
        Add(model, "NL00TEST0000000099");

        Assert.Equal(["0, check the IBAN", "2"], model.OwnIbans.Select(row => row.Payments));
        Assert.Equal("Spaarrekening, NL00TEST0000000005, Whose: Not said, Payments: 2", model.OwnIbans[1].AutomationName);
    }

    [Fact]
    public void OwnIban_Whose_IsSavedWhenAddedAndWhenPickedLater()
    {
        var model = Household();
        model.NewOwnerIndex = 2;
        Add(model, Listed, "Spaarrekening");

        var row = Assert.Single(model.OwnIbans);
        Assert.Equal("Partner", row.Owner);
        Assert.Equal(AccountOwner.Partner, Assert.Single(Session.ListOwnIbans()).Owner);
        Assert.Equal(0, model.NewOwnerIndex);

        model.SelectedOwnIban = row;
        model.SelectedOwnOwnerIndex = 1;

        Assert.Equal(AccountOwner.Me, Assert.Single(Session.ListOwnIbans()).Owner);
        Assert.Equal("Me", model.SelectedOwnIban?.Owner);

        model.SelectedOwnOwnerIndex = 0;

        Assert.Null(Assert.Single(Session.ListOwnIbans()).Owner);
    }

    [Fact]
    public void Save_AtTheLevelThatHidesTheTexts_ShowsTheOldPaymentsNote()
    {
        Import();
        var model = Household();
        Assert.False(model.ShowOldPaymentsNote);

        model.LevelIndex = (int)AccountLevel.AmountsAndCategories;
        model.Save();

        Assert.True(model.ShowOldPaymentsNote);
    }

    [Fact]
    public void ApplyOnlyThisOne_WithOwnTransfer_CanBeCorrectedAgain()
    {
        Import();
        var before = January();
        var model = Transactions();
        model.Selected = ShopRow(model);
        model.CategoryIndex = PickerIndex(model);
        Assert.True(model.ShowOwnTransferPickNote);

        model.ApplyOnlyThisOne();

        Assert.Equal(_texts.CategoryOwnTransfer, ShopRow(model).Category);
        Assert.Equal((before.Income, before.Spending - 1000), January());
        // Marked by hand, not detected: the panel stays open for another choice.
        Assert.False(model.ShowOwnTransferNote);
        Assert.True(model.CanOnlyThisOne);
        Assert.True(model.CanAlways);
    }

    [Fact]
    public void ApplyAlways_WithOwnTransfer_ShowsTheCountFirstAndMakesARule()
    {
        Import();
        var before = January();
        var model = Transactions();
        model.Selected = ShopRow(model);
        model.CategoryIndex = PickerIndex(model);
        Assert.Equal(string.Format(_texts.PaymentsChange, 2), model.PreviewText);

        model.ApplyAlways();

        Assert.Equal((before.Income, before.Spending - 3500), January());
    }

    [Fact]
    public void Selected_OnASavedOwnTransfer_CanBeCorrected()
    {
        Session.AddOwnIban(new OwnIban(Listed, ""));
        Import(AccountLevel.AmountsAndCategories);
        var model = Transactions();
        var row = model.Rows.First(item => item.CurrentCategory == Category.OwnTransfer);

        model.Selected = row;

        Assert.False(model.ShowOwnTransferNote);
        Assert.True(model.CanOnlyThisOne);
    }

    [Fact]
    public void Apply_OnAnOwnTransferFoundByIban_SavesNothing()
    {
        Import();
        Session.AddOwnIban(new OwnIban(Listed, ""));
        var model = Transactions();
        model.Selected = ShopRow(model);
        model.CategoryIndex = model.PickerNames.ToList().IndexOf(_texts.CategoryGroceries);

        model.ApplyOnlyThisOne();
        model.ApplyAlways();

        Assert.True(model.ShowOwnTransferNote);
        Assert.False(model.CanOnlyThisOne);
        Assert.False(model.CanAlways);
        Assert.Empty(Session.ListRules());
        var account = Session.FindAccount("NL00TEST0000000001", "EUR")!;
        Assert.All(Session.ListTransactions(account.Id), transaction => Assert.Null(transaction.ManualCategory));
    }

    [Fact]
    public void ImportFile_AgainAtTheLevelThatHidesTheTexts_UpdatesTheSavedCategory()
    {
        var path = Import(AccountLevel.AmountsAndCategories);
        var id = Session.FindAccount("NL00TEST0000000001", "EUR")!.Id;
        var rows = Session.ListTransactions(id);
        var shop = rows.Single(row => row.AmountCents == -1000);
        var friend = rows.Single(row => row.AmountCents == 5000);
        var salary = rows.Single(row => row.AmountCents == 10000);
        // A saved category nothing is computed for stays, and so does a choice made by hand.
        Session.SetSavedCategory(friend.Id, Category.Gifts);
        Session.SetManualCategory(salary.Id, Category.Income);
        Session.AddOwnIban(new OwnIban(Listed, ""));
        Session.AddOwnIban(new OwnIban("NL00TEST0000000003", ""));

        var report = new BankImporter().ImportFile(Session, path, new Dictionary<AccountKey, NewAccountChoice>());

        Assert.False(report.Stopped);
        rows = Session.ListTransactions(id);
        Assert.Equal(Category.OwnTransfer, rows.Single(row => row.Id == shop.Id).SavedCategory);
        Assert.Equal(Category.Gifts, rows.Single(row => row.Id == friend.Id).SavedCategory);
        Assert.Equal(Category.Income, rows.Single(row => row.Id == salary.Id).ManualCategory);
        Assert.All(rows, row => Assert.Null(row.CounterpartyIban));
    }

    [Fact]
    public void OpenWithWindowsKey_DatabaseOfTheVersionBefore_HasAnEmptyListAndItsData()
    {
        var path = Import();
        using (var command = Session.Connection.CreateCommand())
        {
            // A database of the version before: no table for the IBANs, no payee name column, and
            // ten scripts run.
            command.CommandText = "ALTER TABLE CategoryRules DROP COLUMN PayeeName; DROP TABLE OwnIbans; PRAGMA user_version = 10";
            command.ExecuteNonQuery();
        }

        _session!.Dispose();
        _session = new Vault(_temp.PathTo("data"), _protector).OpenWithWindowsKey();

        Assert.Empty(Session.ListOwnIbans());
        Assert.Equal(2, Session.ListAccounts().Count);
        var report = new BankImporter().ImportFile(Session, path, new Dictionary<AccountKey, NewAccountChoice>());
        Assert.Equal(5, report.Accounts.Sum(account => account.AlreadyThere));
    }

    [Theory]
    [InlineData("Accounts")]
    [InlineData("OwnIbans")]
    public void Refresh_WithADamagedDataPage_ShowsTheError(string table)
    {
        Import();
        Session.AddOwnIban(new OwnIban(Listed, ""));
        var vault = new Vault(_temp.PathTo("data"), _protector);
        _session = DamagedDatabase.ReopenWithTableDamaged(vault, Session, _temp.PathTo("data/networth.db"), table);

        var model = Household();

        if (table == "Accounts")
        {
            Assert.NotNull(model.Error);
            Assert.Empty(model.Accounts);
        }
        else
        {
            Assert.NotNull(model.OwnError);
            Assert.Empty(model.OwnIbans);
            Assert.Equal(2, model.Accounts.Count);
        }
    }

    [Fact]
    public void RefreshTexts_AfterARefusedIban_SaysItInTheNewLanguage()
    {
        var language = Language.English;
        var model = new HouseholdViewModel(() => Session, () => Texts.For(language));
        model.Refresh();
        Add(model, "spaarrekening");

        language = Language.Dutch;
        model.RefreshTexts();

        Assert.Equal(Texts.For(Language.Dutch).NotAnIban, model.OwnError);
    }

    [Fact]
    public void Restore_ABackupWithOwnIbans_HoldsTheList()
    {
        var vault = new Vault(_temp.PathTo("data"), _protector);
        var recoveryKey = RecoveryKey.Generate();
        vault.Create(recoveryKey);
        using (var session = vault.OpenWithWindowsKey())
        {
            session.AddOwnIban(new OwnIban(Listed, "Spaarrekening"));
        }

        var backup = vault.Backup(_temp.PathTo("backups"));
        var restored = new Vault(_temp.PathTo("restored"), _protector);
        restored.Restore(backup, recoveryKey);

        using var after = restored.OpenWithWindowsKey();
        Assert.Equal([new OwnIban(Listed, "Spaarrekening")], after.ListOwnIbans());
    }
}
