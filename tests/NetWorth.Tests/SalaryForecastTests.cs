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
    public void Of_PaymentsOfAnAccountThatIsNotGiven_AreIgnored()
    {
        Account(Current, 100_000);
        Monthly(Current, 24, 300_000, "Werkgever Voorbeeld BV");
        Monthly(Joint, 15, -100_000, "Verhuur Voorbeeld");

        Assert.Equal(100_000, Forecast().ExpectedCents);
    }

    // Holiday pay in May makes that salary 1.6 times the usual one.
    [Theory]
    [InlineData(5, 25, 6, 24)]
    [InlineData(6, 5, 6, 24)]
    [InlineData(7, 30, 8, 24)]
    public void Of_HolidayPayInTheSalary_KeepsTheForecast(int month, int day, int salaryMonth, int salaryDay)
    {
        var upTo = new DateOnly(2026, month, day);
        Account(Current, 100_000, upTo: upTo);
        for (var paid = 1; new DateOnly(2026, paid, 24) <= upTo; paid++)
        {
            Pay(Current, new DateOnly(2026, paid, 24), paid == 5 ? 480_000 : 300_000, "Werkgever Voorbeeld BV");
        }

        var forecast = Forecast(upTo);

        Assert.Equal(ForecastStatus.Ready, forecast.Status);
        Assert.Equal(new DateOnly(2026, salaryMonth, salaryDay), forecast.SalaryDate);
    }

    // The salary account is left out: the benefit on the other one is still no salary.
    [Fact]
    public void Of_ASmallBenefitNextToAnOldSalaryAccount_GivesNoSalary()
    {
        Account(Current, 100_000, upTo: new DateOnly(2026, 10, 24));
        Account(Joint, 50_000);
        Monthly(Current, 24, 300_000, "Werkgever Voorbeeld BV");
        Monthly(Joint, 12, 14_000, "Toeslag Voorbeeld");

        var forecast = Forecast();

        Assert.Equal(ForecastStatus.NoSalary, forecast.Status);
        Assert.Equal([Current], forecast.LeftOutAccountIds);
    }

    // 600 moved on 5 November: the household has it, whichever of the two files is older.
    [Theory]
    [InlineData(10, 1, 200_000, 200_000)]
    [InlineData(1, 10, 260_000, 260_000)]
    public void Of_ATransferBetweenAccountsWithFilesOfOtherDates_IsNotLost(int currentUpTo, int jointUpTo, long current, long joint)
    {
        Account(Current, current, upTo: November(currentUpTo));
        Account(Joint, joint, upTo: November(jointUpTo));
        Monthly(Current, 24, 300_000, "Werkgever Voorbeeld BV");
        Monthly(Current, 5, -60_000, "Gezamenlijk", FlowKind.Neither, "IBAN3");
        if (currentUpTo >= 5)
        {
            Pay(Current, November(5), -60_000, "Gezamenlijk", FlowKind.Neither, "IBAN3");
        }

        Monthly(Joint, 28, -100_000, "Verhuur Voorbeeld");

        Assert.Equal(460_000, Forecast().ExpectedCents);
    }

    // Paid on 19 December, before the holidays; the January salary is not in yet on the 23rd.
    [Fact]
    public void Of_ASalaryLaterThanThePaymentBefore_IsStillDue()
    {
        var upTo = new DateOnly(2027, 1, 23);
        Account(Current, 100_000, upTo: upTo);
        Pay(Current, new DateOnly(2026, 9, 24), 300_000, "Werkgever Voorbeeld BV");
        Pay(Current, new DateOnly(2026, 10, 24), 300_000, "Werkgever Voorbeeld BV");
        Pay(Current, November(24), 300_000, "Werkgever Voorbeeld BV");
        Pay(Current, new DateOnly(2026, 12, 19), 300_000, "Werkgever Voorbeeld BV");

        var forecast = Forecast(upTo);

        Assert.Equal(new DateOnly(2027, 1, 24), forecast.SalaryDate);
    }

    // Another file runs a few days further than the one with the late salary.
    [Theory]
    [InlineData(22)]
    [InlineData(24)]
    public void Of_ALateSalaryInAFileBehindAnother_IsStillDue(int upTo)
    {
        var newest = new DateOnly(2027, 1, 27);
        Account(Current, 100_000, upTo: new DateOnly(2027, 1, upTo));
        Account(Savings, 900_000, upTo: newest);
        Pay(Current, new DateOnly(2026, 9, 24), 300_000, "Werkgever Voorbeeld BV");
        Pay(Current, new DateOnly(2026, 10, 24), 300_000, "Werkgever Voorbeeld BV");
        Pay(Current, November(24), 300_000, "Werkgever Voorbeeld BV");
        Pay(Current, new DateOnly(2026, 12, 19), 300_000, "Werkgever Voorbeeld BV");
        Pay(Savings, newest, 100, "Rente");

        var forecast = Forecast(newest);

        Assert.Equal(new DateOnly(2027, 1, 28), forecast.SalaryDate);
        Assert.Equal(100_000, forecast.ExpectedCents);
    }

    [Fact]
    public void Of_TheSalaryOfAnAccountNoLongerUsed_DoesNotHideTheCurrentOne()
    {
        Account(Current, 100_000);
        Account(Joint, 0, upTo: new DateOnly(2025, 3, 30));
        Monthly(Current, 24, 240_000, "Werkgever Voorbeeld BV");
        for (var month = 1; month <= 3; month++)
        {
            Pay(Joint, new DateOnly(2025, month, 24), 500_000, "Stichting Voorbeeld");
        }

        Assert.Equal(November(24), Forecast().SalaryDate);
    }

    // A bonus on its own, four days after the salary.
    [Fact]
    public void Of_ALargePaymentNextToTheSalary_DoesNotMoveTheSalaryDay()
    {
        var upTo = new DateOnly(2027, 1, 10);
        Account(Current, 100_000, upTo: upTo);
        Pay(Current, new DateOnly(2026, 9, 24), 300_000, "Werkgever Voorbeeld BV");
        Pay(Current, new DateOnly(2026, 10, 24), 300_000, "Werkgever Voorbeeld BV");
        Pay(Current, November(24), 300_000, "Werkgever Voorbeeld BV");
        Pay(Current, new DateOnly(2026, 12, 24), 300_000, "Werkgever Voorbeeld BV");
        Pay(Current, new DateOnly(2026, 12, 28), 600_000, "Werkgever Voorbeeld BV");

        Assert.Equal(new DateOnly(2027, 1, 24), Forecast(upTo).SalaryDate);
    }

    // Holiday pay in May, with the payer's name in capitals that month.
    [Fact]
    public void Of_APayerWrittenInCapitals_IsTheSamePayer()
    {
        var upTo = new DateOnly(2026, 6, 5);
        Account(Current, 100_000, upTo: upTo);
        for (var month = 1; month <= 4; month++)
        {
            Pay(Current, new DateOnly(2026, month, 24), 300_000, "Werkgever Voorbeeld BV");
        }

        Pay(Current, new DateOnly(2026, 5, 24), 480_000, "WERKGEVER VOORBEELD BV");

        Assert.Equal(new DateOnly(2026, 6, 24), Forecast(upTo).SalaryDate);
    }

    // 500 from savings reached the current account after its file stops.
    [Fact]
    public void Of_ATransferFromAnAccountThatDoesNotCount_IsAddedWhenTheReceiverMissesIt()
    {
        Account(Current, 10_000, upTo: November(1));
        Account(Savings, 900_000);
        Monthly(Current, 24, 300_000, "Werkgever Voorbeeld BV");
        Pay(Savings, November(5), -50_000, "Betaalrekening", FlowKind.Neither, "IBAN1");

        Assert.Equal(60_000, Forecast().ExpectedCents);
    }

    private void Salaries(params (int Month, int Day, long Cents)[] paid)
    {
        foreach (var (month, day, cents) in paid)
        {
            // Months past December are in the next year.
            Pay(Current, new DateOnly(2026, 1, day).AddMonths(month - 1), cents, "Werkgever Voorbeeld BV");
        }
    }

    private DateOnly NextSalary(DateOnly upTo)
    {
        Account(Current, 100_000, upTo: upTo);
        var forecast = Forecast(upTo);
        Assert.Equal(ForecastStatus.Ready, forecast.Status);
        return forecast.SalaryDate;
    }

    [Fact]
    public void Of_MoneyOnTopEarlierInTheMonthOfTheHolidayPay_KeepsTheSalary()
    {
        Salaries((1, 24, 300_000), (2, 24, 300_000), (3, 24, 300_000), (4, 24, 300_000), (5, 5, 220_000), (5, 24, 480_000));

        Assert.Equal(new DateOnly(2026, 6, 24), NextSalary(new DateOnly(2026, 6, 5)));
    }

    // December pay on the 18th, less than 24 days after that of November.
    [Theory]
    [InlineData(2026, 12, 30, 2027, 1, 28)]
    [InlineData(2027, 1, 10, 2027, 1, 28)]
    public void Of_AnEarlyDecemberSalary_KeepsTheSalaryAndItsDay(int year, int month, int day, int nextYear, int nextMonth, int nextDay)
    {
        Salaries((9, 28, 300_000), (10, 28, 300_000), (11, 27, 300_000), (12, 18, 300_000));

        Assert.Equal(new DateOnly(nextYear, nextMonth, nextDay), NextSalary(new DateOnly(year, month, day)));
    }

    [Fact]
    public void Of_ABonusDaysBeforeTheSalary_IsNotThatMonthsSalary()
    {
        Salaries((9, 24, 300_000), (10, 24, 300_000), (11, 24, 300_000), (12, 24, 300_000), (13, 19, 600_000));

        Assert.Equal(new DateOnly(2027, 1, 24), NextSalary(new DateOnly(2027, 1, 22)));
    }

    // A 13th month on its own, after the salary.
    [Theory]
    [InlineData(288_000)]
    [InlineData(450_000)]
    public void Of_AThirteenthMonthOnItsOwn_DoesNotMoveTheSalaryDay(long extra)
    {
        Salaries((9, 24, 300_000), (10, 24, 300_000), (11, 24, 300_000), (12, 24, 300_000), (12, 28, extra));

        Assert.Equal(new DateOnly(2027, 1, 24), NextSalary(new DateOnly(2027, 1, 10)));
    }

    // The older file ends on the day the salary is expected: it may be exported before the salary came.
    [Fact]
    public void Of_AnOlderFileThatEndsOnSalaryDay_TakesTheSalaryAsPaid()
    {
        Account(Current, 100_000, upTo: November(24));
        Account(Savings, 900_000, upTo: November(30));
        Monthly(Current, 24, 300_000, "Werkgever Voorbeeld BV");
        Pay(Savings, November(30), 100, "Rente");

        Assert.Equal(new DateOnly(2026, 12, 24), Forecast(November(30)).SalaryDate);
    }

    [Fact]
    public void Of_ACostAFewDaysLate_IsStillToCome()
    {
        Account(Current, 100_000);
        Monthly(Current, 24, 300_000, "Werkgever Voorbeeld BV");
        Monthly(Current, 8, -50_000, "Verhuur Voorbeeld");

        var forecast = Forecast();

        Assert.Equal(1, forecast.PaymentsToCome);
        Assert.Equal(50_000, forecast.ExpectedCents);
    }

    // The joint file stops a week before the other one: its spending of those days counts too.
    [Fact]
    public void Of_UsualSpending_AlsoCountsTheDaysAnOlderFileMisses()
    {
        Account(Current, 100_000);
        Account(Joint, 100_000, upTo: November(3));
        Monthly(Current, 24, 300_000, "Werkgever Voorbeeld BV");
        Monthly(Joint, 28, -100_000, "Verhuur Voorbeeld");
        // 910 in the 91 days up to 3 November, so 10 a day.
        Pay(Joint, new DateOnly(2026, 8, 5), -50_000, "Markt Voorbeeld");
        Pay(Joint, new DateOnly(2026, 10, 1), -41_000, "Winkel Voorbeeld");

        // 20 days of 10, from 4 to 23 November.
        Assert.Equal(180_000, Forecast().ExpectedCents);
    }

    [Fact]
    public void Of_ASalaryEveryFourWeeks_RunsFourWeeksOn()
    {
        Account(Current, 100_000);
        for (var paid = 0; paid < 4; paid++)
        {
            Pay(Current, new DateOnly(2026, 8, 6).AddDays(28 * paid), 280_000, "Werkgever Voorbeeld BV");
        }

        Assert.Equal(November(26), Forecast().SalaryDate);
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
