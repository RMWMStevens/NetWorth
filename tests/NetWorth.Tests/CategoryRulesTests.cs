using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.Tests;

/// <summary>The learned rules and the manual category of a payment, as the session saves them.</summary>
public sealed class CategoryRulesTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly FakeKeyProtector _protector = new();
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
                _session.AddAccount(new Account { Iban = "NL00TEST0000000001", Currency = "EUR", Owner = AccountOwner.Me, Level = AccountLevel.Everything });
                _session.AddAccount(new Account { Iban = "NL00TEST0000000002", Currency = "EUR", Owner = AccountOwner.Me, Level = AccountLevel.Everything });
            }

            return _session;
        }
    }

    private long AccountId(string iban) => Session.FindAccount(iban, "EUR")!.Id;

    [Fact]
    public void AddOrUpdateRule_OnANewKey_InsertsAndListsIt()
    {
        Session.AddOrUpdateRule(AccountId("NL00TEST0000000001"), RuleKind.Name, "Winkel Voorbeeld", Category.Groceries);

        var rule = Assert.Single(Session.ListRules());
        Assert.Equal(AccountId("NL00TEST0000000001"), rule.AccountId);
        Assert.Equal(RuleKind.Name, rule.Kind);
        Assert.Equal("Winkel Voorbeeld", rule.Key);
        Assert.Equal(Category.Groceries, rule.Category);
        Assert.True(rule.Id > 0);
    }

    [Fact]
    public void AddOrUpdateRule_OnTheSameKeyWithAnotherCase_UpdatesInsteadOfDoubling()
    {
        Session.AddOrUpdateRule(AccountId("NL00TEST0000000001"), RuleKind.Name, "Winkel Voorbeeld", Category.Groceries);

        Session.AddOrUpdateRule(AccountId("NL00TEST0000000002"), RuleKind.Name, "winkel voorbeeld", Category.Leisure);

        var rule = Assert.Single(Session.ListRules());
        Assert.Equal(AccountId("NL00TEST0000000002"), rule.AccountId);
        Assert.Equal(Category.Leisure, rule.Category);
    }

    [Fact]
    public void AddOrUpdateRule_OnTheSameKeyWithAccentedCapitals_UpdatesInsteadOfDoubling()
    {
        // SQLite's NOCASE ignores the case of A to Z only; the comparison of RuleKey.IsSame does not.
        Session.AddOrUpdateRule(AccountId("NL00TEST0000000001"), RuleKind.Name, "Café Voorbeeld", Category.Groceries);

        Session.AddOrUpdateRule(AccountId("NL00TEST0000000002"), RuleKind.Name, "CAFÉ VOORBEELD", Category.Leisure);

        var rule = Assert.Single(Session.ListRules());
        Assert.Equal(AccountId("NL00TEST0000000002"), rule.AccountId);
        Assert.Equal(Category.Leisure, rule.Category);
    }

    [Fact]
    public void AddOrUpdateRule_OnTheSameIbanWithSpaces_UpdatesInsteadOfDoubling()
    {
        Session.AddOrUpdateRule(AccountId("NL00TEST0000000001"), RuleKind.Iban, "NL00TEST0000000005", Category.Groceries);

        Session.AddOrUpdateRule(AccountId("NL00TEST0000000002"), RuleKind.Iban, "nl00 test 0000 0000 05", Category.Leisure);

        var rule = Assert.Single(Session.ListRules());
        Assert.Equal(Category.Leisure, rule.Category);
    }

    [Fact]
    public void AddOrUpdateRule_OnAnOlderRule_MakesItTheNewest()
    {
        var account = AccountId("NL00TEST0000000001");
        Session.AddOrUpdateRule(account, RuleKind.Keyword, "Winkel Voorbeeld", Category.Groceries);
        Session.AddOrUpdateRule(account, RuleKind.Keyword, "Voorbeeld 12345", Category.Leisure);

        Session.AddOrUpdateRule(account, RuleKind.Keyword, "Winkel Voorbeeld", Category.Transport);

        var rules = Session.ListRules();
        Assert.Equal(["Voorbeeld 12345", "Winkel Voorbeeld"], rules.Select(rule => rule.Key).ToList());
        Assert.Equal(Category.Transport, rules[^1].Category);
    }

    [Fact]
    public void SetManualCategory_SavesTheChoiceOfOnePayment()
    {
        var accountId = AccountId("NL00TEST0000000001");
        var transaction = new Transaction
        {
            AccountId = accountId,
            DedupKey = "key-1",
            ContentHash = "hash-1",
            BookingDate = new DateOnly(2026, 1, 5),
            AmountCents = -1000,
        };
        Session.AddTransaction(transaction);

        Session.SetManualCategory(transaction.Id, Category.Transport);

        Assert.Equal(Category.Transport, Session.FindTransaction(accountId, "key-1")!.ManualCategory);
    }

    [Fact]
    public void SetSavedCategory_SavesAndClearsTheComputedCategory()
    {
        var accountId = AccountId("NL00TEST0000000001");
        var transaction = new Transaction
        {
            AccountId = accountId,
            DedupKey = "key-1",
            ContentHash = "hash-1",
            BookingDate = new DateOnly(2026, 1, 5),
            AmountCents = -1000,
        };
        Session.AddTransaction(transaction);
        Assert.Null(Session.FindTransaction(accountId, "key-1")!.SavedCategory);

        Session.SetSavedCategory(transaction.Id, Category.Groceries);
        Assert.Equal(Category.Groceries, Session.FindTransaction(accountId, "key-1")!.SavedCategory);

        // Null is saved when no step gives a category.
        Session.SetSavedCategory(transaction.Id, null);
        Assert.Null(Session.FindTransaction(accountId, "key-1")!.SavedCategory);
    }

    [Fact]
    public void DeleteRulesOfAccount_RemovesOnlyThatAccountsRules()
    {
        Session.AddOrUpdateRule(AccountId("NL00TEST0000000001"), RuleKind.Name, "Winkel Voorbeeld", Category.Groceries);
        Session.AddOrUpdateRule(AccountId("NL00TEST0000000002"), RuleKind.Iban, "NL00TEST0000000005", Category.Transport);

        Session.DeleteRulesOfAccount(AccountId("NL00TEST0000000001"));

        var rule = Assert.Single(Session.ListRules());
        Assert.Equal(AccountId("NL00TEST0000000002"), rule.AccountId);
    }

    [Fact]
    public void AddOrUpdateRule_WithAnotherPayeeNameOnTheSameIban_InsertsASecondRule()
    {
        Session.AddOrUpdateRule(AccountId("NL00TEST0000000001"), RuleKind.Iban, "NL00TEST0000000005", Category.Groceries, "Winkel Voorbeeld");

        Session.AddOrUpdateRule(AccountId("NL00TEST0000000001"), RuleKind.Iban, "NL00TEST0000000005", Category.Leisure, "Kantoor Voorbeeld");

        Assert.Equal(2, Session.ListRules().Count);
    }

    [Fact]
    public void AddOrUpdateRule_WithTheSamePayeeNameInAnotherCase_UpdatesInsteadOfDoubling()
    {
        Session.AddOrUpdateRule(AccountId("NL00TEST0000000001"), RuleKind.Iban, "NL00TEST0000000005", Category.Groceries, "Winkel Voorbeeld");

        Session.AddOrUpdateRule(AccountId("NL00TEST0000000002"), RuleKind.Iban, "nl00 test 0000 0000 05", Category.Leisure, "WINKEL VOORBEELD");

        var rule = Assert.Single(Session.ListRules());
        Assert.Equal(AccountId("NL00TEST0000000002"), rule.AccountId);
        Assert.Equal(Category.Leisure, rule.Category);
        Assert.Equal("WINKEL VOORBEELD", rule.PayeeName);
    }

    [Fact]
    public void AddOrUpdateRule_SavesAndListsThePayeeName()
    {
        Session.AddOrUpdateRule(AccountId("NL00TEST0000000001"), RuleKind.Iban, "NL00TEST0000000005", Category.Groceries, "Winkel Voorbeeld");
        Session.AddOrUpdateRule(AccountId("NL00TEST0000000001"), RuleKind.Iban, "NL00TEST0000000006", Category.Groceries, "");

        var rules = Session.ListRules();
        Assert.Equal("Winkel Voorbeeld", rules[0].PayeeName);
        Assert.Equal("", rules[1].PayeeName);
    }
}
