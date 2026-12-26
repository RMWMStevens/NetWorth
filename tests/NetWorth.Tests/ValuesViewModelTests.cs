using System.Globalization;
using NetWorth.App;
using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.Tests;

/// <summary>
/// The Values screen logic: saving and removing a typed value, the balances on 1 January, and the
/// typed values in the net worth of the overview.
/// </summary>
public sealed class ValuesViewModelTests : IDisposable
{
    private readonly Texts _texts = Texts.For(Language.English);
    private readonly FixedClock _clock = new(2026, 3, 15);
    private readonly VaultSession _session;
    private readonly FiltersViewModel _filters;

    public ValuesViewModelTests()
    {
        // Dates follow the culture of the language, like MainViewModel sets it.
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-GB");
        _session = MemoryDatabase.Open();
        _filters = new FiltersViewModel(() => _session, () => _texts);
    }

    public void Dispose() => _session.Dispose();

    private ValuesViewModel NewModel()
    {
        var model = new ValuesViewModel(() => _session, () => _texts, _filters, _clock);
        model.Refresh();
        return model;
    }

    private static void Type(ValuesViewModel model, HandValueKind kind, AccountOwner owner, string date, string value)
    {
        model.KindIndex = (int)kind;
        model.OwnerIndex = (int)owner;
        model.DateInput = date;
        model.ValueInput = value;
        model.Save();
    }

    private void Balance(Account account, DateOnly date, long cents) =>
        _session.AddTransaction(new Transaction
        {
            AccountId = account.Id,
            DedupKey = Guid.NewGuid().ToString("N"),
            ContentHash = "made-up",
            BookingDate = date,
            AmountCents = 0,
            BalanceAfterCents = cents,
            Volgnr = "1",
        });

    [Fact]
    public void Save_TheSameDateOverwrites_AndRemoveBringsTheOneBeforeBack()
    {
        var model = NewModel();
        Type(model, HandValueKind.House, AccountOwner.Both, "1-1-2025", "400.000");
        Type(model, HandValueKind.House, AccountOwner.Both, "1-3-2026", "410.000");
        Type(model, HandValueKind.House, AccountOwner.Both, "01-03-2026", "412.000");

        Assert.Equal(_texts.SavedNote, model.Message);
        Assert.Equal("", model.ValueInput);
        var row = Assert.Single(model.Rows);
        Assert.Equal(("1 Mar", "€ 412.000,00", _texts.Yes), (row.Date, row.Value, row.InNetWorth));

        model.Selected = row;
        model.Remove();

        Assert.Equal("1 Jan 2025", Assert.Single(model.Rows).Date);
    }

    [Theory]
    [InlineData("16-3-2026", "100")]
    [InlineData("2026-01-01", "100")]
    [InlineData("1-1-2026", "1234.50")]
    public void Save_AFutureDateOrAnUnreadableInput_SavesNothing(string date, string value)
    {
        var model = NewModel();

        Type(model, HandValueKind.Investments, AccountOwner.Me, date, value);

        Assert.True(model.HasMessage);
        Assert.NotEqual(_texts.SavedNote, model.Message);
        Assert.Empty(_session.ListHandValues());
    }

    [Fact]
    public void January_ShowsTheBalanceAtTheEndOfDecember_AndTheTypedInvestments()
    {
        var account = _session.AddAccount(1);
        Balance(account, new DateOnly(2025, 12, 20), 150_000);
        Balance(account, new DateOnly(2026, 2, 1), 990_000);
        var late = _session.AddAccount(2, AccountOwner.Partner);
        Balance(late, new DateOnly(2026, 1, 5), 500_000);
        var model = NewModel();
        Type(model, HandValueKind.Investments, AccountOwner.Me, "31-12-2025", "1.000");
        Type(model, HandValueKind.Investments, AccountOwner.Me, "1-3-2026", "9.000");
        Type(model, HandValueKind.House, AccountOwner.Me, "31-12-2025", "400.000");

        Assert.Equal("Balances on 1 January 2026", model.JanuaryTitle);
        Assert.Equal(
            [
                new JanuaryRow("Rabobank ··0001", _texts.OwnerMe, "", "€ 1.500,00"),
                new JanuaryRow("Rabobank ··0002",_texts.OwnerPartner, "", "-"),
                new JanuaryRow(_texts.ValueInvestments, _texts.OwnerMe, "", "€ 1.000,00"),
            ],
            model.JanuaryRows);
        Assert.Equal("€ 2.500,00", model.JanuaryTotal);
        Assert.True(model.HasUnknownBalance);
    }

    [Fact]
    public void January_WithTheFilesCoveragePastDecember_ShowsNoDate()
    {
        var account = _session.AddAccount(1);
        Balance(account, new DateOnly(2025, 12, 20), 150_000);
        _session.SetFileDataUpTo(account.Id, new DateOnly(2026, 6, 1));

        var model = NewModel();

        // The newest row is 20 December 2025, but the file covers the account past 31 December,
        // so the balance on 1 January 2026 is not old and the row shows no date.
        Assert.Equal(
            [new JanuaryRow("Rabobank ··0001", _texts.OwnerMe, "", "€ 1.500,00")],
            model.JanuaryRows);
    }

    [Fact]
    public void Save_Savings_CountsInNetWorthAndOnJanuary()
    {
        var model = NewModel();

        Type(model, HandValueKind.Savings, AccountOwner.Partner, "31-12-2025", "2.000");

        Assert.Equal(_texts.ValueSavings, Assert.Single(model.Rows).What);
        Assert.Equal(_texts.Yes, model.Rows[0].InNetWorth);
        Assert.Equal([new JanuaryRow(_texts.ValueSavings, _texts.OwnerPartner, "", "€ 2.000,00")], model.JanuaryRows);
        Assert.Equal("€ 2.000,00", model.JanuaryTotal);
    }

    [Fact]
    public void Refresh_InvestmentsDatedOneJanuary_OffersThatYear()
    {
        var model = NewModel();

        Type(model, HandValueKind.Investments, AccountOwner.Me, "1-1-2025", "1.000");

        Assert.Equal(["2026", "2025"], model.YearNames);
    }

    [Fact]
    public void Refresh_WithAPersonOrAnAccountPicked_FiltersTheBalancesOnJanuary()
    {
        var mine = _session.AddAccount(1);
        Balance(mine, new DateOnly(2025, 12, 20), 100_000);
        var joint = _session.AddAccount(2, AccountOwner.Both);
        Balance(joint, new DateOnly(2025, 12, 20), 200_000);
        var model = NewModel();
        Type(model, HandValueKind.Investments, AccountOwner.Both, "31-12-2025", "1.000");
        _filters.Refresh();

        _filters.PersonIndex = (int)PersonFilter.Me;

        Assert.Equal(["€ 1.000,00", "€ 1.000,00", "€ 500,00"], model.JanuaryRows.Select(row => row.Balance));
        Assert.Equal("€ 2.500,00", model.JanuaryTotal);

        _filters.AccountIndex = 2;

        Assert.Equal("Rabobank ··0002", Assert.Single(model.JanuaryRows).Name);
        Assert.Equal("€ 1.000,00", model.JanuaryTotal);
    }

    [Fact]
    public void Refresh_WithOnePersonPicked_TakesTheShareOfAJointValue()
    {
        var model = NewModel();
        Type(model, HandValueKind.Mortgage, AccountOwner.Both, "1-1-2026", "250.000");

        _filters.PersonIndex = (int)PersonFilter.Me;

        Assert.Equal("-€ 125.000,00", Assert.Single(model.Rows).Value);
    }

    [Fact]
    public void Overview_CountsTheTypedValues_ButNoPensionAndNoneWithAPickedAccount()
    {
        var account = _session.AddAccount(1);
        Balance(account, new DateOnly(2026, 3, 1), 1_000_000);
        var model = NewModel();
        Type(model, HandValueKind.House, AccountOwner.Both, "1-1-2026", "400.000");
        Type(model, HandValueKind.Mortgage, AccountOwner.Both, "1-1-2026", "250.000");
        Type(model, HandValueKind.Pension, AccountOwner.Me, "1-1-2026", "12.000");
        var overview = new OverviewViewModel(() => _session, () => _texts, _filters, _clock);
        _filters.Refresh();

        overview.Refresh();

        Assert.Equal(AmountText.Euros(16_000_000), overview.NetWorthText);
        Assert.Equal(["Rabobank ··0001", _texts.HouseMinusMortgage], overview.Accounts.Select(row => row.Name));
        Assert.Equal(AmountText.Euros(15_000_000, withCents: true), overview.Accounts[1].Balance);

        _filters.AccountIndex = 1;

        Assert.Equal(AmountText.Euros(1_000_000), overview.NetWorthText);
        Assert.Single(overview.Accounts);
    }
}
