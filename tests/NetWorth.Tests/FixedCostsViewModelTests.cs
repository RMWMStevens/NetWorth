using System.Globalization;
using NetWorth.App;
using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.Tests;

/// <summary>The Fixed costs screen and what the overview shows about fixed costs and spikes.</summary>
public sealed class FixedCostsViewModelTests : IDisposable
{
    private readonly Texts _texts = Texts.For(Language.English);
    private readonly FixedClock _clock = new(2026, 12, 8);
    private VaultSession? _session;

    public FixedCostsViewModelTests()
    {
        // The month names follow the culture of the language, like MainViewModel sets it.
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-GB");
    }

    public void Dispose() => _session?.Dispose();

    private VaultSession Session => _session ??= MemoryDatabase.Open();

    // A rent on the 1st and a streaming service on the 17th that went up in October, for 14 months
    // up to November 2026, with a salary. The last payment in the data is 1 December.
    private Account AddFixedCosts(AccountOwner owner = AccountOwner.Me)
    {
        var account = Session.AddAccount(1, owner);
        for (var back = 13; back >= 0; back--)
        {
            var month = new DateOnly(2026, 11, 1).AddMonths(-back);
            Session.Pay(account, month, -100_000, Category.Housing, "Verhuur Voorbeeld");
            Session.Pay(account, month.AddDays(16), back <= 1 ? -1_599 : -1_399, Category.Phone, "Film Voorbeeld");
            Session.Pay(account, month.AddDays(23), 400_000, Category.Income, "Werkgever Voorbeeld");
        }

        Session.Pay(account, new DateOnly(2026, 12, 1), -100_000, Category.Housing, "Verhuur Voorbeeld");
        return account;
    }

    private (FixedCostsViewModel Model, FiltersViewModel Filters) NewModel()
    {
        var filters = new FiltersViewModel(() => Session, () => _texts);
        var model = new FixedCostsViewModel(() => Session, () => _texts, filters, _clock);
        filters.Refresh();
        model.Refresh();
        return (model, filters);
    }

    private OverviewViewModel NewOverview()
    {
        var filters = new FiltersViewModel(() => Session, () => _texts);
        var model = new OverviewViewModel(() => Session, () => _texts, filters, _clock);
        filters.Refresh();
        model.Refresh();
        return model;
    }

    [Fact]
    public void Refresh_ListsTheCostsTheLargestFirst_WithTheirShareAndWhatIsStillToCome()
    {
        var account = AddFixedCosts();

        var (model, _) = NewModel();

        Assert.Equal(["Verhuur Voorbeeld", "Film Voorbeeld"], model.Rows.Select(row => row.Payee));
        Assert.Equal("€ 1.015,99 per month", model.TotalText);
        var film = model.Rows[1];
        Assert.Equal("Rabobank ··0001", film.Account);
        Assert.Equal("17", film.Day);
        Assert.Equal("€ 2,00 more", film.Change);
        Assert.True(film.IsMore);
        Assert.Equal("€ 15,99", film.PerMonth);
        Assert.Equal("€ 192", film.PerYear);
        Assert.Equal("the same", model.Rows[0].Change);
        Assert.Equal("25% of the average income goes to fixed costs.", model.ShareText);
        // The rent of December is paid, so only the streaming service is left.
        Assert.Equal([new UpcomingCostRow("17", "Film Voorbeeld", "-€ 15,99")], model.Upcoming);
    }

    [Fact]
    public void Refresh_OnePersonOfAJointAccount_CountsHalf_AndTheCategoryFilterNarrows()
    {
        AddFixedCosts(AccountOwner.Both);
        var (model, filters) = NewModel();

        filters.PersonIndex = (int)PersonFilter.Me;
        Assert.Equal("€ 508,00 per month", model.TotalText);

        filters.CategoryIndex = filters.CategoryItems.ToList().FindIndex(item => item.Filter == new CategoryFilter(null, Category.Phone));
        Assert.Equal("Film Voorbeeld", Assert.Single(model.Rows).Payee);
        Assert.Equal("€ 8,00 per month", model.TotalText);
    }

    [Fact]
    public void Refresh_AnAccountThatSavesNoPayee_IsSaidOnTheScreen()
    {
        AddFixedCosts();
        Session.AddAccount(2, AccountOwner.Me, AccountLevel.AmountsAndCategories);

        var (model, _) = NewModel();

        Assert.Equal(string.Format(model.Texts.NoPayeeNote, 1), model.NoPayeeNote);
    }

    [Fact]
    public void Refresh_OwnTransfersAndIncome_AreNoFixedCost()
    {
        var account = Session.AddAccount(1);
        for (var back = 0; back < 5; back++)
        {
            var date = new DateOnly(2026, 11, 3).AddMonths(-back);
            Session.Pay(account, date, -20_000, Category.OwnTransfer, "Spaarrekening Voorbeeld");
            Session.Pay(account, date, 400_000, Category.Income, "Werkgever Voorbeeld");
        }

        var (model, _) = NewModel();

        Assert.Empty(model.Rows);
        Assert.True(model.HasPayments);
    }

    [Fact]
    public void Refresh_WithADamagedDataPage_ShowsTheErrorAndNoNumbers()
    {
        AddFixedCosts();
        _session = MemoryDatabase.DamageTable(Session, "Transactions");

        var (model, _) = NewModel();

        Assert.StartsWith(_texts.ErrorUnexpected, model.Error);
        Assert.False(model.HasPayments);
        Assert.False(model.HasNoPayments);
        Assert.Equal("-", model.TotalText);
        Assert.Empty(model.Rows);
        Assert.Empty(model.Upcoming);
    }

    [Fact]
    public void Refresh_WithPaymentsImportedUpToLastMonth_StillSaysWhatIsToCome()
    {
        var account = Session.AddAccount(1);
        for (var back = 0; back < 4; back++)
        {
            Session.Pay(account, new DateOnly(2026, 10, 17).AddMonths(-back), -1_599, Category.Phone, "Film Voorbeeld");
        }

        Session.Pay(account, new DateOnly(2026, 11, 15), -2_500);

        var (model, _) = NewModel();

        Assert.Equal([new UpcomingCostRow("17", "Film Voorbeeld", "-€ 15,99")], model.Upcoming);
    }

    [Fact]
    public void Overview_ShowsTheFixedCosts_ThePriceRiseAndTheCategoryFarAboveUsual()
    {
        var account = AddFixedCosts();
        // Groceries: 100 a month, then 180 in the shown month. Gifts: 20 more, too little to list.
        for (var back = 1; back <= 3; back++)
        {
            Session.Pay(account, new DateOnly(2026, 11, 5).AddMonths(-back), -10_000, Category.Groceries, $"Markt {back}");
            Session.Pay(account, new DateOnly(2026, 11, 6).AddMonths(-back), -2_000, Category.Gifts, $"Cadeau {back}");
        }

        Session.Pay(account, new DateOnly(2026, 11, 5), -18_000, Category.Groceries, "Markt 4");
        Session.Pay(account, new DateOnly(2026, 11, 6), -4_000, Category.Gifts, "Cadeau 4");
        // Transport: 100 more on 1000 a month, more than € 50 but less than a quarter.
        for (var back = 0; back <= 13; back++)
        {
            Session.Pay(account, new DateOnly(2026, 11, 7).AddMonths(-back), back == 0 ? -110_000 : -100_000, Category.Transport, $"Vervoer {back}");
        }

        var model = NewOverview();

        Assert.Equal("€ 1.016", model.FixedCostsText);
        Assert.Equal(
            [new NoticeRow("Film Voorbeeld went up", "€ 13,99 → € 15,99, since October 2026"), model.Notices[^1]],
            model.Notices);
        // The average is over the months the payments reach, so it is not quite 100.
        Assert.Equal("Groceries is higher than usual", model.Notices[1].Title);
        Assert.EndsWith("more than usual in November 2026", model.Notices[1].Detail);
        Assert.Null(model.MoreNoticesText);
    }

    [Fact]
    public void Overview_AFixedCostWhosePaymentsStopBeforeTheFilesCoverage_IsNotCounted()
    {
        var account = Session.AddAccount(1);
        // A monthly cost whose last payment is 2 October. The file covers the account to
        // 20 December, so the cost has stopped: the forecast sees that, and the strip must agree.
        for (var month = 8; month <= 10; month++)
        {
            Session.Pay(account, new DateOnly(2026, month, 2), -100_000, Category.Housing, "Verhuur Voorbeeld");
        }

        Session.SetFileDataUpTo(account.Id, new DateOnly(2026, 12, 20));

        var model = NewOverview();

        Assert.Equal("€ 0", model.FixedCostsText);
    }

    [Fact]
    public void Overview_MorePriceRisesThanItLists_SaysHowManyMore()
    {
        var account = Session.AddAccount(1);
        for (var payee = 1; payee <= 5; payee++)
        {
            for (var back = 13; back >= 0; back--)
            {
                Session.Pay(account, new DateOnly(2026, 11, payee).AddMonths(-back), back == 0 ? -1_000 - payee * 100 : -1_000, Category.Phone, $"Dienst {payee}");
            }
        }

        var model = NewOverview();

        Assert.Equal(["Dienst 5 went up", "Dienst 4 went up"], model.Notices.Select(notice => notice.Title));
        Assert.Equal("More price rises on the Fixed costs screen: 3", model.MoreNoticesText);
    }

    [Theory]
    [InlineData(false, 2)]
    [InlineData(true, 1)]
    public void Overview_ThreeCategoriesFarAboveUsual_ListsOneFewerWhilePaymentsWait(bool waiting, int listed)
    {
        var account = Session.AddAccount(1);
        (Category Category, string Payee)[] spiking = [(Category.Groceries, "Markt"), (Category.Gifts, "Cadeau"), (Category.Transport, "Vervoer")];
        foreach (var (category, payee) in spiking)
        {
            for (var back = 0; back <= 3; back++)
            {
                Session.Pay(account, new DateOnly(2026, 11, 5).AddMonths(-back), back == 0 ? -30_000 : -10_000, category, $"{payee} {back}");
            }
        }

        if (waiting)
        {
            Session.Pay(account, new DateOnly(2026, 11, 6), -100, payee: "Cadeau Nieuw");
        }

        var model = NewOverview();

        Assert.Equal(listed, model.Notices.Count(notice => notice.Title.EndsWith("is higher than usual", StringComparison.Ordinal)));
        Assert.Equal(string.Format(_texts.MoreHigherCategories, 3 - listed), model.MoreNoticesText);
    }
}
