using System.Globalization;
using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>
/// The "Until the next salary" panel of the overview: the expected balance per day and what it
/// counts, or why there is no forecast.
/// </summary>
public sealed record ForecastPanel(
    string ExpectedText,
    IReadOnlyList<ForecastDay> Days,
    IReadOnlyList<ForecastRow> Rows,
    string Text)
{
    public static ForecastPanel Empty { get; } = new("-", [], [], "");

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
            string.Join(", ", ids.Select(id => payments.First(payment => payment.Account.Id == id).Account.Iban));
        string Payer() => FixedCostPanels.PayeeOf(payments.First(payment => payment.Transaction.Id == forecast.SalaryPaymentId));
        var date = forecast.SalaryDate.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture);

        List<string> lines = [];
        switch (forecast.Status)
        {
            case ForecastStatus.NoSalary:
                lines.Add(texts.NoSalaryFound);
                break;
            case ForecastStatus.DataTooOld:
                lines.Add(string.Format(texts.SalaryOverdue, Payer(), date));
                break;
            default:
                lines.Add(string.Format(texts.ForecastSalary, Payer(), date));
                lines.Add(string.Format(texts.ForecastAccounts, Named(forecast.AccountIds)));
                lines.Add(string.Format(
                    texts.ForecastToCome,
                    forecast.PaymentsToCome,
                    AmountText.Euros(forecast.ToComeCents),
                    AmountText.Euros(forecast.UsualPerDayCents)));
                break;
        }

        if (forecast.LeftOutAccountIds.Count > 0)
        {
            lines.Add(string.Format(texts.ForecastLeftOut, Named(forecast.LeftOutAccountIds)));
        }

        if (accountsWithoutPayee > 0)
        {
            lines.Add(string.Format(texts.ForecastNoPayee, accountsWithoutPayee));
        }

        var text = string.Join('\n', lines);
        return forecast.Status == ForecastStatus.Ready
            ? new ForecastPanel(
                AmountText.Euros(forecast.ExpectedCents),
                forecast.Days,
                forecast.Days
                    .Select(day => new ForecastRow(
                        day.Date.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture),
                        AmountText.Euros(day.BalanceCents)))
                    .ToList(),
                text)
            : Empty with { Text = text };
    }
}
