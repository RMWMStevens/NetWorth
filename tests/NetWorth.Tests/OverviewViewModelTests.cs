using System.Globalization;
using NetWorth.App;
using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.Tests;

/// <summary>The Overview screen logic: the net worth, the month series and the accounts, under the filters.</summary>
public sealed class OverviewViewModelTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly FakeKeyProtector _protector = new();
    private readonly Texts _texts = Texts.For(Language.English);
    private VaultSession? _session;

    public OverviewViewModelTests()
    {
        // The month labels follow the culture of the language, like MainViewModel sets it.
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-GB");
    }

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

    private (OverviewViewModel Model, FiltersViewModel Filters) NewModel(DateTimeOffset now)
    {
        var filters = new FiltersViewModel(() => Session, () => _texts);
        var model = new OverviewViewModel(() => Session, () => _texts, filters, new FixedClock(now.Year, now.Month, now.Day));
        filters.Refresh();
        model.Refresh();
        return (model, filters);
    }

    private string CopyOf(string name)
    {
        var path = _temp.PathTo(name);
        File.Copy(TestFiles.PathOf(name), path);
        return path;
    }

    private void ImportRabobank(AccountLevel level = AccountLevel.Everything)
    {
        var choices = new Dictionary<AccountKey, NewAccountChoice>
        {
            [new AccountKey("NL00TEST0000000001", "EUR")] = new(AccountOwner.Me, level),
        };
        new BankImporter().ImportFile(Session, CopyOf("rabobank.csv"), choices);
    }

    private void ImportTwoAccounts(AccountOwner first, AccountOwner second)
    {
        var choices = new Dictionary<AccountKey, NewAccountChoice>
        {
            [new AccountKey("NL00TEST0000000001", "EUR")] = new(first, AccountLevel.Everything),
            [new AccountKey("NL00TEST0000000002", "EUR")] = new(second, AccountLevel.Everything),
        };
        new BankImporter().ImportFile(Session, CopyOf("rabobank-two-accounts.csv"), choices);
    }

    // The same export with one more row, in February, so two months hold a balance.
    private void ImportRabobankWithFebruary()
    {
        var path = _temp.PathTo("rabobank-february.csv");
        var lines = File.ReadAllLines(TestFiles.PathOf("rabobank.csv"));
        var february = lines[1]
            .Replace("\"1\",\"2026-01-02\"", "\"6\",\"2026-02-02\"", StringComparison.Ordinal)
            .Replace("\"+1000,00\",\"+1000,00\"", "\"+100,00\",\"+925,75\"", StringComparison.Ordinal);
        File.WriteAllLines(path, [.. lines, february]);
        var choices = new Dictionary<AccountKey, NewAccountChoice>
        {
            [new AccountKey("NL00TEST0000000001", "EUR")] = new(AccountOwner.Me, AccountLevel.Everything),
        };
        new BankImporter().ImportFile(Session, path, choices);
    }

    // The same export as a USD account, so the overview has a currency that is not euro.
    private void ImportUsdAccount()
    {
        var path = _temp.PathTo("rabobank-usd.csv");
        var lines = File.ReadAllLines(TestFiles.PathOf("rabobank.csv"))
            .Select(line => line
                .Replace("NL00TEST0000000001", "NL00TEST0000000009", StringComparison.Ordinal)
                .Replace("\"EUR\"", "\"USD\"", StringComparison.Ordinal));
        File.WriteAllLines(path, lines);
        var choices = new Dictionary<AccountKey, NewAccountChoice>
        {
            [new AccountKey("NL00TEST0000000009", "USD")] = new(AccountOwner.Me, AccountLevel.Everything),
        };
        new BankImporter().ImportFile(Session, path, choices);
    }

    // Widens the one account to Everything through the Household screen's own save.
    private void WidenToEverything()
    {
        var household = new HouseholdViewModel(() => Session, () => _texts);
        household.Refresh();
        household.LevelIndex = (int)AccountLevel.Everything;
        household.Save();
    }

    // Only the February row of the export, as a file that arrives after the level was widened.
    private void ImportFebruaryOnly()
    {
        var path = _temp.PathTo("rabobank-february-only.csv");
        var lines = File.ReadAllLines(TestFiles.PathOf("rabobank.csv"));
        var february = lines[1]
            .Replace("\"1\",\"2026-01-02\"", "\"6\",\"2026-02-02\"", StringComparison.Ordinal)
            .Replace("\"+1000,00\",\"+1000,00\"", "\"+100,00\",\"+925,75\"", StringComparison.Ordinal);
        File.WriteAllLines(path, [lines[0], february]);
        var choices = new Dictionary<AccountKey, NewAccountChoice>
        {
            [new AccountKey("NL00TEST0000000001", "EUR")] = new(AccountOwner.Me, AccountLevel.Everything),
        };
        new BankImporter().ImportFile(Session, path, choices);
    }

    [Fact]
    public void Refresh_WithOneAccount_ShowsTheNetWorthAndTheAccount()
    {
        ImportRabobank();
        var (model, _) = NewModel(new DateTimeOffset(2026, 3, 15, 12, 0, 0, TimeSpan.Zero));

        Assert.True(model.HasAccounts);
        Assert.False(model.HasNoAccounts);
        Assert.Equal(AmountText.Euros(82575), model.NetWorthText);
        // The data starts in January 2026, so there is nothing to compare with 12 months back.
        Assert.Equal("-", model.In12MonthsText);
        Assert.Equal(
            new List<MonthBalance>
            {
                new("2026-01", 82575),
                new("2026-02", 82575),
                new("2026-03", 82575),
            },
            model.Series);
        Assert.Equal(3, model.Months.Count);
        Assert.Equal("January 2026", model.Months[0].Month);
        Assert.Equal(AmountText.Euros(82575), model.Months[0].Amount);

        var row = Assert.Single(model.Accounts);
        Assert.Equal("NL00TEST0000000001", row.Name);
        Assert.Equal(_texts.OwnerMe, row.OwnerName);
        Assert.Equal("31-01-2026", row.DataUpTo);
        Assert.Equal(AmountText.Euros(82575, withCents: true), row.Balance);
    }

    [Fact]
    public void Refresh_WithAnAccountInAnotherCurrency_LeavesItOutOfTheTotalAndShowsItsCurrency()
    {
        ImportRabobank();
        ImportUsdAccount();
        var (model, _) = NewModel(new DateTimeOffset(2026, 3, 15, 12, 0, 0, TimeSpan.Zero));

        Assert.Equal(AmountText.Euros(82575), model.NetWorthText);
        Assert.Equal(2, model.Accounts.Count);
        var usd = model.Accounts.Single(row => row.Name == "NL00TEST0000000009");
        Assert.Equal(AmountText.InCurrency("USD", 82575, withCents: true), usd.Balance);
        Assert.DoesNotContain("€", usd.Balance, StringComparison.Ordinal);
    }

    [Fact]
    public void Refresh_WithDataTwelveMonthsBack_ShowsTheDifference()
    {
        ImportRabobankWithFebruary();
        var (model, _) = NewModel(new DateTimeOffset(2027, 1, 15, 12, 0, 0, TimeSpan.Zero));

        Assert.Equal(AmountText.Euros(92575), model.NetWorthText);
        Assert.Equal(AmountText.SignedEuros(10000), model.In12MonthsText);
        Assert.Equal(13, model.Series.Count);
        Assert.Equal(new MonthBalance("2026-01", 82575), model.Series[0]);
        Assert.Equal(new MonthBalance("2027-01", 92575), model.Series[^1]);
        Assert.Equal("02-02-2026", Assert.Single(model.Accounts).DataUpTo);
    }

    [Theory]
    [InlineData(0, 13)]
    [InlineData(1, 12)]
    [InlineData(2, 6)]
    public void Refresh_WithEachPeriod_ShowsTheDifferenceAgainstTwelveMonthsBack(int periodIndex, int chartMonths)
    {
        ImportRabobankWithFebruary();
        var (model, filters) = NewModel(new DateTimeOffset(2027, 1, 15, 12, 0, 0, TimeSpan.Zero));

        filters.PeriodIndex = periodIndex;

        Assert.Equal(AmountText.SignedEuros(10000), model.In12MonthsText);
        Assert.Equal(chartMonths, model.Series.Count);
    }

    [Fact]
    public void Refresh_WithAPersonPicked_HalvesTheJointAccount()
    {
        ImportTwoAccounts(AccountOwner.Me, AccountOwner.Both);
        var (model, filters) = NewModel(new DateTimeOffset(2026, 3, 15, 12, 0, 0, TimeSpan.Zero));
        Assert.Equal(AmountText.Euros(61500), model.NetWorthText);

        filters.PersonIndex = (int)PersonFilter.Me;

        Assert.Equal(AmountText.Euros(37750), model.NetWorthText);
        Assert.Equal(2, model.Accounts.Count);
        Assert.Equal(AmountText.Euros(23750, withCents: true), model.Accounts[1].Balance);
        Assert.Equal(AmountText.Euros(14000, withCents: true), model.Accounts[0].Balance);
    }

    [Fact]
    public void Refresh_WithPartnerPicked_CountsOnlyHerAccounts()
    {
        ImportTwoAccounts(AccountOwner.Me, AccountOwner.Partner);
        var (model, filters) = NewModel(new DateTimeOffset(2026, 3, 15, 12, 0, 0, TimeSpan.Zero));

        filters.PersonIndex = (int)PersonFilter.Partner;

        Assert.Equal(AmountText.Euros(47500), model.NetWorthText);
        var row = Assert.Single(model.Accounts);
        Assert.Equal("NL00TEST0000000002", row.Name);
    }

    [Fact]
    public void Refresh_WithOneAccountPicked_CountsOnlyThatAccount()
    {
        ImportTwoAccounts(AccountOwner.Me, AccountOwner.Partner);
        var (model, filters) = NewModel(new DateTimeOffset(2026, 3, 15, 12, 0, 0, TimeSpan.Zero));
        var id = Session.FindAccount("NL00TEST0000000001", "EUR")!.Id;
        filters.AccountIndex = filters.AccountNames.ToList().IndexOf("NL00TEST0000000001");

        Assert.Equal((long?)id, filters.AccountId);
        Assert.Equal(AmountText.Euros(14000), model.NetWorthText);
        Assert.Equal("NL00TEST0000000001", Assert.Single(model.Accounts).Name);
    }

    [Fact]
    public void Refresh_WithAShorterPeriod_ShortensTheSeries()
    {
        ImportRabobank();
        var (model, filters) = NewModel(new DateTimeOffset(2026, 7, 15, 12, 0, 0, TimeSpan.Zero));
        Assert.Equal(7, model.Series.Count);

        filters.PeriodIndex = 2;

        Assert.Equal(6, model.Series.Count);
        Assert.Equal(new MonthBalance("2026-02", 82575), model.Series[0]);
        Assert.Equal(new MonthBalance("2026-07", 82575), model.Series[^1]);
    }

    [Fact]
    public void Refresh_WithABalancesOnlyAccount_ReadsTheSavedMonthlyBalances()
    {
        ImportRabobank(AccountLevel.BalancesOnly);
        Assert.Empty(Session.ListTransactions(Session.FindAccount("NL00TEST0000000001", "EUR")!.Id));
        var (model, _) = NewModel(new DateTimeOffset(2026, 3, 15, 12, 0, 0, TimeSpan.Zero));

        Assert.Equal(AmountText.Euros(82575), model.NetWorthText);
        var row = Assert.Single(model.Accounts);
        Assert.Equal("31-01-2026", row.DataUpTo);
        Assert.Equal(AmountText.Euros(82575, withCents: true), row.Balance);
    }

    [Fact]
    public void Refresh_AfterWideningTheLevel_MergesTheSavedMonthsWithNewPayments()
    {
        ImportRabobank(AccountLevel.BalancesOnly);
        WidenToEverything();
        ImportFebruaryOnly();
        var (model, _) = NewModel(new DateTimeOffset(2026, 3, 15, 12, 0, 0, TimeSpan.Zero));

        Assert.Equal(AmountText.Euros(92575), model.NetWorthText);
        Assert.Equal(
            new List<MonthBalance>
            {
                new("2026-01", 82575),
                new("2026-02", 92575),
                new("2026-03", 92575),
            },
            model.Series);
        Assert.Equal("02-02-2026", Assert.Single(model.Accounts).DataUpTo);
    }

    [Fact]
    public void Refresh_WithADamagedDataPage_ShowsTheErrorAndKeepsTheScreenEmpty()
    {
        ImportRabobank();
        var vault = new Vault(_temp.PathTo("data"), _protector);
        _session = DamagedDatabase.ReopenWithTableDamaged(vault, Session, _temp.PathTo("data/networth.db"), "Transactions");
        var (model, _) = NewModel(new DateTimeOffset(2026, 3, 15, 12, 0, 0, TimeSpan.Zero));

        Assert.True(model.HasError);
        Assert.NotNull(model.Error);
        Assert.StartsWith(_texts.ErrorUnexpected, model.Error);
        Assert.False(model.HasAccounts);
        Assert.False(model.HasNoAccounts);
        Assert.Equal("-", model.NetWorthText);
        Assert.Empty(model.Series);
        Assert.Empty(model.Accounts);
    }

    [Fact]
    public void Refresh_WithoutAccounts_ShowsTheEmptyState()
    {
        var (model, _) = NewModel(new DateTimeOffset(2026, 3, 15, 12, 0, 0, TimeSpan.Zero));

        Assert.False(model.HasAccounts);
        Assert.True(model.HasNoAccounts);
        Assert.Equal("-", model.NetWorthText);
        Assert.Empty(model.Series);
        Assert.Empty(model.Accounts);
    }

    [Fact]
    public void RefreshTexts_InDutch_RebuildsTheWords()
    {
        ImportRabobank();
        var dutch = Texts.For(Language.Dutch);
        var filters = new FiltersViewModel(() => Session, () => dutch);
        var model = new OverviewViewModel(() => Session, () => dutch, filters, new FixedClock(2026, 3, 15));
        filters.Refresh();
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("nl-NL");
            model.Refresh();

            model.RefreshTexts();

            Assert.Equal("januari 2026", model.Months[0].Month);
            Assert.Equal(dutch.OwnerMe, model.Accounts[0].OwnerName);
            Assert.Equal(dutch.ShowAsTable, model.TableButtonText);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Refresh_ShowsLeftOverSavingsRateAndSpendingPerCategory()
    {
        var account = Session.AddAccount(1);
        Session.Pay(account, new DateOnly(2026, 10, 25), 300_000, Category.Income);
        Session.Pay(account, new DateOnly(2026, 10, 2), -100_000, Category.Housing);
        Session.Pay(account, new DateOnly(2026, 11, 25), 300_000, Category.Income);
        Session.Pay(account, new DateOnly(2026, 11, 2), -100_000, Category.Housing);
        Session.Pay(account, new DateOnly(2026, 11, 9), -20_000, Category.Groceries);

        var (model, filters) = NewModel(new DateTimeOffset(2026, 12, 24, 12, 0, 0, TimeSpan.Zero));

        Assert.Equal(string.Format(_texts.LeftOverIn, "November 2026"), model.LeftOverLabel);
        Assert.Equal(AmountText.SignedEuros(180_000), model.LeftOverText);
        // Income 6000, spent 2200.
        Assert.Equal("63%", model.SavingsRateText);
        // Only the months with data: October and November.
        Assert.Equal(2, model.FlowBars.Count);
        Assert.Equal(2, model.FlowRows.Count);
        Assert.Equal(string.Format(_texts.PaymentsUpTo, "25-11-2026"), model.DataUpToNote);
        model.ToggleFlowTable();
        Assert.True(model.IsFlowTableVisible);
        Assert.Equal(_texts.HideTable, model.FlowTableButtonText);
        Assert.Equal(new MonthBar("2026-11", 120_000, 300_000), model.FlowBars[^1]);
        Assert.Equal("November 2026", model.FlowRows[0].Month);
        Assert.Equal($"{string.Format(_texts.SpendingIn, "November 2026")}: {AmountText.Euros(120_000)}", model.SpendingTitle);
        Assert.Equal(Category.Housing, model.SpendingRows[0].Category);

        // A category pick narrows only the panel per category.
        filters.CategoryIndex = filters.CategoryItems.ToList()
            .FindIndex(item => item.Filter == new CategoryFilter(null, Category.Groceries));

        Assert.Equal([Category.Groceries], model.SpendingRows.Select(row => row.Category!.Value));
        Assert.Equal("63%", model.SavingsRateText);
        Assert.Equal(AmountText.SignedEuros(180_000), model.LeftOverText);

        // The account filter narrows the strip, the chart and the panel.
        var other = Session.AddAccount(2);
        Session.Pay(other, new DateOnly(2026, 11, 8), -5_000, Category.Groceries);
        filters.Refresh();
        filters.AccountIndex = filters.AccountNames.ToList().IndexOf(other.Iban);
        model.Refresh();

        Assert.Equal(AmountText.SignedEuros(-5_000), model.LeftOverText);
        Assert.Equal([new MonthBar("2026-11", 5_000, 0)], model.FlowBars);
        Assert.Equal(AmountText.Euros(5_000), model.SpendingRows.Single().Amount);
    }

    [Fact]
    public void ToggleTable_ShowsAndHidesTheTable()
    {
        ImportRabobank();
        var (model, _) = NewModel(new DateTimeOffset(2026, 3, 15, 12, 0, 0, TimeSpan.Zero));
        Assert.False(model.IsTableVisible);
        Assert.Equal(_texts.ShowAsTable, model.TableButtonText);

        model.ToggleTable();

        Assert.True(model.IsTableVisible);
        Assert.Equal(_texts.HideTable, model.TableButtonText);
    }

    [Fact]
    public void Refresh_WithMovedPayments_ShowsWhatWentOutInTheLastFullMonth()
    {
        var account = Session.AddAccount(1);
        Session.Pay(account, new DateOnly(2026, 11, 25), 300_000, Category.Income);
        Session.Pay(account, new DateOnly(2026, 11, 5), -45_000, Category.Moved, "Indexfonds Voorbeeld");
        Session.Pay(account, new DateOnly(2026, 11, 20), 10_000, Category.Moved, "Indexfonds Voorbeeld");
        Session.Pay(account, new DateOnly(2026, 10, 5), -30_000, Category.Moved, "Indexfonds Voorbeeld");

        var (model, _) = NewModel(new DateTimeOffset(2026, 12, 24, 12, 0, 0, TimeSpan.Zero));

        Assert.True(model.HasMoved);
        Assert.Equal(string.Format(_texts.MovedIn, "November 2026"), model.MovedLabel);
        // Only what went out in November: the money back and October stay out of the number.
        Assert.Equal(AmountText.Euros(45_000), model.MovedText);
        // Moved counts as neither income nor spending: all of the salary is left over.
        Assert.Equal(AmountText.SignedEuros(300_000), model.LeftOverText);
    }

    [Fact]
    public void Refresh_WithoutAMovedPaymentInTheLastFullMonth_HidesTheLine()
    {
        var account = Session.AddAccount(1);
        Session.Pay(account, new DateOnly(2026, 11, 25), 300_000, Category.Income);
        Session.Pay(account, new DateOnly(2026, 10, 5), -30_000, Category.Moved, "Indexfonds Voorbeeld");

        var (model, _) = NewModel(new DateTimeOffset(2026, 12, 24, 12, 0, 0, TimeSpan.Zero));

        Assert.False(model.HasMoved);
    }

    [Fact]
    public void Refresh_WithAPaymentReclassifiedAsMoved_KeepsTheNetWorth()
    {
        ImportRabobank();
        var (model, _) = NewModel(new DateTimeOffset(2026, 3, 15, 12, 0, 0, TimeSpan.Zero));
        var before = model.NetWorthText;
        Assert.Equal(AmountText.Euros(82575), before);

        var account = Session.FindAccount("NL00TEST0000000001", "EUR")!;
        var payment = Session.ListTransactions(account.Id).First(transaction => transaction.AmountCents < 0);
        Session.SetManualCategory(payment.Id, Category.Moved);
        model.Refresh();

        Assert.Equal(before, model.NetWorthText);
    }
}
