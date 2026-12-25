using System.Globalization;
using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>An account under the filters with its latest balance and how far its data goes.</summary>
internal readonly record struct ForecastBalance(Account Account, double Share, long BalanceCents, DateOnly DataUpTo);

/// <summary>One day of the forecast, as the table shows it.</summary>
public sealed record ForecastRow(string Date, string Balance);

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
        IReadOnlyList<ForecastBalance> balances,
        IReadOnlyList<CategorizedPayment> payments,
        DateOnly today)
    {
        var paying = payments.Select(payment => payment.Account.Id).ToHashSet();
        var forecast = SalaryForecast.Of(
            balances.Where(balance => paying.Contains(balance.Account.Id))
                .Select(balance => new ForecastAccount(
                    balance.Account.Id,
                    balance.Share,
                    balance.BalanceCents,
                    balance.DataUpTo,
                    new[] { balance.Account.Iban, balance.Account.TransferIban }.OfType<string>().Select(Ibans.KeyOf).ToList()))
                .ToList(),
            payments.Select(payment => new ForecastPayment(
                payment.Transaction.Id,
                payment.Account.Id,
                payment.Fields,
                payment.Transaction.BookingDate,
                payment.Transaction.AmountCents,
                MonthlyFlows.KindOf(payment.Categorization.Category, payment.Transaction.AmountCents))).ToList(),
            today);

        var names = balances.ToDictionary(balance => balance.Account.Id, balance => balance.Account.Iban);
        string Named(IReadOnlyList<long> ids) => string.Join(", ", ids.Select(id => names[id]));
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
