using System.Text.RegularExpressions;
using NetWorth.App;
using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.Tests;

/// <summary>The Household screen logic: owner and level per account, and what a stricter level deletes.</summary>
public sealed class HouseholdViewModelTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly Texts _texts = Texts.For(Language.English);
    private VaultSession? _session;

    public void Dispose()
    {
        _session?.Dispose();
        _temp.Dispose();
    }

    private VaultSession Session => _session ??= MemoryDatabase.Open();

    private HouseholdViewModel NewModel() => new(() => Session, () => _texts);

    private string CopyOf(string name)
    {
        var path = _temp.PathTo(name);
        File.Copy(TestFiles.PathOf(name), path);
        return path;
    }

    // The same export without the Volgnr values, so the fallback key is used.
    private string CopyWithoutVolgnr()
    {
        var path = _temp.PathTo("rabobank-no-volgnr.csv");
        var text = File.ReadAllText(TestFiles.PathOf("rabobank.csv"));
        File.WriteAllText(path, Regex.Replace(text, "\"RABONL2U\",\"[^\"]*\",", "\"RABONL2U\",\"\","));
        return path;
    }

    private string ImportFile(string path, AccountLevel level = AccountLevel.Everything)
    {
        var choices = new Dictionary<AccountKey, NewAccountChoice>
        {
            [new AccountKey("NL00TEST0000000001", "EUR")] = new(AccountOwner.Me, level),
        };
        new BankImporter().ImportFile(Session, path, choices);
        return path;
    }

    private long ImportRabobank(AccountLevel level = AccountLevel.Everything)
    {
        ImportFile(CopyOf("rabobank.csv"), level);
        return Session.FindAccount("NL00TEST0000000001", "EUR")!.Id;
    }

    [Fact]
    public void Refresh_WithAccounts_ListThemWithOwnerAndLevel()
    {
        ImportRabobank();
        var model = NewModel();

        model.Refresh();

        var row = Assert.Single(model.Accounts);
        Assert.Equal("Rabobank ··0001", row.Name);
        Assert.Equal("NL00 TEST 0000 0000 01", row.Iban);
        Assert.Equal(_texts.OwnerMe, row.OwnerName);
        Assert.Equal(_texts.LevelEverything, row.LevelName);
        Assert.Same(row, model.Selected);
    }

    [Fact]
    public void Save_KeepsTheNameAndTheKind_AndTheNamesTypedButNotSaved()
    {
        ImportRabobank();
        var model = NewModel();
        model.Refresh();
        model.Name = " Spaarpot ";
        model.KindIndex = (int)AccountKind.Savings;
        model.MyName = "Alex";
        model.PartnerName = "Sam";

        model.Save();

        var saved = Session.FindAccount("NL00TEST0000000001", "EUR")!;
        Assert.Equal(("Spaarpot", (AccountKind?)AccountKind.Savings), (saved.Name, saved.Kind));
        Assert.Equal(("Alex", "Sam"), (model.MyName, model.PartnerName));
    }

    [Fact]
    public void Save_KeepsTheFilesCoverage()
    {
        ImportRabobank();
        var model = NewModel();
        model.Refresh();
        model.Name = "Spaarpot";

        model.Save();

        var saved = Session.FindAccount("NL00TEST0000000001", "EUR")!;
        Assert.Equal("Spaarpot", saved.Name);
        Assert.Equal(new DateOnly(2026, 1, 31), saved.FileDataUpTo);
    }

    [Fact]
    public void Save_OwnerChange_UpdatesTheAccount()
    {
        var id = ImportRabobank();
        var model = NewModel();
        model.Refresh();
        model.Selected = model.Accounts[0];
        model.OwnerIndex = (int)AccountOwner.Both;

        model.Save();

        Assert.Null(model.Error);
        Assert.Equal(AccountOwner.Both, Session.FindAccount("NL00TEST0000000001", "EUR")!.Owner);
        Assert.Equal(_texts.SavedNote, model.Note);
        Assert.Equal(id, model.Selected!.Id);
    }

    [Fact]
    public void Save_StricterLevel_WarnsFirstAndDeletesWhatItHides()
    {
        var id = ImportRabobank();
        var model = NewModel();
        model.Refresh();
        model.Selected = model.Accounts[0];
        model.LevelIndex = (int)AccountLevel.AmountsAndCategories;

        Assert.Equal(_texts.LevelStricterNote, model.Note);

        model.Save();

        Assert.Null(model.Error);
        var transactions = Session.ListTransactions(id);
        Assert.Equal(5, transactions.Count);
        Assert.All(transactions, transaction => Assert.Null(transaction.Description));
        Assert.All(transactions, transaction => Assert.Null(transaction.CounterpartyName));
        Assert.Equal(AccountLevel.AmountsAndCategories, Session.FindAccount("NL00TEST0000000001", "EUR")!.Level);
    }

    [Fact]
    public void Save_BalancesOnly_KeepsOneBalancePerMonthAndDeletesThePayments()
    {
        var id = ImportRabobank();
        var model = NewModel();
        model.Refresh();
        model.Selected = model.Accounts[0];
        model.LevelIndex = (int)AccountLevel.BalancesOnly;

        model.Save();

        Assert.Null(model.Error);
        Assert.Empty(Session.ListTransactions(id));
        var balance = Assert.Single(Session.ListMonthlyBalances(id));
        Assert.Equal("2026-01", balance.Month);
        Assert.Equal(82575, balance.BalanceCents);
    }

    [Fact]
    public void Save_AfterAFailedSave_RetriesTheStricterStep()
    {
        var id = ImportRabobank();
        var model = NewModel();
        model.Refresh();
        model.Selected = model.Accounts[0];
        model.LevelIndex = (int)AccountLevel.AmountsAndCategories;

        // A trigger makes the first UPDATE fail, like a full disk or a locked database would.
        using (var command = Session.Connection.CreateCommand())
        {
            command.CommandText = "CREATE TRIGGER FailAccountUpdate BEFORE UPDATE ON Accounts BEGIN SELECT RAISE(ABORT, 'forced failure'); END";
            command.ExecuteNonQuery();
        }

        model.Save();

        Assert.NotNull(model.Error);
        Assert.Equal(_texts.LevelStricterNote, model.Note);

        using (var command = Session.Connection.CreateCommand())
        {
            command.CommandText = "DROP TRIGGER FailAccountUpdate";
            command.ExecuteNonQuery();
        }

        model.Save();

        Assert.Null(model.Error);
        Assert.Equal(AccountLevel.AmountsAndCategories, Session.FindAccount("NL00TEST0000000001", "EUR")!.Level);
        Assert.All(Session.ListTransactions(id), transaction => Assert.Null(transaction.Description));
    }

    [Fact]
    public void Save_StricterLevel_ThenTheSameFileAgain_SkipsEveryRow()
    {
        var path = ImportFile(CopyOf("rabobank.csv"));
        var id = Session.FindAccount("NL00TEST0000000001", "EUR")!.Id;
        var model = NewModel();
        model.Refresh();
        model.Selected = model.Accounts[0];
        model.LevelIndex = (int)AccountLevel.AmountsAndCategories;
        model.Save();
        Assert.Null(model.Error);

        var report = new BankImporter().ImportFile(Session, path, new Dictionary<AccountKey, NewAccountChoice>());

        Assert.False(report.Stopped);
        var account = Assert.Single(report.Accounts);
        Assert.Equal(0, account.Imported);
        Assert.Equal(5, account.AlreadyThere);
        Assert.Equal(5, Session.ListTransactions(id).Count);
    }

    [Fact]
    public void Save_StricterLevelWithoutVolgnr_ThenTheSameFileAgain_SkipsEveryRow()
    {
        var path = ImportFile(CopyWithoutVolgnr());
        var id = Session.FindAccount("NL00TEST0000000001", "EUR")!.Id;
        var model = NewModel();
        model.Refresh();
        model.Selected = model.Accounts[0];
        model.LevelIndex = (int)AccountLevel.AmountsAndCategories;
        model.Save();
        Assert.Null(model.Error);

        var report = new BankImporter().ImportFile(Session, path, new Dictionary<AccountKey, NewAccountChoice>());

        Assert.False(report.Stopped);
        var account = Assert.Single(report.Accounts);
        Assert.Equal(0, account.Imported);
        Assert.Equal(5, account.AlreadyThere);
        Assert.Equal(5, Session.ListTransactions(id).Count);
    }

    [Fact]
    public void Save_WiderLevel_ThenTheSameFileAgain_FillsInTheDetails()
    {
        var path = ImportFile(CopyOf("rabobank.csv"), AccountLevel.AmountsAndCategories);
        var id = Session.FindAccount("NL00TEST0000000001", "EUR")!.Id;
        var model = NewModel();
        model.Refresh();
        model.Selected = model.Accounts[0];
        model.LevelIndex = (int)AccountLevel.Everything;
        model.Save();
        Assert.Null(model.Error);

        var report = new BankImporter().ImportFile(Session, path, new Dictionary<AccountKey, NewAccountChoice>());

        Assert.False(report.Stopped);
        var account = Assert.Single(report.Accounts);
        Assert.Equal(5, account.Imported);
        Assert.Equal(0, account.AlreadyThere);
        Assert.All(Session.ListTransactions(id), transaction => Assert.NotNull(transaction.Description));
    }

    [Fact]
    public void Save_WiderLevelWithoutVolgnr_ThenTheSameFileAgain_FillsInTheDetails()
    {
        var path = ImportFile(CopyWithoutVolgnr(), AccountLevel.AmountsAndCategories);
        var id = Session.FindAccount("NL00TEST0000000001", "EUR")!.Id;
        var model = NewModel();
        model.Refresh();
        model.Selected = model.Accounts[0];
        model.LevelIndex = (int)AccountLevel.Everything;
        model.Save();
        Assert.Null(model.Error);

        var report = new BankImporter().ImportFile(Session, path, new Dictionary<AccountKey, NewAccountChoice>());

        Assert.False(report.Stopped);
        var account = Assert.Single(report.Accounts);
        Assert.Equal(5, account.Imported);
        Assert.Equal(0, account.AlreadyThere);
        Assert.All(Session.ListTransactions(id), transaction => Assert.NotNull(transaction.Description));
    }

    [Fact]
    public void Save_WiderLevel_KeepsTheDataAndSaysTheFileIsNeeded()
    {
        var id = ImportRabobank(AccountLevel.AmountsAndCategories);
        var model = NewModel();
        model.Refresh();
        model.Selected = model.Accounts[0];
        model.LevelIndex = (int)AccountLevel.Everything;

        Assert.Equal(_texts.LevelWiderNote, model.Note);

        model.Save();

        Assert.Null(model.Error);
        Assert.Equal(_texts.LevelWiderNote, model.Note);
        Assert.All(Session.ListTransactions(id), transaction => Assert.Null(transaction.Description));
        Assert.Equal(AccountLevel.Everything, Session.FindAccount("NL00TEST0000000001", "EUR")!.Level);
    }

    [Fact]
    public void Save_StricterLevel_SavesTheComputedCategoryBeforeHidingTheTexts()
    {
        var id = ImportRabobank();
        // A rule from another account stays and gives the shop row its category at the save.
        var other = new Account { Iban = "NL00TEST0000000009", Currency = "EUR", Owner = AccountOwner.Me, Level = AccountLevel.Everything };
        Session.AddAccount(other);
        Session.AddOrUpdateRule(other.Id, RuleKind.Name, "Supermarkt Voorbeeld", Category.Groceries);
        var model = NewModel();
        model.Refresh();
        model.Selected = model.Accounts[0];
        model.LevelIndex = (int)AccountLevel.AmountsAndCategories;

        model.Save();

        Assert.Null(model.Error);
        var transactions = Session.ListTransactions(id);
        Assert.All(transactions, transaction => Assert.Null(transaction.Description));
        var shop = transactions.Single(transaction => transaction.AmountCents == -4217);
        Assert.Equal(Category.Groceries, shop.SavedCategory);
    }

    [Fact]
    public void Save_WiderLevel_ThenTheSameFileAgain_ClearsTheSavedCategory()
    {
        var other = new Account { Iban = "NL00TEST0000000009", Currency = "EUR", Owner = AccountOwner.Me, Level = AccountLevel.Everything };
        Session.AddAccount(other);
        Session.AddOrUpdateRule(other.Id, RuleKind.Name, "Supermarkt Voorbeeld", Category.Groceries);
        var path = ImportFile(CopyOf("rabobank.csv"), AccountLevel.AmountsAndCategories);
        var id = Session.FindAccount("NL00TEST0000000001", "EUR")!.Id;
        var shop = Session.ListTransactions(id).Single(transaction => transaction.AmountCents == -4217);
        Assert.Equal(Category.Groceries, shop.SavedCategory);
        var model = NewModel();
        model.Refresh();
        model.Selected = model.Accounts[0];
        model.LevelIndex = (int)AccountLevel.Everything;
        model.Save();
        Assert.Null(model.Error);

        var report = new BankImporter().ImportFile(Session, path, new Dictionary<AccountKey, NewAccountChoice>());

        Assert.False(report.Stopped);
        var filled = Session.ListTransactions(id).Single(transaction => transaction.AmountCents == -4217);
        Assert.NotNull(filled.Description);
        Assert.Null(filled.SavedCategory);
    }

    [Fact]
    public void Save_StricterLevel_KeepsTheCategoryFromThisAccountsOwnRule()
    {
        var id = ImportRabobank();
        Session.AddOrUpdateRule(id, RuleKind.Name, "Supermarkt Voorbeeld", Category.Groceries);
        var model = NewModel();
        model.Refresh();
        model.Selected = model.Accounts[0];
        model.LevelIndex = (int)AccountLevel.AmountsAndCategories;

        model.Save();

        Assert.Null(model.Error);
        Assert.Empty(Session.ListRules());
        var shop = Session.ListTransactions(id).Single(transaction => transaction.AmountCents == -4217);
        Assert.Equal(Category.Groceries, shop.SavedCategory);
    }

    [Fact]
    public void Save_WiderThenStricterWithoutANewImport_KeepsTheSavedCategory()
    {
        var id = ImportRabobank();
        Session.AddOrUpdateRule(id, RuleKind.Name, "Supermarkt Voorbeeld", Category.Groceries);
        var model = NewModel();
        model.Refresh();

        foreach (var level in new[] { AccountLevel.AmountsAndCategories, AccountLevel.Everything, AccountLevel.AmountsAndCategories })
        {
            model.Selected = model.Accounts[0];
            model.LevelIndex = (int)level;
            model.Save();
            Assert.Null(model.Error);
        }

        var shop = Session.ListTransactions(id).Single(transaction => transaction.AmountCents == -4217);
        Assert.Equal(Category.Groceries, shop.SavedCategory);
    }

    [Fact]
    public void Save_StricterLevel_DeletesTheRulesThatHoldThisAccountsTexts()
    {
        var id = ImportRabobank();
        Session.AddOrUpdateRule(id, RuleKind.Name, "Supermarkt Voorbeeld", Category.Groceries);
        // A rule from a correction on another account stays: its texts are not hidden.
        var other = new Account { Iban = "NL00TEST0000000002", Currency = "EUR", Owner = AccountOwner.Me, Level = AccountLevel.Everything };
        Session.AddAccount(other);
        Session.AddOrUpdateRule(other.Id, RuleKind.Name, "Energie Voorbeeld NV", Category.Energy);
        var model = NewModel();
        model.Refresh();
        model.Selected = model.Accounts[0];
        model.LevelIndex = (int)AccountLevel.AmountsAndCategories;

        model.Save();

        Assert.Null(model.Error);
        var rule = Assert.Single(Session.ListRules());
        Assert.Equal(other.Id, rule.AccountId);
        Assert.Equal("Energie Voorbeeld NV", rule.Key);
    }
}
