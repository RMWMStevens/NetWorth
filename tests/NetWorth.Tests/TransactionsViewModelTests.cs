using System.Globalization;
using NetWorth.App;
using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.Tests;

/// <summary>The Transactions screen: the rows under the filters, and the corrections that save a choice or a rule.</summary>
public sealed class TransactionsViewModelTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private Texts _texts = Texts.For(Language.English);
    private VaultSession? _session;

    // Dates follow the culture of the language, like MainViewModel sets it.
    public TransactionsViewModelTests() => CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-GB");

    public void Dispose()
    {
        _session?.Dispose();
        _temp.Dispose();
    }

    private VaultSession Session => _session ??= MemoryDatabase.Open();

    private (TransactionsViewModel Model, FiltersViewModel Filters) NewModel(DateTimeOffset now)
    {
        var clock = new FixedClock(now.Year, now.Month, now.Day);
        var filters = new FiltersViewModel(() => Session, () => _texts, clock);
        var model = new TransactionsViewModel(() => Session, () => _texts, filters, clock);
        filters.Refresh();
        model.Refresh();
        return (model, filters);
    }

    private void ImportTwoAccounts(AccountOwner owner = AccountOwner.Me)
    {
        var path = _temp.PathTo("rabobank-two-accounts.csv");
        File.Copy(TestFiles.PathOf("rabobank-two-accounts.csv"), path);
        var choices = new Dictionary<AccountKey, NewAccountChoice>
        {
            [new AccountKey("NL00TEST0000000001", "EUR")] = new(owner, AccountLevel.Everything),
            [new AccountKey("NL00TEST0000000002", "EUR")] = new(owner, AccountLevel.Everything),
        };
        new BankImporter().ImportFile(Session, path, choices);
    }

    // The same file, but the shop payment of the first account goes to the second account, and the
    // second account books the same amount back from the first: an own transfer between the two.
    private void ImportTwoAccountsWithAnOwnTransfer(AccountLevel level = AccountLevel.Everything)
    {
        var path = _temp.PathTo("rabobank-own-transfer.csv");
        var lines = File.ReadAllLines(TestFiles.PathOf("rabobank-two-accounts.csv"));
        var transformed = lines.Select(line =>
            line.StartsWith("\"NL00TEST0000000001\"", StringComparison.Ordinal) && line.Contains("\"3\"", StringComparison.Ordinal)
                ? line.Replace("\"NL00TEST0000000005\"", "\"NL00TEST0000000002\"", StringComparison.Ordinal)
                    .Replace("\"Winkel Voorbeeld\"", "\"Eigen spaarrekening\"", StringComparison.Ordinal)
                : line.StartsWith("\"NL00TEST0000000002\"", StringComparison.Ordinal) && line.Contains("\"2\"", StringComparison.Ordinal)
                    ? line.Replace("\"-25,00\"", "\"+10,00\"", StringComparison.Ordinal)
                        .Replace("\"NL00TEST0000000005\"", "\"NL00TEST0000000001\"", StringComparison.Ordinal)
                        .Replace("\"Winkel Voorbeeld\"", "\"Eigen betaalrekening\"", StringComparison.Ordinal)
                    : line);
        File.WriteAllLines(path, transformed);
        var choices = new Dictionary<AccountKey, NewAccountChoice>
        {
            [new AccountKey("NL00TEST0000000001", "EUR")] = new(AccountOwner.Me, level),
            [new AccountKey("NL00TEST0000000002", "EUR")] = new(AccountOwner.Me, level),
        };
        new BankImporter().ImportFile(Session, path, choices);
    }

    // The same file, but the shop rows name the shop "via" the payment service, so a rule keys on
    // the shop words and finds the next payment with another order number.
    private void ImportTwoAccountsWithAViaPayee()
    {
        var path = _temp.PathTo("rabobank-via-payee.csv");
        var lines = File.ReadAllLines(TestFiles.PathOf("rabobank-two-accounts.csv"));
        var transformed = lines.Select(line => line.Contains("\"NL00TEST0000000005\"", StringComparison.Ordinal)
            ? line.Replace("\"Winkel Voorbeeld\"", "\"Winkel Voorbeeld via Mollie\"", StringComparison.Ordinal)
            : line);
        File.WriteAllLines(path, transformed);
        var choices = new Dictionary<AccountKey, NewAccountChoice>
        {
            [new AccountKey("NL00TEST0000000001", "EUR")] = new(AccountOwner.Me, AccountLevel.Everything),
            [new AccountKey("NL00TEST0000000002", "EUR")] = new(AccountOwner.Me, AccountLevel.Everything),
        };
        new BankImporter().ImportFile(Session, path, choices);
    }

    private static int PickerIndex(TransactionsViewModel model, string name) => model.PickerNames.ToList().IndexOf(name);

    // The same file, but the shop rows name only the payment service, so a rule for them keys on
    // the words of the description.
    private void ImportTwoAccountsWithAServicePayee()
    {
        var path = _temp.PathTo("rabobank-service-payee.csv");
        var lines = File.ReadAllLines(TestFiles.PathOf("rabobank-two-accounts.csv"));
        var transformed = lines.Select(line => line.Contains("\"NL00TEST0000000005\"", StringComparison.Ordinal)
            ? line.Replace("\"Winkel Voorbeeld\"", "\"Stichting Mollie Payments\"", StringComparison.Ordinal)
            : line);
        File.WriteAllLines(path, transformed);
        var choices = new Dictionary<AccountKey, NewAccountChoice>
        {
            [new AccountKey("NL00TEST0000000001", "EUR")] = new(AccountOwner.Me, AccountLevel.Everything),
            [new AccountKey("NL00TEST0000000002", "EUR")] = new(AccountOwner.Me, AccountLevel.Everything),
        };
        new BankImporter().ImportFile(Session, path, choices);
    }

    [Fact]
    public void Refresh_WithImportedRows_ListsThemNewestFirstWithTheirTexts()
    {
        ImportTwoAccounts();
        var (model, _) = NewModel(new DateTimeOffset(2026, 3, 15, 12, 0, 0, TimeSpan.Zero));

        Assert.Equal(5, model.Rows.Count);
        var first = model.Rows[0];
        Assert.Equal("6 Jan", first.Date);
        Assert.Equal("Winkel Voorbeeld", first.Payee);
        Assert.Equal("Rabobank ··0002", first.Account);
        Assert.Equal(AmountText.Euros(-2500, withCents: true), first.Amount);
        // Nothing categorizes the rows yet.
        Assert.Equal("-", first.Category);
        Assert.Equal("-", first.Why);
        Assert.Null(first.CurrentCategory);
    }

    [Fact]
    public void Refresh_WithAnOwnTransfer_ShowsTheOwnTransferCategoryOnBothSides()
    {
        ImportTwoAccountsWithAnOwnTransfer();
        var (model, _) = NewModel(new DateTimeOffset(2026, 3, 15, 12, 0, 0, TimeSpan.Zero));

        var sides = model.Rows.Where(row => row.Payee is "Eigen spaarrekening" or "Eigen betaalrekening").ToList();
        Assert.Equal(2, sides.Count);
        foreach (var side in sides)
        {
            Assert.Equal(_texts.CategoryOwnTransfer, side.Category);
            Assert.Equal(_texts.CategoryOwnTransfer, side.Why);
            Assert.Equal(Category.OwnTransfer, side.CurrentCategory);
        }
    }

    [Fact]
    public void Refresh_AtTheLevelThatHidesTheTexts_ShowsTheSavedOwnTransferOnBothSides()
    {
        ImportTwoAccountsWithAnOwnTransfer(AccountLevel.AmountsAndCategories);
        var (model, _) = NewModel(new DateTimeOffset(2026, 3, 15, 12, 0, 0, TimeSpan.Zero));

        // The texts are gone, so the payee shows "-"; the category computed at the import remains.
        var sides = model.Rows.Where(row => row.CurrentCategory == Category.OwnTransfer).ToList();
        Assert.Equal(2, sides.Count);
        foreach (var side in sides)
        {
            Assert.Equal("-", side.Payee);
            Assert.Equal(_texts.CategoryOwnTransfer, side.Category);
            Assert.Equal(_texts.WhySaved, side.Why);
        }
    }

    [Fact]
    public void SearchText_ByPayeeOrDescription_FiltersTheRows()
    {
        ImportTwoAccounts();
        var (model, _) = NewModel(new DateTimeOffset(2026, 3, 15, 12, 0, 0, TimeSpan.Zero));

        model.SearchText = "winkel";
        Assert.Equal(2, model.Rows.Count);

        // The description of the first account's shop row holds "Eerste rekening drie".
        model.SearchText = "eerste rekening drie";
        var row = Assert.Single(model.Rows);
        Assert.Equal("Rabobank ··0001", row.Account);

        model.SearchText = "";
        Assert.Equal(5, model.Rows.Count);
    }

    [Fact]
    public void SearchText_HidingThePickedRow_PicksTheFirstWaitingPayment()
    {
        var account = Session.AddAccount(1);
        var day = new DateOnly(2026, 11, 10);
        Session.Pay(account, day, -1000, Category.Groceries, "Supermarkt Voorbeeld");
        Session.Pay(account, day, -900, Category.Groceries, "Supermarkt Voorbeeld");
        Session.Pay(account, day, -500, Category.Transport, "Treinreizen Fictief");
        Session.Pay(account, day.AddDays(2), -1200, payee: "Supermarkt Nergens");
        Session.Pay(account, day.AddDays(1), -800, payee: "Supermarkt Elders");

        var (model, _) = NewModel(new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero));

        // The first waiting payment is picked on the refresh.
        Assert.Equal("Supermarkt Nergens", model.Selected?.Payee);

        // A search that hides the picked row but leaves the other waiting payment picks that one.
        model.SearchText = "Elders";

        Assert.Equal("Supermarkt Elders", model.Selected?.Payee);
        Assert.True(model.HasSelection);

        // A search that hides every waiting payment closes the panel.
        model.SearchText = "Treinreizen";

        Assert.Null(model.Selected);
    }

    [Fact]
    public void Refresh_WithOnePersonPicked_ShowsAJointAccountAtThatPersonsShare()
    {
        ImportTwoAccounts(AccountOwner.Both);
        var (model, filters) = NewModel(new DateTimeOffset(2026, 3, 15, 12, 0, 0, TimeSpan.Zero));
        var full = model.Rows.First(row => row.Payee == "Winkel Voorbeeld" && row.Account == "Rabobank ··0002");
        Assert.Equal(AmountText.Euros(-2500, withCents: true), full.Amount);

        filters.PersonIndex = (int)PersonFilter.Me;

        var half = model.Rows.First(row => row.Payee == "Winkel Voorbeeld" && row.Account == "Rabobank ··0002");
        Assert.Equal(AmountText.Euros(-1250, withCents: true), half.Amount);
    }

    [Fact]
    public void Refresh_WithAPeriodThatEndsBeforeTheData_ShowsNoRows()
    {
        ImportTwoAccounts();
        var (model, filters) = NewModel(new DateTimeOffset(2028, 1, 15, 12, 0, 0, TimeSpan.Zero));

        // The last 24 months start in February 2026, after the data.
        filters.PeriodIndex = 1;

        Assert.False(model.HasRows);
        Assert.Empty(model.Rows);
    }

    [Fact]
    public void ApplyOnlyThisOne_SavesTheChoiceForTheOnePayment()
    {
        ImportTwoAccounts();
        var (model, _) = NewModel(new DateTimeOffset(2026, 3, 15, 12, 0, 0, TimeSpan.Zero));
        model.Selected = model.Rows.First(row => row.Payee == "Winkel Voorbeeld" && row.Account == "Rabobank ··0001");
        model.CategoryIndex = PickerIndex(model, _texts.CategoryGroceries);

        model.ApplyOnlyThisOne();

        var corrected = model.Rows.First(row => row.Payee == "Winkel Voorbeeld" && row.Account == "Rabobank ··0001");
        Assert.Equal(_texts.CategoryGroceries, corrected.Category);
        Assert.Equal(_texts.WhyManual, corrected.Why);
        // The same payee on the other account keeps no category: the choice is for one payment.
        var other = model.Rows.First(row => row.Payee == "Winkel Voorbeeld" && row.Account == "Rabobank ··0002");
        Assert.Equal("-", other.Category);
        Assert.Equal(_texts.SavedNote, model.Note);
    }

    [Fact]
    public void Selected_AnotherPayment_ClearsTheMessageOfTheOneBefore()
    {
        ImportTwoAccounts();
        var (model, _) = NewModel(new DateTimeOffset(2026, 3, 15, 12, 0, 0, TimeSpan.Zero));
        model.Selected = model.Rows.First(row => row.Payee == "Winkel Voorbeeld" && row.Account == "Rabobank ··0001");
        model.CategoryIndex = PickerIndex(model, _texts.CategoryGroceries);
        model.ApplyOnlyThisOne();
        Assert.True(model.HasNote);

        model.Selected = model.Rows.First(row => row.Account == "Rabobank ··0002");

        Assert.False(model.HasNote);
    }

    [Fact]
    public void Selected_OnARowWithASavedCategory_OffersNoRuleAlsoAfterAChoice()
    {
        var dividend = TradeRepublicFile.Row(1, new DateOnly(2026, 3, 1), "DIVIDEND", "12.00", name: "Voorbeeld Fonds");
        new BankImporter().ImportFile(Session, TradeRepublicFile.Write(_temp, "dividend.csv", dividend), new Dictionary<AccountKey, NewAccountChoice>());
        var (model, _) = NewModel(new DateTimeOffset(2026, 3, 15, 12, 0, 0, TimeSpan.Zero));
        model.Selected = Assert.Single(model.Rows);
        model.CategoryIndex = PickerIndex(model, _texts.CategoryGroceries);

        Assert.True(model.CanOnlyThisOne);
        Assert.False(model.CanAlways);
        Assert.Null(model.PreviewText);

        model.ApplyOnlyThisOne();

        Assert.False(model.CanAlways);
    }

    [Fact]
    public void ApplyAlways_ShowsTheCountAndMakesARuleForThePayee()
    {
        ImportTwoAccounts();
        var (model, _) = NewModel(new DateTimeOffset(2026, 3, 15, 12, 0, 0, TimeSpan.Zero));
        model.Selected = model.Rows.First(row => row.Payee == "Winkel Voorbeeld" && row.Account == "Rabobank ··0001");
        model.CategoryIndex = PickerIndex(model, _texts.CategoryGroceries);

        // Both shop rows share the counterparty IBAN, so the rule catches both.
        Assert.Equal(string.Format(_texts.PaymentsChange, 2), model.PreviewText);
        Assert.True(model.CanAlways);

        model.ApplyAlways();

        foreach (var row in model.Rows.Where(row => row.Payee == "Winkel Voorbeeld"))
        {
            Assert.Equal(_texts.CategoryGroceries, row.Category);
            Assert.Equal(_texts.WhyRuleIban, row.Why);
        }

        var rule = Assert.Single(Session.ListRules());
        Assert.Equal(RuleKind.Iban, rule.Kind);
        Assert.Equal("NL00TEST0000000005", rule.Key);
        Assert.Equal(Category.Groceries, rule.Category);
        Assert.Equal("Winkel Voorbeeld", rule.PayeeName);
    }

    [Fact]
    public void Selected_OnAServicePayee_ShowsTheKeywordBoxAndAlwaysFollowsTheTyping()
    {
        ImportTwoAccountsWithAServicePayee();
        var (model, _) = NewModel(new DateTimeOffset(2026, 3, 15, 12, 0, 0, TimeSpan.Zero));
        model.Selected = model.Rows.First(row => row.Payee == "Stichting Mollie Payments" && row.Account == "Rabobank ··0001");
        model.CategoryIndex = PickerIndex(model, _texts.CategoryGroceries);

        // The rule would key on the description, so the panel offers its words, filled in from it.
        Assert.True(model.ShowKeywordBox);
        Assert.Equal("Eerste rekening drie", model.KeywordText);
        Assert.Equal(_texts.AlwaysForWords, model.AlwaysButtonText);
        Assert.Equal(string.Format(_texts.PaymentsChange, 1), model.PreviewText);
        Assert.True(model.CanAlways);

        // The count follows the typing: these words sit in every description.
        model.KeywordText = "rekening";
        Assert.Equal(string.Format(_texts.PaymentsChange, 5), model.PreviewText);
        Assert.True(model.CanAlways);

        // Below 3 letters or digits Always is off.
        model.KeywordText = "Ee";
        Assert.False(model.CanAlways);
        Assert.Null(model.PreviewText);

        // A text that is not in this payment's description is off too, even when another
        // payment's description holds it.
        model.KeywordText = "Tweede rekening twee";
        Assert.False(model.CanAlways);
        Assert.Null(model.PreviewText);

        model.KeywordText = "Eerste rekening drie";
        model.ApplyAlways();

        var rule = Assert.Single(Session.ListRules());
        Assert.Equal(RuleKind.Keyword, rule.Kind);
        Assert.Equal("Eerste rekening drie", rule.Key);
        var corrected = model.Rows.First(row => row.Payee == "Stichting Mollie Payments" && row.Account == "Rabobank ··0001");
        Assert.Equal(_texts.CategoryGroceries, corrected.Category);
        Assert.Equal(_texts.WhyRuleKeyword, corrected.Why);
        var other = model.Rows.First(row => row.Payee == "Stichting Mollie Payments" && row.Account == "Rabobank ··0002");
        Assert.Equal("-", other.Category);
    }

    [Fact]
    public void KeywordText_WithAnOlderRuleThatMatchesToo_CountsThePaymentTheNewRuleTakesOver()
    {
        ImportTwoAccountsWithAServicePayee();
        var account = Session.ListAccounts()[0];
        Session.AddOrUpdateRule(account.Id, RuleKind.Keyword, "Eerste rekening drie", Category.Transport);
        var (model, _) = NewModel(new DateTimeOffset(2026, 3, 15, 12, 0, 0, TimeSpan.Zero));
        model.Selected = model.Rows.First(row => row.Payee == "Stichting Mollie Payments" && row.Account == "Rabobank ··0001");
        model.CategoryIndex = PickerIndex(model, _texts.CategoryGroceries);

        model.KeywordText = "rekening drie";

        Assert.Equal(string.Format(_texts.PaymentsChange, 1), model.PreviewText);
    }

    [Fact]
    public void ApplyAlways_WithMoved_ThroughAService_LaterPaymentsFollow()
    {
        ImportTwoAccountsWithAViaPayee();
        var (model, _) = NewModel(new DateTimeOffset(2026, 3, 15, 12, 0, 0, TimeSpan.Zero));

        // Moved sits in the picker, next to income and own transfer.
        Assert.Contains(_texts.CategoryMoved, model.PickerNames);
        model.Selected = model.Rows.First(row => row.Payee == "Winkel Voorbeeld via Mollie" && row.Account == "Rabobank ··0001");
        model.CategoryIndex = PickerIndex(model, _texts.CategoryMoved);

        Assert.True(model.ShowMovedPickNote);
        // The rule keys on the shop words and finds both payments, with their own order numbers.
        Assert.Equal(string.Format(_texts.PaymentsChange, 2), model.PreviewText);
        model.ApplyAlways();

        var rule = Assert.Single(Session.ListRules());
        Assert.Equal(RuleKind.Name, rule.Kind);
        Assert.Equal("Winkel Voorbeeld", rule.Key);
        Assert.Equal(Category.Moved, rule.Category);
        foreach (var row in model.Rows.Where(row => row.Payee == "Winkel Voorbeeld via Mollie"))
        {
            Assert.Equal(_texts.CategoryMoved, row.Category);
            Assert.Equal(_texts.WhyRuleName, row.Why);
        }
    }

    [Fact]
    public void ApplyAlways_WithAManualChoice_LeavesThatPaymentAlone()
    {
        ImportTwoAccounts();
        var (model, _) = NewModel(new DateTimeOffset(2026, 3, 15, 12, 0, 0, TimeSpan.Zero));

        // The shop row of the second account gets a choice by hand first.
        model.Selected = model.Rows.First(row => row.Payee == "Winkel Voorbeeld" && row.Account == "Rabobank ··0002");
        model.CategoryIndex = PickerIndex(model, _texts.CategoryTransport);
        model.ApplyOnlyThisOne();

        // Now a rule from the other shop row: the manual choice may not be overruled.
        model.Selected = model.Rows.First(row => row.Payee == "Winkel Voorbeeld" && row.Account == "Rabobank ··0001");
        model.CategoryIndex = PickerIndex(model, _texts.CategoryGroceries);
        Assert.Equal(string.Format(_texts.PaymentsChange, 1), model.PreviewText);

        model.ApplyAlways();

        var manual = model.Rows.First(row => row.Payee == "Winkel Voorbeeld" && row.Account == "Rabobank ··0002");
        Assert.Equal(_texts.CategoryTransport, manual.Category);
        Assert.Equal(_texts.WhyManual, manual.Why);
        var ruled = model.Rows.First(row => row.Payee == "Winkel Voorbeeld" && row.Account == "Rabobank ··0001");
        Assert.Equal(_texts.CategoryGroceries, ruled.Category);
        Assert.Equal(_texts.WhyRuleIban, ruled.Why);
    }

    [Fact]
    public void CategoryFilter_WithACategoryOrAGroup_ShowsOnlyThoseRows()
    {
        ImportTwoAccounts();
        var (model, filters) = NewModel(new DateTimeOffset(2026, 3, 15, 12, 0, 0, TimeSpan.Zero));
        model.Selected = model.Rows.First(row => row.Payee == "Winkel Voorbeeld" && row.Account == "Rabobank ··0001");
        model.CategoryIndex = PickerIndex(model, _texts.CategoryGroceries);
        model.ApplyAlways();

        filters.CategoryIndex = filters.CategoryItems.ToList().FindIndex(item => item.Filter.Category == Category.Groceries);
        Assert.Equal(2, model.Rows.Count);

        // Groceries sits in the household group, so the group filter shows the same rows here.
        filters.CategoryIndex = filters.CategoryItems.ToList().FindIndex(item => item.Filter.Group == CategoryGroup.HouseholdCosts);
        Assert.Equal(2, model.Rows.Count);

        filters.CategoryIndex = filters.CategoryItems.ToList().FindIndex(item => item.Filter.Group == CategoryGroup.FixedCosts);
        Assert.Empty(model.Rows);

        filters.CategoryIndex = 0;
        Assert.Equal(5, model.Rows.Count);
    }

    [Fact]
    public void RefreshTexts_AfterALanguageSwitch_RebuildsTheRowsThePreviewAndThePicker()
    {
        ImportTwoAccounts();
        var (model, _) = NewModel(new DateTimeOffset(2026, 3, 15, 12, 0, 0, TimeSpan.Zero));
        model.Selected = model.Rows.First(row => row.Payee == "Winkel Voorbeeld" && row.Account == "Rabobank ··0001");
        model.CategoryIndex = PickerIndex(model, _texts.CategoryGroceries);
        model.ApplyOnlyThisOne();
        // One payment keeps its manual choice, so the rule would change the other shop row only.
        Assert.Equal(string.Format(_texts.PaymentsChange, 1), model.PreviewText);
        var raised = new List<string>();
        model.PropertyChanged += (_, args) => raised.Add(args.PropertyName!);
        var dutch = Texts.For(Language.Dutch);

        _texts = dutch;
        model.RefreshTexts();

        var corrected = model.Rows.First(row => row.Payee == "Winkel Voorbeeld" && row.Account == "Rabobank ··0001");
        Assert.Equal(dutch.CategoryGroceries, corrected.Category);
        Assert.Equal(dutch.WhyManual, corrected.Why);
        Assert.Equal(string.Format(dutch.PaymentsChange, 1), model.PreviewText);
        Assert.Contains(dutch.CategoryHousing, model.PickerNames);
        Assert.Contains(nameof(TransactionsViewModel.CategoryIndex), raised);
        Assert.Contains(nameof(TransactionsViewModel.PreviewText), raised);
    }

    [Fact]
    public void ApplyOnlyThisOne_WhenTheSaveFails_ShowsTheErrorAndNoNote()
    {
        ImportTwoAccounts();
        var (model, _) = NewModel(new DateTimeOffset(2026, 3, 15, 12, 0, 0, TimeSpan.Zero));
        model.Selected = model.Rows.First(row => row.Payee == "Winkel Voorbeeld" && row.Account == "Rabobank ··0001");
        model.CategoryIndex = PickerIndex(model, _texts.CategoryGroceries);
        var other = model.Rows.First(row => row.Account == "Rabobank ··0002");
        _session = MemoryDatabase.DamageTable(Session, "Transactions");

        model.ApplyOnlyThisOne();

        Assert.True(model.HasError);
        Assert.NotNull(model.Error);
        Assert.StartsWith(_texts.ErrorUnexpected, model.Error);
        Assert.False(model.HasNote);
        Assert.Null(model.Note);

        // A save error is about the payment it came with: another pick clears it.
        model.Selected = other;
        Assert.False(model.HasError);
    }

    [Fact]
    public void ApplyAlways_WhenTheSaveFails_ShowsTheErrorAndNoNote()
    {
        ImportTwoAccounts();
        var (model, _) = NewModel(new DateTimeOffset(2026, 3, 15, 12, 0, 0, TimeSpan.Zero));
        model.Selected = model.Rows.First(row => row.Payee == "Winkel Voorbeeld" && row.Account == "Rabobank ··0001");
        model.CategoryIndex = PickerIndex(model, _texts.CategoryGroceries);
        _session = MemoryDatabase.DamageTable(Session, "CategoryRules");

        model.ApplyAlways();

        Assert.True(model.HasError);
        Assert.NotNull(model.Error);
        Assert.StartsWith(_texts.ErrorUnexpected, model.Error);
        Assert.False(model.HasNote);
        Assert.Null(model.Note);
    }

    [Fact]
    public void Selected_OnAnOwnTransfer_ShowsTheNoteAndDisablesBothButtons()
    {
        ImportTwoAccountsWithAnOwnTransfer();
        var (model, _) = NewModel(new DateTimeOffset(2026, 3, 15, 12, 0, 0, TimeSpan.Zero));
        var side = model.Rows.First(row => row.CurrentCategory == Category.OwnTransfer);

        model.Selected = side;

        Assert.True(model.ShowOwnTransferNote);
        Assert.False(model.CanOnlyThisOne);
        Assert.False(model.CanAlways);
        Assert.Null(model.PreviewText);

        // Even with a category picked, the app detects own transfers itself.
        model.CategoryIndex = PickerIndex(model, _texts.CategoryHousing);

        Assert.True(model.ShowOwnTransferNote);
        Assert.False(model.CanOnlyThisOne);
        Assert.False(model.CanAlways);
    }

    [Fact]
    public void Selected_WithoutACategory_StartsWithNothingPickedAndNoSaveButton()
    {
        ImportTwoAccounts();
        var (model, _) = NewModel(new DateTimeOffset(2026, 3, 15, 12, 0, 0, TimeSpan.Zero));

        model.Selected = model.Rows.First(row => row.Payee == "Winkel Voorbeeld" && row.Account == "Rabobank ··0001");

        Assert.Equal(-1, model.CategoryIndex);
        Assert.Null(model.PickedCategory);
        Assert.False(model.CanOnlyThisOne);
        Assert.False(model.CanAlways);
        Assert.Null(model.PreviewText);

        model.CategoryIndex = PickerIndex(model, _texts.CategoryGroceries);

        Assert.True(model.CanOnlyThisOne);
        Assert.True(model.CanAlways);
        Assert.NotNull(model.PreviewText);
    }

    [Fact]
    public void Selected_WithACategory_StartsAtThatCategory()
    {
        ImportTwoAccounts();
        var (model, _) = NewModel(new DateTimeOffset(2026, 3, 15, 12, 0, 0, TimeSpan.Zero));
        model.Selected = model.Rows.First(row => row.Payee == "Winkel Voorbeeld" && row.Account == "Rabobank ··0001");
        model.CategoryIndex = PickerIndex(model, _texts.CategoryGroceries);
        model.ApplyOnlyThisOne();

        // The save re-selects the row; the picker sits on the category it now has.
        Assert.Equal(PickerIndex(model, _texts.CategoryGroceries), model.CategoryIndex);
        Assert.True(model.CanOnlyThisOne);
    }

    [Fact]
    public void UpdatePreview_WithADamagedDataPage_ShowsTheErrorAndDisablesAlways()
    {
        ImportTwoAccounts();
        var (model, _) = NewModel(new DateTimeOffset(2026, 3, 15, 12, 0, 0, TimeSpan.Zero));
        model.Selected = model.Rows.First(row => row.Payee == "Winkel Voorbeeld" && row.Account == "Rabobank ··0001");
        model.CategoryIndex = PickerIndex(model, _texts.CategoryGroceries);
        Assert.True(model.CanAlways);

        // The database breaks after the rows were read; the preview count reads every account.
        _session = MemoryDatabase.DamageTable(Session, "Transactions");

        model.CategoryIndex = PickerIndex(model, _texts.CategoryTransport);

        Assert.True(model.HasError);
        Assert.NotNull(model.Error);
        Assert.StartsWith(_texts.ErrorUnexpected, model.Error);
        Assert.False(model.CanAlways);
        Assert.Null(model.PreviewText);
    }

    [Fact]
    public void UpdatePreview_AfterAFailedCount_ClearsTheErrorWhenTheNextCountSucceeds()
    {
        ImportTwoAccounts();
        var (model, _) = NewModel(new DateTimeOffset(2026, 3, 15, 12, 0, 0, TimeSpan.Zero));
        model.Selected = model.Rows.First(row => row.Payee == "Winkel Voorbeeld" && row.Account == "Rabobank ··0001");
        model.CategoryIndex = PickerIndex(model, _texts.CategoryGroceries);

        // The database breaks; the count reads every account and fails.
        _session = MemoryDatabase.DamageTable(Session, "Transactions");
        model.CategoryIndex = PickerIndex(model, _texts.CategoryTransport);
        Assert.True(model.HasError);

        // A healthy database answers the next count, so the old error goes with the fresh preview.
        _session.Dispose();
        _session = MemoryDatabase.Open();
        var path = _temp.PathTo("healthy.csv");
        File.Copy(TestFiles.PathOf("rabobank-two-accounts.csv"), path);
        var choices = new Dictionary<AccountKey, NewAccountChoice>
        {
            [new AccountKey("NL00TEST0000000001", "EUR")] = new(AccountOwner.Me, AccountLevel.Everything),
            [new AccountKey("NL00TEST0000000002", "EUR")] = new(AccountOwner.Me, AccountLevel.Everything),
        };
        new BankImporter().ImportFile(Session, path, choices);

        model.CategoryIndex = PickerIndex(model, _texts.CategoryHousing);

        Assert.False(model.HasError);
        Assert.Null(model.Error);
        Assert.True(model.CanAlways);
        Assert.NotNull(model.PreviewText);
    }

    [Fact]
    public void UpdatePreview_AfterAFailedCount_ClearsTheErrorWhenTheNextRowHasNoRuleKey()
    {
        // The shop row without its counterparty IBAN, name and description: no rule can key on it.
        var lines = File.ReadAllLines(TestFiles.PathOf("rabobank.csv"));
        lines[2] = lines[2].Replace("\"NL00TEST0000000003\"", "\"\"", StringComparison.Ordinal)
            .Replace("\"Supermarkt Voorbeeld\"", "\"\"", StringComparison.Ordinal)
            .Replace("\"Boodschappen\"", "\"\"", StringComparison.Ordinal);
        var path = _temp.PathTo("rabobank-no-key.csv");
        File.WriteAllLines(path, lines);
        new BankImporter().ImportFile(Session, path, new Dictionary<AccountKey, NewAccountChoice>());
        var (model, _) = NewModel(new DateTimeOffset(2026, 3, 15, 12, 0, 0, TimeSpan.Zero));
        model.Selected = model.Rows.First(row => row.Payee == "Werkgever Voorbeeld BV");
        model.CategoryIndex = PickerIndex(model, _texts.CategoryGroceries);

        // The database breaks; the count fails.
        _session = MemoryDatabase.DamageTable(Session, "Transactions");
        model.CategoryIndex = PickerIndex(model, _texts.CategoryTransport);
        Assert.True(model.HasError);

        // The next row holds nothing a rule can key on, so the preview skips the count: the old
        // error goes, and no count or Always button pretends otherwise.
        model.Selected = model.Rows.First(row => row.Date == "5 Jan");
        model.CategoryIndex = PickerIndex(model, _texts.CategoryHousing);

        Assert.False(model.HasError);
        Assert.Null(model.Error);
        Assert.False(model.CanAlways);
        Assert.Null(model.PreviewText);
    }

    [Fact]
    public void CategoryPick_WithoutANewRead_RefiltersTheRowsAlreadyRead()
    {
        ImportTwoAccounts();
        var (model, filters) = NewModel(new DateTimeOffset(2026, 3, 15, 12, 0, 0, TimeSpan.Zero));
        model.Selected = model.Rows.First(row => row.Payee == "Winkel Voorbeeld" && row.Account == "Rabobank ··0001");
        model.CategoryIndex = PickerIndex(model, _texts.CategoryGroceries);
        model.ApplyAlways();
        model.Selected = null;
        // The database breaks after the read; a category pick may not read again, only re-filter.
        _session = MemoryDatabase.DamageTable(Session, "Transactions");

        filters.CategoryIndex = filters.CategoryItems.ToList().FindIndex(item => item.Filter.Category == Category.Groceries);

        Assert.Equal(2, model.Rows.Count);
        Assert.False(model.HasReadError);
        Assert.False(model.HasError);
    }

    [Fact]
    public void FilterPick_RefreshesOnlyTheShownScreen()
    {
        ImportTwoAccounts();
        var filters = new FiltersViewModel(() => Session, () => _texts);
        var clock = new FixedClock(2026, 3, 15);
        var overview = new OverviewViewModel(() => Session, () => _texts, filters, clock);
        var transactions = new TransactionsViewModel(() => Session, () => _texts, filters, clock);
        overview.IsShown = true;
        transactions.IsShown = false;
        filters.Refresh();
        overview.Refresh();
        transactions.Refresh();
        // The database breaks; a person pick may only make the shown screen read.
        _session = MemoryDatabase.DamageTable(Session, "Transactions");

        filters.PersonIndex = (int)PersonFilter.Me;

        Assert.True(overview.HasError);
        Assert.False(transactions.HasReadError);
        Assert.False(transactions.HasError);
    }

    [Fact]
    public void Refresh_WithADamagedDataPage_ShowsTheReadErrorAndKeepsTheScreenEmpty()
    {
        ImportTwoAccounts();
        _session = MemoryDatabase.DamageTable(Session, "Transactions");
        var (model, _) = NewModel(new DateTimeOffset(2026, 3, 15, 12, 0, 0, TimeSpan.Zero));

        Assert.True(model.HasReadError);
        Assert.NotNull(model.ReadError);
        Assert.StartsWith(_texts.ErrorUnexpected, model.ReadError);
        Assert.Empty(model.Rows);
        // The empty text may not claim there are no payments while the read failed.
        Assert.False(model.ShowNoTransactions);
    }
}
