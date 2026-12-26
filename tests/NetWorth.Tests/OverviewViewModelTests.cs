using System.Globalization;
using NetWorth.App;
using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.Tests;

/// <summary>The Overview screen logic: the net worth, the month table and the accounts, under the filters.</summary>
public sealed class OverviewViewModelTests : IDisposable
{
    private readonly TempFolder _temp = new();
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

    private VaultSession Session => _session ??= MemoryDatabase.Open();

    private (OverviewViewModel Model, FiltersViewModel Filters) NewModel(DateTimeOffset now)
    {
        var clock = new FixedClock(now.Year, now.Month, now.Day);
        var filters = new FiltersViewModel(() => Session, () => _texts, clock);
        var model = new OverviewViewModel(() => Session, () => _texts, filters, clock);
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

    // A payment with the balance after it, so the account also counts in the forecast.
    private void PayWithBalance(Account account, DateOnly date, long cents, Category category, string payee, long balanceAfterCents)
    {
        var transaction = new Transaction
        {
            AccountId = account.Id,
            DedupKey = Guid.NewGuid().ToString("N"),
            ContentHash = "made-up",
            BookingDate = date,
            AmountCents = cents,
            BalanceAfterCents = balanceAfterCents,
            CounterpartyName = payee,
        };
        Session.AddTransaction(transaction);
        Session.SetManualCategory(transaction.Id, category);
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
            new[] { "January 2026", "February 2026", "March 2026" },
            model.Months.Select(row => row.Month).ToArray());
        Assert.All(model.Months, row => Assert.Equal(AmountText.Euros(82575), row.Total));

        var row = Assert.Single(model.Accounts);
        Assert.Equal("Rabobank ··0001", row.Name);
        Assert.Equal(_texts.OwnerMe, row.OwnerName);
        Assert.Equal("31 Jan", row.DataUpTo);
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
        var usd = model.Accounts.Single(row => row.Name == "Rabobank ··0009 (USD)");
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
        Assert.Equal(13, model.Months.Count);
        Assert.Equal("January 2026", model.Months[0].Month);
        Assert.Equal(AmountText.Euros(82575), model.Months[0].Total);
        Assert.Equal("January 2027", model.Months[^1].Month);
        Assert.Equal(AmountText.Euros(92575), model.Months[^1].Total);
        // The clock is in 2027, so the year is written.
        Assert.Equal("2 Feb 2026", Assert.Single(model.Accounts).DataUpTo);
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
        Assert.Equal(chartMonths, model.Months.Count);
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
        Assert.Equal("Rabobank ··0002", row.Name);
    }

    [Fact]
    public void Refresh_WithOneAccountPicked_CountsOnlyThatAccount()
    {
        ImportTwoAccounts(AccountOwner.Me, AccountOwner.Partner);
        var (model, filters) = NewModel(new DateTimeOffset(2026, 3, 15, 12, 0, 0, TimeSpan.Zero));
        var id = Session.FindAccount("NL00TEST0000000001", "EUR")!.Id;
        filters.AccountIndex = filters.AccountNames.ToList().IndexOf("Rabobank ··0001");

        Assert.Equal((long?)id, filters.AccountId);
        Assert.Equal(AmountText.Euros(14000), model.NetWorthText);
        Assert.Equal("Rabobank ··0001", Assert.Single(model.Accounts).Name);
    }

    [Fact]
    public void Refresh_WithAShorterPeriod_ShortensTheMonthTable()
    {
        ImportRabobank();
        var (model, filters) = NewModel(new DateTimeOffset(2026, 7, 15, 12, 0, 0, TimeSpan.Zero));
        Assert.Equal(7, model.Months.Count);

        filters.PeriodIndex = 1;

        Assert.Equal(6, model.Months.Count);
        Assert.Equal("February 2026", model.Months[0].Month);
        Assert.Equal(AmountText.Euros(82575), model.Months[0].Total);
        Assert.Equal("July 2026", model.Months[^1].Month);
    }

    [Fact]
    public void Refresh_WithABalancesOnlyAccount_ReadsTheSavedMonthlyBalances()
    {
        ImportRabobank(AccountLevel.BalancesOnly);
        Assert.Empty(Session.ListTransactions(Session.FindAccount("NL00TEST0000000001", "EUR")!.Id));
        var (model, _) = NewModel(new DateTimeOffset(2026, 3, 15, 12, 0, 0, TimeSpan.Zero));

        Assert.Equal(AmountText.Euros(82575), model.NetWorthText);
        var row = Assert.Single(model.Accounts);
        Assert.Equal("31 Jan", row.DataUpTo);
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
            new[] { "January 2026", "February 2026", "March 2026" },
            model.Months.Select(row => row.Month).ToArray());
        Assert.Equal(
            new[] { AmountText.Euros(82575), AmountText.Euros(92575), AmountText.Euros(92575) },
            model.Months.Select(row => row.Total).ToArray());
        Assert.Equal("2 Feb", Assert.Single(model.Accounts).DataUpTo);
    }

    [Fact]
    public void Refresh_WithADamagedDataPage_ShowsTheErrorAndKeepsTheScreenEmpty()
    {
        ImportRabobank();
        _session = MemoryDatabase.DamageTable(Session, "Transactions");
        var (model, _) = NewModel(new DateTimeOffset(2026, 3, 15, 12, 0, 0, TimeSpan.Zero));

        Assert.True(model.HasError);
        Assert.NotNull(model.Error);
        Assert.StartsWith(_texts.ErrorUnexpected, model.Error);
        Assert.False(model.HasAccounts);
        Assert.False(model.HasNoAccounts);
        Assert.Equal("-", model.NetWorthText);
        Assert.Empty(model.Months);
        Assert.Empty(model.Accounts);
    }

    [Fact]
    public void Refresh_WithoutAccounts_ShowsTheEmptyState()
    {
        var (model, _) = NewModel(new DateTimeOffset(2026, 3, 15, 12, 0, 0, TimeSpan.Zero));

        Assert.False(model.HasAccounts);
        Assert.True(model.HasNoAccounts);
        Assert.Equal("-", model.NetWorthText);
        Assert.Empty(model.Months);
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
        Assert.Equal(string.Format(_texts.PaymentsUpTo, "25 Nov"), model.DataUpToNote);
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
        filters.AccountIndex = filters.AccountNames.ToList().IndexOf(other.DisplayName());
        model.Refresh();

        Assert.Equal(AmountText.SignedEuros(-5_000), model.LeftOverText);
        Assert.Equal([new MonthBar("2026-11", 5_000, 0)], model.FlowBars);
        Assert.Equal(AmountText.Euros(5_000), model.SpendingRows.Single().Amount);
    }

    [Fact]
    public void Refresh_SetsTheFourHeadingsOfTheSpendingList()
    {
        ImportRabobank();
        var (model, _) = NewModel(new DateTimeOffset(2026, 3, 15, 12, 0, 0, TimeSpan.Zero));

        // Category, bar, month, difference: the month column is headed by the last full month alone.
        Assert.Equal("Category", _texts.Category);
        Assert.Equal("Bar: month, mark: average", _texts.CategoryBarHeader);
        Assert.Equal("February", model.MonthHeader);
        Assert.Equal("Against average", _texts.AgainstAverage);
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

    [Fact]
    public void Refresh_WithEveryKindOfAccount_BuildsBandsThatAddUpToTheMonthTable()
    {
        var savings = Session.AddAccount(1);
        savings.Kind = AccountKind.Savings;
        Session.UpdateAccount(savings);
        var current = Session.AddAccount(2);
        // A Trade Republic account has no IBAN of its own: its name is its key, as the importer makes it.
        var trade = new Account { Iban = "Trade Republic", Currency = "EUR", Owner = AccountOwner.Me, Level = AccountLevel.Everything, Bank = Bank.TradeRepublic };
        Session.AddAccount(trade);
        Session.Pay(savings, new DateOnly(2026, 11, 25), 100_000, Category.Income);
        Session.Pay(current, new DateOnly(2026, 11, 25), 50_000, Category.Income);
        Session.Pay(trade, new DateOnly(2026, 11, 25), 20_000, Category.Income);
        Session.SetHandValue(new HandValue(HandValueKind.House, AccountOwner.Me, new DateOnly(2026, 1, 1), 3_000_000));
        Session.SetHandValue(new HandValue(HandValueKind.Mortgage, AccountOwner.Me, new DateOnly(2026, 1, 1), 1_000_000));

        var (model, _) = NewModel(new DateTimeOffset(2026, 12, 24, 12, 0, 0, TimeSpan.Zero));

        // Bottom to top: house, savings, current, investments; a Trade Republic account is investments.
        Assert.Equal(
            new[] { _texts.ValueHouse, _texts.KindSavings, _texts.KindCurrent, _texts.KindInvestments },
            model.Bands.Select(band => band.Name).ToArray());
        Assert.Equal(new[] { "Warn", "Good", "Accent", "Violet" }, model.Bands.Select(band => band.ColorKey).ToArray());
        // The house and its mortgage share one band.
        Assert.Equal(AmountText.Euros(2_000_000), model.Bands[0].Amount);
        // The month table holds one column per band, headed by the band's name, with the band's
        // amount of that month; every month the bands add up to the total column.
        Assert.Equal(model.Bands.Select(band => band.Name).ToArray(), model.BandHeaders.ToArray());
        for (var index = 0; index < model.Months.Count; index++)
        {
            for (var band = 0; band < model.Bands.Count; band++)
            {
                Assert.Equal(AmountText.Euros(model.Bands[band].Points[index].BalanceCents), model.Months[index].BandAmounts[band]);
            }

            var sum = model.Bands.Sum(band => band.Points[index].BalanceCents);
            Assert.Equal(AmountText.Euros(sum), model.Months[index].Total);
        }
    }

    [Fact]
    public void Refresh_WithOneBand_LeavesTheOtherMonthTableColumnsEmpty()
    {
        ImportRabobank();
        var (model, _) = NewModel(new DateTimeOffset(2026, 3, 15, 12, 0, 0, TimeSpan.Zero));

        // One current account gives one band; the other three columns stay empty.
        Assert.Equal(new[] { _texts.KindCurrent, "", "", "" }, model.BandHeaders.ToArray());
        var row = model.Months[0];
        Assert.Equal(4, row.BandAmounts.Count);
        Assert.Equal(AmountText.Euros(82575), row.BandAmounts[0]);
        Assert.Equal(new[] { "", "", "" }, row.BandAmounts.Skip(1).ToArray());
    }

    [Fact]
    public void Refresh_WithAccountsBehindTheNewest_MarksThemAmberFrom15Days()
    {
        var fresh = Session.AddAccount(1);
        var twoWeeks = Session.AddAccount(2);
        var behind = Session.AddAccount(3);
        Session.Pay(fresh, new DateOnly(2026, 12, 20), 1000, Category.Income);
        Session.Pay(twoWeeks, new DateOnly(2026, 12, 6), 1000, Category.Income);
        Session.Pay(behind, new DateOnly(2026, 12, 5), 1000, Category.Income);

        var (model, _) = NewModel(new DateTimeOffset(2026, 12, 24, 12, 0, 0, TimeSpan.Zero));

        // 14 days behind is still fresh; 15 days shows the date amber.
        Assert.False(model.Accounts.Single(row => row.Name == fresh.DisplayName()).IsBehind);
        Assert.False(model.Accounts.Single(row => row.Name == twoWeeks.DisplayName()).IsBehind);
        var late = model.Accounts.Single(row => row.Name == behind.DisplayName());
        Assert.True(late.IsBehind);
        Assert.Equal("5 Dec", late.DataUpTo);
    }

    [Fact]
    public void Refresh_AfterACompleteImport_DoesNotMarkAnAccountWithFewPaymentsAmber()
    {
        // One complete file: a current account with payments to 20 December, and a savings account
        // whose own newest payment is 2 October. The file covers both to 20 December.
        var lines = File.ReadAllLines(TestFiles.PathOf("rabobank-two-accounts.csv"));
        var moved = lines.Select(line =>
        {
            if (line.StartsWith("\"NL00TEST0000000001\"", StringComparison.Ordinal))
            {
                return line.Replace("\"2026-01-02\"", "\"2026-12-18\"", StringComparison.Ordinal)
                    .Replace("\"2026-01-03\"", "\"2026-12-19\"", StringComparison.Ordinal)
                    .Replace("\"2026-01-04\"", "\"2026-12-20\"", StringComparison.Ordinal);
            }

            if (line.StartsWith("\"NL00TEST0000000002\"", StringComparison.Ordinal))
            {
                return line.Replace("\"2026-01-02\"", "\"2026-10-01\"", StringComparison.Ordinal)
                    .Replace("\"2026-01-06\"", "\"2026-10-02\"", StringComparison.Ordinal);
            }

            return line;
        }).ToArray();
        var path = _temp.PathTo("complete.csv");
        File.WriteAllLines(path, moved);
        var choices = new Dictionary<AccountKey, NewAccountChoice>
        {
            [new AccountKey("NL00TEST0000000001", "EUR")] = new(AccountOwner.Me, AccountLevel.Everything),
            [new AccountKey("NL00TEST0000000002", "EUR")] = new(AccountOwner.Me, AccountLevel.Everything),
        };
        new BankImporter().ImportFile(Session, path, choices);
        var savings = Session.FindAccount("NL00TEST0000000002", "EUR")!;

        var (model, _) = NewModel(new DateTimeOffset(2026, 12, 24, 12, 0, 0, TimeSpan.Zero));

        // The complete import covers the savings account to 20 December, so its own old newest
        // payment does not put it behind: no amber date and no line to look at.
        var row = model.Accounts.Single(item => item.Name == savings.DisplayName());
        Assert.False(row.IsBehind);
        Assert.Equal("20 Dec", row.DataUpTo);
        Assert.DoesNotContain(model.Notices, notice => notice.Title.Contains(savings.DisplayName(), StringComparison.Ordinal));
    }

    [Fact]
    public void Refresh_WithACoveredAccountWhosePaymentsAreOld_CountsItInTheForecast()
    {
        var fresh = Session.AddAccount(1);
        var covered = Session.AddAccount(2);
        // A salary on the fresh account, and a monthly rent on the covered account whose newest
        // payment is 15 November, over 14 days before 20 December. The file covers the covered
        // account to 20 December.
        for (var month = 8; month <= 11; month++)
        {
            PayWithBalance(fresh, new DateOnly(2026, month, 24), 300_000, Category.Income, "Werkgever Voorbeeld", 300_000);
            PayWithBalance(covered, new DateOnly(2026, month, 15), -100_000, Category.Housing, "Verhuur Voorbeeld", 900_000);
        }

        PayWithBalance(fresh, new DateOnly(2026, 12, 20), -5_000, Category.Groceries, "Markt Voorbeeld", 295_000);
        Session.SetFileDataUpTo(covered.Id, new DateOnly(2026, 12, 20));

        var (model, _) = NewModel(new DateTimeOffset(2026, 12, 21, 12, 0, 0, TimeSpan.Zero));

        // The coverage keeps the covered account live, so the forecast counts it and leaves out
        // nothing, though its own newest payment is over 14 days old.
        Assert.True(model.HasForecast);
        Assert.Contains(
            string.Format(_texts.ForecastAccounts, $"{fresh.DisplayName()}, {covered.DisplayName()}"),
            model.Forecast.More);
        Assert.DoesNotContain("Left out", model.Forecast.More, StringComparison.Ordinal);
    }

    [Fact]
    public void Refresh_WithAStopInMidMonth_AsksToImportFromThatMonthOn()
    {
        var newest = Session.AddAccount(1);
        var stopped = Session.AddAccount(2);
        Session.Pay(newest, new DateOnly(2026, 12, 20), 1000, Category.Income);
        Session.Pay(stopped, new DateOnly(2026, 11, 25), 1000, Category.Income);

        var (model, _) = NewModel(new DateTimeOffset(2026, 12, 24, 12, 0, 0, TimeSpan.Zero));

        // The days after 25 November are already missing, so the line names November, not December.
        var notice = Assert.Single(model.Notices);
        Assert.Equal(string.Format(_texts.AccountStopsAt, stopped.DisplayName(), "25 Nov"), notice.Title);
        Assert.Equal(string.Format(_texts.AccountStopsDetail, "November"), notice.Detail);
    }

    [Fact]
    public void Refresh_WithAStopOnTheLastDayOfAMonth_AsksToImportFromTheNextMonthOn()
    {
        var newest = Session.AddAccount(1);
        var stopped = Session.AddAccount(2);
        Session.Pay(newest, new DateOnly(2026, 12, 20), 1000, Category.Income);
        Session.Pay(stopped, new DateOnly(2026, 11, 30), 1000, Category.Income);

        var (model, _) = NewModel(new DateTimeOffset(2026, 12, 24, 12, 0, 0, TimeSpan.Zero));

        var notice = Assert.Single(model.Notices);
        Assert.Equal(string.Format(_texts.AccountStopsAt, stopped.DisplayName(), "30 Nov"), notice.Title);
        Assert.Equal(string.Format(_texts.AccountStopsDetail, "December"), notice.Detail);
    }

    [Fact]
    public void Refresh_WithANonEuroAccountBehindTheNewest_LeavesItOutOfTheAmberRule()
    {
        var euro = Session.AddAccount(1);
        var usd = new Account { Iban = FakeData.Account(9), Currency = "USD", Owner = AccountOwner.Me, Level = AccountLevel.Everything };
        Session.AddAccount(usd);
        Session.Pay(euro, new DateOnly(2026, 12, 20), 1000, Category.Income);
        Session.Pay(usd, new DateOnly(2026, 11, 1), 1000, Category.Income);

        var (model, _) = NewModel(new DateTimeOffset(2026, 12, 24, 12, 0, 0, TimeSpan.Zero));

        // Only euro accounts count: the dollar account stops seven weeks behind, but shows no
        // amber date and gets no line to look at.
        Assert.False(model.Accounts.Single(row => row.Name == usd.DisplayName()).IsBehind);
        Assert.Empty(model.Notices);
    }

    [Fact]
    public void Refresh_WithANonEuroAccountAsTheNewest_DoesNotMarkTheEuroAccountsAmber()
    {
        var euro = Session.AddAccount(1);
        var usd = new Account { Iban = FakeData.Account(9), Currency = "USD", Owner = AccountOwner.Me, Level = AccountLevel.Everything };
        Session.AddAccount(usd);
        Session.Pay(euro, new DateOnly(2026, 11, 1), 1000, Category.Income);
        Session.Pay(usd, new DateOnly(2026, 12, 20), 1000, Category.Income);

        var (model, _) = NewModel(new DateTimeOffset(2026, 12, 24, 12, 0, 0, TimeSpan.Zero));

        // The dollar account has the newest data, but it does not count: the euro account stays
        // fresh and no line to look at appears.
        Assert.False(model.Accounts.Single(row => row.Name == euro.DisplayName()).IsBehind);
        Assert.Empty(model.Notices);
    }
}
