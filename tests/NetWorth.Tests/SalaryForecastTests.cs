using NetWorth.Lib;

namespace NetWorth.Tests;

/// <summary>The expected balance until the next salary, against numbers worked out by hand.</summary>
public sealed class SalaryForecastTests
{
    private const long Current = 1;
    private const long Savings = 2;
    private const long Joint = 3;

    private static readonly DateOnly Today = new(2026, 11, 10);

    private readonly List<ForecastAccount> _accounts = [];
    private readonly List<ForecastPayment> _payments = [];

    private void Account(long id, long balanceCents, DateOnly? upTo = null, double share = 1) =>
        _accounts.Add(new ForecastAccount(id, share, balanceCents, upTo ?? Today, [$"IBAN{id}"]));

    private void Pay(long account, DateOnly date, long cents, string payee, FlowKind? kind = null, string? iban = null) =>
        _payments.Add(new ForecastPayment(
            _payments.Count + 1,
            account,
            new PaymentFields(iban, payee, null, null),
            date,
            cents,
            kind ?? (cents > 0 ? FlowKind.Income : FlowKind.Spending)));

    // On one day of August, September and October.
    private void Monthly(long account, int day, long cents, string payee, FlowKind? kind = null, string? iban = null)
    {
        for (var month = 8; month <= 10; month++)
        {
            Pay(account, new DateOnly(2026, month, day), cents, payee, kind, iban);
        }
    }

    private SalaryForecast Forecast(DateOnly? today = null) => SalaryForecast.Of(_accounts, _payments, today ?? Today);

    private static DateOnly November(int day) => new(2026, 11, day);

    [Fact]
    public void Of_SalaryCostTransferAndSpending_GivesTheHandWorkedBalance()
    {
        Account(Current, 200_000);
        Account(Savings, 900_000);
        Monthly(Current, 24, 300_000, "Werkgever Voorbeeld BV");
        Monthly(Current, 15, -100_000, "Verhuur Voorbeeld");
        Monthly(Current, 20, -20_000, "Spaarrekening", FlowKind.Neither, "IBAN2");
        // Irregular spending of 910 in the 91 days up to today, so 10 a day.
        Pay(Current, new DateOnly(2026, 8, 12), -30_000, "Markt Voorbeeld");
        Pay(Current, new DateOnly(2026, 9, 3), -41_000, "Winkel Voorbeeld");
        Pay(Current, new DateOnly(2026, 10, 28), -20_000, "Slager Voorbeeld");
        Pay(Savings, Today, 100, "Rente");

        var forecast = Forecast();

        Assert.Equal(ForecastStatus.Ready, forecast.Status);
        Assert.Equal(November(24), forecast.SalaryDate);
        // The savings account has no salary and no cost, so it does not count.
        Assert.Equal([Current], forecast.AccountIds);
        Assert.Equal(2, forecast.PaymentsToCome);
        Assert.Equal(120_000, forecast.ToComeCents);
        Assert.Equal(1_000, forecast.UsualPerDayCents);
        Assert.Equal(Today, forecast.Days[0].Date);
        Assert.Equal(200_000, forecast.Days[0].BalanceCents);
        Assert.Equal(196_000, forecast.Days.Single(day => day.Date == November(14)).BalanceCents);
        Assert.Equal(95_000, forecast.Days.Single(day => day.Date == November(15)).BalanceCents);
        Assert.Equal(November(23), forecast.Days[^1].Date);
        // 2.000 - 1.000 rent - 200 to savings - 13 days of 10.
        Assert.Equal(67_000, forecast.ExpectedCents);
    }

    [Fact]
    public void Of_ASecondSalaryAndASmallBenefit_RunsToTheFirstSalary()
    {
        Account(Current, 100_000);
        Account(Joint, 50_000);
        Monthly(Current, 24, 300_000, "Werkgever Voorbeeld BV");
        Monthly(Joint, 23, 200_000, "Stichting Voorbeeld");
        Monthly(Joint, 12, 14_000, "Toeslag Voorbeeld");

        var forecast = Forecast();

        Assert.Equal(November(23), forecast.SalaryDate);
        Assert.Equal(150_000, forecast.ExpectedCents);
    }

    [Theory]
    // Household: 2.000 + 2.000 - 1.000 rent. The move between the two changes nothing.
    [InlineData(1.0, 300_000)]
    // One person: 2.000 + 1.000 - 500 of the rent - 600 moved + 300 of it on the joint account.
    [InlineData(0.5, 220_000)]
    public void Of_ATransferBetweenCountedAccounts_ChangesOnlyWhatTheFilterCounts(double jointShare, long expected)
    {
        Account(Current, 200_000);
        Account(Joint, 200_000, share: jointShare);
        Monthly(Current, 24, 300_000, "Werkgever Voorbeeld BV");
        Monthly(Current, 15, -60_000, "Gezamenlijk", FlowKind.Neither, "IBAN3");
        Monthly(Joint, 18, -100_000, "Verhuur Voorbeeld");

        Assert.Equal(expected, Forecast().ExpectedCents);
    }

    [Fact]
    public void Of_AnAccountWithOldPayments_IsLeftOutAndNamed()
    {
        Account(Current, 100_000);
        Account(Joint, 50_000, upTo: Today.AddDays(-20));
        Monthly(Current, 24, 300_000, "Werkgever Voorbeeld BV");
        Monthly(Joint, 15, -100_000, "Verhuur Voorbeeld");

        var forecast = Forecast();

        Assert.Equal([Current], forecast.AccountIds);
        Assert.Equal([Joint], forecast.LeftOutAccountIds);
        Assert.Equal(100_000, forecast.ExpectedCents);
    }

    // The partner's file stops before their salary on the 2nd, which has arrived by today.
    [Fact]
    public void Of_ASalaryAfterAnOlderFile_IsAdded()
    {
        Account(Current, 100_000);
        Account(Joint, 50_000, upTo: new DateOnly(2026, 10, 30));
        Monthly(Current, 24, 300_000, "Werkgever Voorbeeld BV");
        Monthly(Joint, 2, 250_000, "Stichting Voorbeeld");

        var forecast = Forecast();

        Assert.Equal(November(24), forecast.SalaryDate);
        Assert.Equal(400_000, forecast.ExpectedCents);
    }

    [Fact]
    public void Of_ASalaryAFewDaysLate_IsDueTheDayAfterThePayments()
    {
        Account(Current, 100_000, upTo: November(25));
        Monthly(Current, 24, 300_000, "Werkgever Voorbeeld BV");

        var forecast = Forecast(November(25));

        Assert.Equal(November(26), forecast.SalaryDate);
        Assert.Equal(100_000, forecast.ExpectedCents);
    }

    [Fact]
    public void Of_PaymentsThatStopBeforeTheSalary_AsksForNewerFiles()
    {
        Account(Current, 100_000);
        Monthly(Current, 24, 300_000, "Werkgever Voorbeeld BV");

        var forecast = Forecast(new DateOnly(2026, 12, 3));

        Assert.Equal(ForecastStatus.DataTooOld, forecast.Status);
        Assert.Equal(November(24), forecast.SalaryDate);
        Assert.Empty(forecast.Days);
    }

    [Fact]
    public void Of_NoMoneyInAtAnInterval_GivesNoSalary()
    {
        Account(Current, 100_000);
        Pay(Current, new DateOnly(2026, 10, 24), 300_000, "Werkgever Voorbeeld BV");
        Monthly(Current, 15, -100_000, "Verhuur Voorbeeld");

        Assert.Equal(ForecastStatus.NoSalary, Forecast().Status);
    }

    [Fact]
    public void Of_AYearlyCostDueBeforeTheSalary_IsSubtracted()
    {
        Account(Current, 100_000);
        Monthly(Current, 24, 300_000, "Werkgever Voorbeeld BV");
        Pay(Current, new DateOnly(2024, 11, 20), -40_000, "Gemeente Voorbeeldstad");
        Pay(Current, new DateOnly(2025, 11, 20), -40_000, "Gemeente Voorbeeldstad");

        var forecast = Forecast();

        Assert.Equal(60_000, forecast.ExpectedCents);
    }
}
