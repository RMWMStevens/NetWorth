namespace NetWorth.Lib;

/// <summary>
/// How the values typed by hand count. Each kind and owner is one item with its own history; the
/// newest value on or before a date is the value then.
/// </summary>
public static class HandValues
{
    /// <summary>Whether a kind is part of the net worth: a pension is an amount per year, so it is not.</summary>
    public static bool CountsInNetWorth(HandValueKind kind) => kind != HandValueKind.Pension;

    /// <summary>What a value adds to the net worth: a mortgage lowers it.</summary>
    public static long SignedCents(HandValue value) => value.Kind == HandValueKind.Mortgage ? -value.Cents : value.Cents;

    /// <summary>Per item the newest value on or before the date, by kind and owner.</summary>
    public static IReadOnlyList<HandValue> LatestPerItem(IEnumerable<HandValue> values, DateOnly? on = null) =>
        values.Where(value => on is not { } date || value.Date <= date)
            .GroupBy(value => (value.Kind, value.Owner))
            .Select(item => item.MaxBy(value => value.Date)!)
            .OrderBy(value => value.Kind).ThenBy(value => value.Owner)
            .ToList();

    /// <summary>The signed value of one item at the end of each month that has a value, oldest first.</summary>
    public static IReadOnlyList<MonthBalance> PerMonth(IEnumerable<HandValue> item) =>
        item.GroupBy(value => BalanceSeries.MonthOf(value.Date))
            .OrderBy(month => month.Key, StringComparer.Ordinal)
            .Select(month => new MonthBalance(month.Key, SignedCents(month.MaxBy(value => value.Date)!)))
            .ToList();
}
