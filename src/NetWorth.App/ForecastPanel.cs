using System.Globalization;
using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>
/// The "Until the next salary" panel of the overview: the expected balance per day, the salary line
/// in sight, and behind the (i) what the forecast counts, or why there is no forecast.
/// </summary>
public sealed record ForecastPanel(
    string ExpectedText,
    IReadOnlyList<ForecastDay> Days,
    IReadOnlyList<ForecastRow> Rows,
    string Text,
    string More)
{
    public static ForecastPanel Empty { get; } = new("-", [], [], "", "");

    internal static ForecastPanel Of(
        Texts texts,
        IReadOnlyList<ForecastAccount> accounts,
        IReadOnlyList<CategorizedPayment> payments,
        int accountsWithoutPayee,
        DateOnly today)
    {
        var forecast = SalaryForecast.Of(
            accounts,
            payments.Select(payment => new ForecastPayment(
                payment.Transaction.Id,
                payment.Account.Id,
                payment.Fields,
                payment.Transaction.BookingDate,
                payment.Transaction.AmountCents,
                MonthlyFlows.KindOf(payment.Categorization.Category, payment.Transaction.AmountCents))).ToList(),
            today);

        string Named(IReadOnlyList<long> ids) =>
            string.Join(", ", ids.Select(id => payments.First(payment => payment.Account.Id == id).Account.DisplayName()));
        string Payer() => FixedCostPanels.PayeeOf(payments.First(payment => payment.Transaction.Id == forecast.SalaryPaymentId));
        var date = DisplayText.Date(forecast.SalaryDate, today);

        // In sight: the salary line, or why there is no forecast. Behind the (i): what the forecast
        // counts, what is still to pay, what is left out, and what a salary is when none is found.
        List<string> inSight = [];
        List<string> behind = [];
        switch (forecast.Status)
        {
            case ForecastStatus.NoSalary:
                inSight.Add(texts.NoSalaryFound);
                behind.Add(texts.NoSalaryFoundMore);
                break;
            case ForecastStatus.DataTooOld:
                inSight.Add(string.Format(texts.SalaryOverdue, Payer(), date));
                break;
            default:
                inSight.Add(string.Format(texts.ForecastSalary, Payer(), date));
                behind.Add(string.Format(texts.ForecastAccounts, Named(forecast.AccountIds)));
                behind.Add(string.Format(
                    texts.ForecastToComeMore,
                    forecast.PaymentsToCome,
                    AmountText.Euros(forecast.ToComeCents),
                    AmountText.Euros(forecast.UsualPerDayCents)));
                break;
        }

        if (forecast.LeftOutAccountIds.Count > 0)
        {
            behind.Add(string.Format(texts.ForecastLeftOut, Named(forecast.LeftOutAccountIds)));
        }

        if (accountsWithoutPayee > 0)
        {
            behind.Add(string.Format(texts.ForecastNoPayee, accountsWithoutPayee));
        }

        var text = string.Join('\n', inSight);
        var more = string.Join('\n', behind);
        return forecast.Status == ForecastStatus.Ready
            ? new ForecastPanel(
                AmountText.Euros(forecast.ExpectedCents),
                forecast.Days,
                forecast.Days
                    .Select(day => new ForecastRow(
                        DisplayText.Date(day.Date, today),
                        AmountText.Euros(day.BalanceCents)))
                    .ToList(),
                text,
                more)
            : Empty with { Text = text, More = more };
    }
}
