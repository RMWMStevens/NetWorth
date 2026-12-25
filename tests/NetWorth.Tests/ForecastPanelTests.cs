using NetWorth.App;
using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.Tests;

/// <summary>What the overview says about the forecast, under the filters.</summary>
public sealed class ForecastPanelTests : IDisposable
{
    private static readonly DateOnly Today = new(2026, 11, 10);

    private readonly TempFolder _temp = new();
    private readonly Texts _texts = Texts.For(Language.English);
    private readonly VaultSession _session;

    public ForecastPanelTests()
    {
        var vault = new Vault(_temp.PathTo("data"), new FakeKeyProtector());
        vault.Create(RecoveryKey.Generate());
        _session = vault.OpenWithWindowsKey();
    }

    public void Dispose()
    {
        _session.Dispose();
        _temp.Dispose();
    }

    private Account Account(int number, AccountOwner owner = AccountOwner.Me, AccountLevel level = AccountLevel.Everything, DateOnly? upTo = null)
    {
        var account = _session.AddAccount(number, owner, level);
        var date = upTo ?? Today;
        _session.SetMonthlyBalance(new MonthlyBalance
        {
            AccountId = account.Id,
            Month = BalanceSeries.MonthOf(date),
            BalanceDate = date,
            BalanceCents = 100_000,
        });
        return account;
    }

    // On one day of August, September and October, and a small payment that says how far the data goes.
    private void Salary(Account account, int day, DateOnly? upTo = null)
    {
        for (var month = 8; month <= 10; month++)
        {
            _session.Pay(account, new DateOnly(2026, month, day), 300_000, Category.Income, "Werkgever Voorbeeld");
        }

        _session.Pay(account, upTo ?? Today, -100, Category.Groceries, "Kiosk Voorbeeld");
    }

    private ForecastPanel Panel(int person = 0, DateOnly? today = null)
    {
        var now = today ?? Today;
        var filters = new FiltersViewModel(() => _session, () => _texts);
        var model = new OverviewViewModel(() => _session, () => _texts, filters, new FixedClock(now.Year, now.Month, now.Day));
        filters.Refresh();
        filters.PersonIndex = person;
        model.Refresh();
        Assert.Null(model.Error);
        return model.Forecast;
    }

    [Fact]
    public void Text_WithoutASalary_SaysSo()
    {
        var account = Account(1);
        _session.Pay(account, Today, -100);

        var panel = Panel();

        Assert.Equal(_texts.NoSalaryFound, panel.Text);
        Assert.Equal("-", panel.ExpectedText);
    }

    [Fact]
    public void Text_WithPaymentsThatStopBeforeTheSalary_AsksForNewerFiles()
    {
        Salary(Account(1), 24);

        var panel = Panel(today: new DateOnly(2026, 12, 3));

        Assert.Equal(string.Format(_texts.SalaryOverdue, "Werkgever Voorbeeld", "24-11-2026"), panel.Text);
        Assert.Empty(panel.Rows);
    }

    [Fact]
    public void Text_NamesAnAccountLeftOut_AndCountsTheOnesWithoutPayee()
    {
        var old = new DateOnly(2026, 10, 25);
        Salary(Account(1), 24);
        var joint = Account(2, AccountOwner.Both, upTo: old);
        Salary(joint, 20, old);
        Account(3, level: AccountLevel.AmountsAndCategories);

        var panel = Panel();

        Assert.Contains(string.Format(_texts.ForecastAccounts, FakeData.Account(1)), panel.Text, StringComparison.Ordinal);
        Assert.Contains(string.Format(_texts.ForecastLeftOut, FakeData.Account(2)), panel.Text, StringComparison.Ordinal);
        Assert.Contains(string.Format(_texts.ForecastNoPayee, 1), panel.Text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(PersonFilter.Me, "24-11-2026", 1)]
    [InlineData(PersonFilter.Partner, "20-11-2026", 2)]
    public void Text_WithOnePersonPicked_RunsToTheirSalary(PersonFilter person, string date, int number)
    {
        Salary(Account(1), 24);
        Salary(Account(2, AccountOwner.Partner), 20);

        var panel = Panel((int)person);

        Assert.Contains(string.Format(_texts.ForecastSalary, "Werkgever Voorbeeld", date), panel.Text, StringComparison.Ordinal);
        Assert.Contains(string.Format(_texts.ForecastAccounts, FakeData.Account(number)), panel.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Text_WithARegularMovedPayment_CountsItAsStillToComeLikeATransfer()
    {
        var account = Account(1);
        for (var month = 8; month <= 10; month++)
        {
            _session.Pay(account, new DateOnly(2026, month, 24), 300_000, Category.Income, "Werkgever Voorbeeld");
            _session.Pay(account, new DateOnly(2026, month, 15), -50_000, Category.Moved, "Indexfonds Voorbeeld");
        }

        // A last payment that says how far the data goes, without spending.
        _session.Pay(account, Today, 100, Category.Income, "Rente Voorbeeld");

        var panel = Panel();

        // The next move to the platform falls on the 15th, before the salary on the 24th.
        Assert.Contains(
            string.Format(_texts.ForecastToCome, 1, AmountText.Euros(50_000), AmountText.Euros(0)),
            panel.Text,
            StringComparison.Ordinal);
    }
}
