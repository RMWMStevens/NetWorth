using System.Globalization;
using NetWorth.App;
using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.Tests;

/// <summary>The Spending screen logic: the month by category, the picked category and twelve months.</summary>
public sealed class SpendingViewModelTests : IDisposable
{
    private readonly Texts _texts = Texts.For(Language.English);
    private VaultSession? _session;

    public SpendingViewModelTests()
    {
        // The month labels follow the culture of the language, like MainViewModel sets it.
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-GB");
    }

    public void Dispose() => _session?.Dispose();

    private VaultSession Session => _session ??= MemoryDatabase.Open();

    // The shown month is November 2026. The first payment is in September, so the average is over
    // September and October: groceries (200 + 230) / 2 = 215.
    private Account AddThreeMonths(AccountOwner owner = AccountOwner.Me)
    {
        var account = Session.AddAccount(1, owner);
        Session.Pay(account, new DateOnly(2026, 9, 10), -20_000, Category.Groceries);
        Session.Pay(account, new DateOnly(2026, 10, 10), -23_000, Category.Groceries);
        Session.Pay(account, new DateOnly(2026, 11, 4), -10_000, Category.Groceries, "Bakker Voorbeeld");
        Session.Pay(account, new DateOnly(2026, 11, 20), -7_000, Category.Groceries);
        Session.Pay(account, new DateOnly(2026, 11, 1), -90_000, Category.Housing);
        Session.Pay(account, new DateOnly(2026, 11, 25), 300_000, Category.Income);
        return account;
    }

    private (SpendingViewModel Model, FiltersViewModel Filters) NewModel()
    {
        var clock = new FixedClock(2026, 12, 24);
        var filters = new FiltersViewModel(() => Session, () => _texts, clock);
        var model = new SpendingViewModel(() => Session, () => _texts, filters, clock);
        filters.Refresh();
        model.Refresh();
        return (model, filters);
    }

    private static void Pick(FiltersViewModel filters, CategoryFilter filter) =>
        filters.CategoryIndex = filters.CategoryItems.ToList().FindIndex(item => item.Filter == filter);

    private static CategorySpendingRow RowOf(SpendingViewModel model, Category? category) =>
        model.Rows.Single(row => row.Category == category);

    [Fact]
    public void Refresh_ShowsTheLastFullMonthByCategory_AgainstTheAverage()
    {
        AddThreeMonths();

        var (model, _) = NewModel();

        Assert.Equal("Spending in November 2026", model.Title);
        Assert.Equal(AmountText.Euros(107_000), model.TotalText);
        Assert.Equal(Category.Housing, model.Rows[0].Category);
        var groceries = RowOf(model, Category.Groceries);
        Assert.Equal(AmountText.Euros(17_000), groceries.Amount);
        Assert.Equal(string.Format(_texts.LessThanUsual, AmountText.Euros(4_500)), groceries.Difference);
        Assert.True(groceries.IsLess);
        Assert.Equal(string.Format(_texts.MoreThanUsual, AmountText.Euros(90_000)), RowOf(model, Category.Housing).Difference);
        Assert.Equal(_texts.AsUsual, RowOf(model, Category.Transport).Difference);
        // Nothing without a category in the twelve months, so no row for it.
        Assert.DoesNotContain(model.Rows, row => row.Category is null);
        // The bar of the largest value is full.
        Assert.Equal(1, model.Rows[0].NowPart);
    }

    [Fact]
    public void Selected_ShowsTheCategoryPerMonthAndItsPayments_AndIsKept()
    {
        AddThreeMonths();
        var (model, _) = NewModel();
        Assert.Equal(Category.Housing, model.Selected!.Category);

        model.Selected = RowOf(model, Category.Groceries);
        model.Refresh();

        Assert.Equal(Category.Groceries, model.Selected!.Category);
        Assert.Equal(string.Format(_texts.CategoryPerMonth, _texts.CategoryGroceries), model.DetailTitle);
        // September to November: the months before the first payment are left out.
        Assert.Equal([new MonthBar("2026-09", 20_000), new MonthBar("2026-10", 23_000), new MonthBar("2026-11", 17_000)], model.Bars);
        // The line is the average the table holds November against: September and October.
        Assert.Equal(21_500, model.AverageCents);
        Assert.Equal(["20 Nov", "4 Nov"], model.Payments.Select(row => row.Date));
        Assert.Equal("Bakker Voorbeeld", model.Payments[1].Payee);
        Assert.Equal(AmountText.Euros(-10_000, withCents: true), model.Payments[1].Amount);
        Assert.False(model.HasMorePayments);
    }

    [Fact]
    public void PickerIndex_MarksThePickedRowAndKeepsItOverARefresh()
    {
        AddThreeMonths();
        var (model, _) = NewModel();

        model.PickerIndex = 1;

        Assert.Equal(model.Rows[1].Category, model.Selected?.Category);
        Assert.True(model.Rows[1].IsPicked);
        Assert.Equal(1, model.Rows.Count(row => row.IsPicked));

        model.Refresh();

        Assert.Equal(1, model.PickerIndex);
        Assert.True(model.Rows[1].IsPicked);
        Assert.Equal(1, model.Rows.Count(row => row.IsPicked));
    }

    [Fact]
    public void Payments_BeyondEight_AreCountedInANote()
    {
        var account = Session.AddAccount(1);
        for (var day = 1; day <= 11; day++)
        {
            Session.Pay(account, new DateOnly(2026, 11, day), -1_000, Category.Groceries);
        }

        var (model, _) = NewModel();

        Assert.Equal(8, model.Payments.Count);
        Assert.Equal(string.Format(_texts.MorePayments, 3), model.MorePaymentsText);
    }

    [Fact]
    public void YearRows_HoldTwelveMonthsPerCategory_AndATotalRow()
    {
        AddThreeMonths();

        var (model, _) = NewModel();

        Assert.Equal(12, model.YearHeaders.Count);
        var groceries = model.YearRows.Single(row => row.Name == _texts.CategoryGroceries);
        Assert.Equal(12, groceries.Cells.Count);
        Assert.Equal(AmountText.Euros(17_000), groceries.Cells[11]);
        Assert.Equal(AmountText.Euros(20_000), groceries.Cells[9]);
        // August is before the first payment: no data, not zero.
        Assert.Equal("-", groceries.Cells[8]);
        Assert.Equal(AmountText.Euros(60_000), groceries.Total);
        var total = model.YearRows[^1];
        Assert.True(total.IsTotal);
        Assert.Equal(AmountText.Euros(150_000), total.Total);
    }

    [Fact]
    public void CategoryFilter_NarrowsTheRowsAndTheTotals()
    {
        var account = AddThreeMonths();
        Session.Pay(account, new DateOnly(2026, 11, 8), -5_000);
        var (model, filters) = NewModel();
        Assert.Equal(AmountText.Euros(5_000), RowOf(model, null).Amount);
        Assert.Equal(_texts.NoCategory, RowOf(model, null).Name);

        Pick(filters, new CategoryFilter(CategoryGroup.HouseholdCosts, null));

        Assert.Equal([Category.Groceries, Category.Leisure, Category.Transport], model.Rows.Select(row => row.Category!.Value).Order());
        Assert.Equal(AmountText.Euros(17_000), model.TotalText);
        Assert.Equal(AmountText.Euros(17_000), model.YearRows[^1].Cells[11]);
        Assert.Equal(Category.Groceries, model.Selected!.Category);
    }

    [Fact]
    public void PersonFilter_CountsAShareOfAJointAccount()
    {
        AddThreeMonths(AccountOwner.Both);
        var (model, filters) = NewModel();

        filters.PersonIndex = (int)PersonFilter.Me;

        Assert.Equal(AmountText.Euros(53_500), model.TotalText);
    }

    [Fact]
    public void BalancesOnlyAccounts_AreNamedAsNotCounted()
    {
        AddThreeMonths();
        Session.AddAccount(2, level: AccountLevel.BalancesOnly);

        var (model, _) = NewModel();

        Assert.Equal(string.Format(_texts.BalancesOnlyNote, 1), model.BalancesOnlyNote);
    }

    [Fact]
    public void AccountFilter_CountsOnlyThatAccount()
    {
        AddThreeMonths();
        var other = Session.AddAccount(2);
        Session.Pay(other, new DateOnly(2026, 11, 8), -5_000, Category.Groceries);
        var (model, filters) = NewModel();
        Assert.Equal(AmountText.Euros(112_000), model.TotalText);

        filters.AccountIndex = filters.AccountNames.ToList().IndexOf(other.DisplayName());

        Assert.Equal(AmountText.Euros(5_000), model.TotalText);
        Assert.Equal(AmountText.Euros(5_000), model.YearRows[^1].Total);
        Assert.Equal(["8 Nov"], model.Payments.Select(row => row.Date));
    }

    [Fact]
    public void PeriodFilter_SetsHowManyMonthsTheCategoryChartShows()
    {
        var account = AddThreeMonths();
        Session.Pay(account, new DateOnly(2026, 1, 10), -1_000, Category.Groceries);
        var (model, filters) = NewModel();
        Assert.Equal(11, model.Bars.Count);

        filters.PeriodIndex = 1;

        Assert.Equal(6, model.Bars.Count);
        Assert.Equal("2026-06", model.Bars[0].Month);
    }

    [Fact]
    public void PaymentsInAnotherCurrency_StayOutOfTheTotals()
    {
        AddThreeMonths();
        var dollars = new Account { Iban = FakeData.Account(3), Currency = "USD", Owner = AccountOwner.Me, Level = AccountLevel.Everything };
        Session.AddAccount(dollars);
        Session.Pay(dollars, new DateOnly(2026, 11, 8), -99_000, Category.Groceries);

        var (model, _) = NewModel();

        Assert.Equal(AmountText.Euros(107_000), model.TotalText);
    }

    [Fact]
    public void Refresh_WhenThePaymentsStopBeforeTheMonth_ShowsDashesAndHowFarTheyGo()
    {
        var account = Session.AddAccount(1);
        Session.Pay(account, new DateOnly(2026, 10, 10), -23_000, Category.Groceries);

        var (model, _) = NewModel();

        Assert.Equal(string.Format(_texts.PaymentsUpTo, "10 Oct"), model.DataUpToNote);
        Assert.Equal("-", model.TotalText);
        var groceries = RowOf(model, Category.Groceries);
        Assert.Equal("-", groceries.Amount);
        Assert.Equal("-", groceries.Difference);
        Assert.Equal("-", model.YearRows[^1].Cells[11]);
        Assert.Equal(AmountText.Euros(23_000), model.YearRows[^1].Cells[10]);
    }

    [Fact]
    public void Refresh_WithPaymentsInTheShownMonthOnly_HasNoAverageLine()
    {
        var account = Session.AddAccount(1);
        Session.Pay(account, new DateOnly(2026, 11, 10), -23_000, Category.Groceries);

        var (model, _) = NewModel();

        Assert.Single(model.Bars);
        Assert.Null(model.AverageCents);
        Assert.False(model.HasAverage);
    }

    [Fact]
    public void Refresh_WhenThePeriodHasNoMonthWithData_HasNoAverageLine()
    {
        var account = Session.AddAccount(1);
        Session.Pay(account, new DateOnly(2026, 3, 10), -23_000, Category.Groceries);
        var (model, filters) = NewModel();

        // The last 6 months start in June, after the newest payment; the average still has March.
        filters.PeriodIndex = 1;

        Assert.Empty(model.Bars);
        Assert.NotNull(model.AverageCents);
        Assert.False(model.HasAverage);
    }

    [Fact]
    public void Refresh_WithPaymentsAfterTheShownMonthOnly_HasNoYearTotal()
    {
        var account = Session.AddAccount(1);
        Session.Pay(account, new DateOnly(2026, 12, 10), -23_000, Category.Groceries);

        var (model, _) = NewModel();

        Assert.Equal("-", model.YearRows[^1].Total);
    }

    [Fact]
    public void ToggleTable_ShowsAndHidesTheTableOfTheCategory()
    {
        AddThreeMonths();
        var (model, _) = NewModel();

        model.ToggleTable();

        Assert.True(model.IsTableVisible);
        Assert.Equal(_texts.HideTable, model.TableButtonText);
        Assert.Equal(3, model.DetailMonths.Count);
        model.ToggleTable();
        Assert.False(model.IsTableVisible);
    }

    [Fact]
    public void Refresh_WithADamagedDataPage_ShowsTheErrorAndNoNumbers()
    {
        AddThreeMonths();
        _session = MemoryDatabase.DamageTable(Session, "Transactions");

        var (model, _) = NewModel();

        Assert.StartsWith(_texts.ErrorUnexpected, model.Error);
        Assert.False(model.HasPayments);
        Assert.False(model.HasNoPayments);
        Assert.Equal("-", model.TotalText);
        Assert.Empty(model.Rows);
    }

    [Fact]
    public void Refresh_WithoutPayments_ShowsNoNumbers()
    {
        var (model, _) = NewModel();

        Assert.False(model.HasPayments);
        Assert.True(model.HasNoPayments);
        Assert.Empty(model.Rows);
        Assert.Empty(model.YearRows);
        Assert.Null(model.Selected);
    }

    [Fact]
    public void MovedRows_ShowPerPlatformWhatWentOutAndCameBack_AndAreHiddenWithoutOne()
    {
        var (empty, _) = NewModel();
        Assert.False(empty.HasMoved);
        Assert.Empty(empty.MovedRows);

        var account = Session.AddAccount(1);
        // November: 300 out to the index fund, 150 out to the crypto exchange, 200 back from it.
        Session.Pay(account, new DateOnly(2026, 11, 5), -30_000, Category.Moved, "Indexfonds Voorbeeld");
        Session.Pay(account, new DateOnly(2026, 11, 8), -15_000, Category.Moved, "Cryptobeurs Voorbeeld");
        Session.Pay(account, new DateOnly(2026, 11, 20), 20_000, Category.Moved, "Cryptobeurs Voorbeeld");
        // January is inside the twelve months, August 2025 only inside all payments.
        Session.Pay(account, new DateOnly(2026, 1, 5), -36_000, Category.Moved, "Indexfonds Voorbeeld");
        Session.Pay(account, new DateOnly(2025, 8, 5), -90_000, Category.Moved, "Indexfonds Voorbeeld");

        var (model, _) = NewModel();

        Assert.True(model.HasMoved);
        Assert.Equal(3, model.MovedRows.Count);
        var crypto = model.MovedRows[0];
        Assert.Equal("Cryptobeurs Voorbeeld", crypto.Platform);
        Assert.Equal(AmountText.Euros(15_000), crypto.MonthOut);
        Assert.Equal(AmountText.Euros(15_000), crypto.YearOut);
        Assert.Equal(AmountText.Euros(20_000), crypto.YearBack);
        Assert.Equal(AmountText.Euros(15_000), crypto.AllOut);
        Assert.Equal(AmountText.Euros(20_000), crypto.AllBack);
        var fund = model.MovedRows[1];
        Assert.Equal("Indexfonds Voorbeeld", fund.Platform);
        Assert.Equal(AmountText.Euros(30_000), fund.MonthOut);
        Assert.Equal(AmountText.Euros(66_000), fund.YearOut);
        Assert.Equal(AmountText.Euros(0), fund.YearBack);
        Assert.Equal(AmountText.Euros(156_000), fund.AllOut);
        // Out and back never subtract: the total holds both sides next to each other.
        var total = model.MovedRows[2];
        Assert.Equal(_texts.Total, total.Platform);
        Assert.True(total.IsTotal);
        Assert.Equal(AmountText.Euros(45_000), total.MonthOut);
        Assert.Equal(AmountText.Euros(81_000), total.YearOut);
        Assert.Equal(AmountText.Euros(20_000), total.YearBack);
        Assert.Equal(AmountText.Euros(171_000), total.AllOut);
        Assert.Equal(AmountText.Euros(20_000), total.AllBack);
    }

    [Fact]
    public void MovedRows_NameThePlatformByTheKeywordRuleElseThePayee()
    {
        var account = Session.AddAccount(1);
        Session.AddOrUpdateRule(account.Id, RuleKind.Keyword, "Cryptobeurs Voorbeeld storting", Category.Moved);
        Session.Pay(account, new DateOnly(2026, 11, 5), -30_000, null, "Stichting Betaaldienst Voorbeeld", description: "84120077 Cryptobeurs Voorbeeld storting 9F2C");
        Session.Pay(account, new DateOnly(2026, 11, 6), -15_000, Category.Moved, "Indexfonds Voorbeeld");
        Session.Pay(account, new DateOnly(2026, 11, 7), -10_000, Category.Moved, null);

        var (model, _) = NewModel();

        Assert.Equal(
            ["Cryptobeurs Voorbeeld storting", "Indexfonds Voorbeeld", _texts.NoPayeeSaved, _texts.Total],
            model.MovedRows.Select(row => row.Platform).ToList());
    }

    [Fact]
    public void MovedRows_WithTwoSpellingsOfAPlatform_AreOneRowWithADashForAMonthNotReached()
    {
        var account = Session.AddAccount(1);
        Session.Pay(account, new DateOnly(2026, 9, 5), -30_000, Category.Moved, "Beurs Voorbeeld via Mollie");
        Session.Pay(account, new DateOnly(2026, 9, 20), 10_000, Category.Moved, "BEURS VOORBEELD");

        var (model, _) = NewModel();

        var row = model.MovedRows[0];
        Assert.Equal(2, model.MovedRows.Count);
        Assert.Equal("Beurs Voorbeeld", row.Platform, ignoreCase: true);
        Assert.Equal("-", row.MonthOut);
        Assert.Equal(AmountText.Euros(30_000), row.YearOut);
        Assert.Equal(AmountText.Euros(10_000), row.YearBack);
    }
}
