using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>What the Fixed costs screen and the overview both show about fixed costs.</summary>
internal static class FixedCostPanels
{
    /// <summary>The euro accounts under the filters that save no payee, so nothing regular is found on them.</summary>
    public static int AccountsWithoutPayee(IReadOnlyList<Account> accounts, FiltersViewModel filters) =>
        accounts.Count(account =>
            account.Level != AccountLevel.Everything && account.Currency == "EUR" && filters.ShareOf(account) > 0);

    /// <summary>
    /// The fixed costs in the money that leaves as spending, each with its newest payment, the
    /// largest per month first. How far an account's data goes is the later of its newest payment
    /// and the coverage of its files, so the strip agrees with the forecast.
    /// </summary>
    public static IReadOnlyList<(FixedCost Cost, CategorizedPayment Latest)> Find(IReadOnlyList<CategorizedPayment> payments)
    {
        var dataUpTo = payments
            .GroupBy(payment => payment.Account.Id)
            .ToDictionary(account => account.Key, account => account
                .Select(payment => (DateOnly?)payment.Transaction.BookingDate)
                .Append(account.First().Account.FileDataUpTo)
                .Max()!.Value);
        var costs = payments
            .Where(payment => payment.AmountCents < 0
                && MonthlyFlows.KindOf(payment.Categorization.Category, payment.AmountCents) == FlowKind.Spending)
            .ToList();
        var byId = costs.ToDictionary(payment => payment.Transaction.Id);
        return FixedCosts.Find(
                costs.Select(payment => new CostPayment(
                    payment.Transaction.Id, payment.Account.Id, payment.Fields, payment.Transaction.BookingDate, -payment.AmountCents)),
                dataUpTo)
            .Select(cost => (Cost: cost, Latest: byId[cost.LatestPaymentId]))
            .OrderByDescending(found => found.Cost.PerMonthCents)
            .ThenBy(found => PayeeOf(found.Latest), StringComparer.CurrentCulture)
            .ToList();
    }

    public static string PayeeOf(CategorizedPayment payment) =>
        payment.Transaction.CounterpartyName ?? payment.Transaction.Description ?? "-";
}
