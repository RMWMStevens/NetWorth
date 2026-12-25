namespace NetWorth.Lib;

/// <summary>
/// Income and spending per month and category. A payment in the category Income counts as income,
/// an own transfer or a moved payment counts as neither, and any other category counts as spending,
/// where money back lowers that category. A payment without a category counts by its direction:
/// money in is income, money out is spending without a category (null). Spending is positive.
/// </summary>
public sealed class MonthlyFlows
{
    private readonly Dictionary<string, long> _income = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Month, Category? Category), long> _spending = [];
    private readonly Dictionary<string, long> _totalSpending = new(StringComparer.Ordinal);

    public MonthlyFlows(IEnumerable<Flow> flows)
    {
        DateOnly? first = null;
        foreach (var (date, category, amount) in flows)
        {
            var month = BalanceSeries.MonthOf(date);
            if (first is null || date < first)
                first = date;
            if (LastDate is null || date > LastDate)
                LastDate = date;

            switch (KindOf(category, amount))
            {
                case FlowKind.Income:
                    _income[month] = _income.GetValueOrDefault(month) + amount;
                    break;
                case FlowKind.Spending:
                    _spending[(month, category)] = _spending.GetValueOrDefault((month, category)) - amount;
                    _totalSpending[month] = _totalSpending.GetValueOrDefault(month) - amount;
                    break;
            }
        }

        FirstMonth = first is { } oldest ? BalanceSeries.MonthOf(oldest) : null;
    }

    /// <summary>The month (yyyy-MM) of the oldest payment, or null without payments.</summary>
    public string? FirstMonth { get; }

    /// <summary>The date of the newest payment, or null without payments.</summary>
    public DateOnly? LastDate { get; }

    public static FlowKind KindOf(Category? category, long amountCents) => category switch
    {
        Category.Income => FlowKind.Income,
        Category.OwnTransfer or Category.Moved => FlowKind.Neither,
        null when amountCents > 0 => FlowKind.Income,
        _ => FlowKind.Spending,
    };

    public long Income(string month) => _income.GetValueOrDefault(month);

    /// <summary>The spending of a month in one category; null is spending without a category.</summary>
    public long Spending(string month, Category? category) => _spending.GetValueOrDefault((month, category));

    public long TotalSpending(string month) => _totalSpending.GetValueOrDefault(month);

    /// <summary>
    /// The mean spending in a category over the given months, leaving out the months the payments do
    /// not reach. Null when none of the months is left.
    /// </summary>
    public long? Average(IReadOnlyList<string> months, Category? category)
    {
        var known = Known(months);
        return known.Count == 0
            ? null
            : (long)Math.Round(known.Sum(month => Spending(month, category)) / (double)known.Count, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// The months from the first payment to the last one. A month outside that has no data, which is
    /// not the same as nothing spent.
    /// </summary>
    public IReadOnlyList<string> Known(IReadOnlyList<string> months)
    {
        if (FirstMonth is not { } first || LastDate is not { } newest)
            return [];

        var last = BalanceSeries.MonthOf(newest);
        return months.Where(month => string.CompareOrdinal(month, first) >= 0 && string.CompareOrdinal(month, last) <= 0).ToList();
    }

    /// <summary>The part of the income of these months that was not spent, or null without income.</summary>
    public double? SavingsRate(IReadOnlyList<string> months)
    {
        var income = months.Sum(Income);
        return income > 0 ? (income - months.Sum(TotalSpending)) / (double)income : null;
    }
}
