using System.Globalization;
using NetWorth.App;
using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.Tests;

/// <summary>The Spending screen logic: the month by category, the picked category and twelve months.</summary>
public sealed class SpendingViewModelTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly FakeKeyProtector _protector = new();
    private readonly Texts _texts = Texts.For(Language.English);
    private VaultSession? _session;

    public SpendingViewModelTests()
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
        var filters = new FiltersViewModel(() => Session, () => _texts);
        var model = new SpendingViewModel(() => Session, () => _texts, filters, new FixedClock(2026, 12, 24));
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
        Assert.Equal(["20-11-2026", "04-11-2026"], model.Payments.Select(row => row.Date));
        Assert.Equal("Bakker Voorbeeld", model.Payments[1].Payee);
        Assert.Equal(AmountText.Euros(-10_000, withCents: true), model.Payments[1].Amount);
        Assert.False(model.HasMorePayments);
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

        filters.AccountIndex = filters.AccountNames.ToList().IndexOf(other.Iban);

        Assert.Equal(AmountText.Euros(5_000), model.TotalText);
        Assert.Equal(AmountText.Euros(5_000), model.YearRows[^1].Total);
        Assert.Equal(["08-11-2026"], model.Payments.Select(row => row.Date));
    }

    [Fact]
    public void PeriodFilter_SetsHowManyMonthsTheCategoryChartShows()
    {
        var account = AddThreeMonths();
        Session.Pay(account, new DateOnly(2026, 1, 10), -1_000, Category.Groceries);
        var (model, filters) = NewModel();
        Assert.Equal(11, model.Bars.Count);

        filters.PeriodIndex = 2;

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

        Assert.Equal(string.Format(_texts.PaymentsUpTo, "10-10-2026"), model.DataUpToNote);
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
        filters.PeriodIndex = 2;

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
        var vault = new Vault(_temp.PathTo("data"), _protector);
        _session = DamagedDatabase.ReopenWithTableDamaged(vault, Session, _temp.PathTo("data/networth.db"), "Transactions");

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
}
