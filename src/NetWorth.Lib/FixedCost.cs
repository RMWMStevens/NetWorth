namespace NetWorth.Lib;

/// <summary>
/// A cost that comes back at an interval: what the newest payment was, what one a year earlier was,
/// and since when it has the newest amount.
/// </summary>
public sealed record FixedCost(
    long LatestPaymentId,
    FixedCostInterval Interval,
    long AmountCents,
    DateOnly LastDate,
    long? YearAgoCents,
    DateOnly AmountSince)
{
    public long PerYearCents => AmountCents * Interval switch
    {
        FixedCostInterval.Monthly => 12,
        FixedCostInterval.FourWeekly => 13,
        FixedCostInterval.Quarterly => 4,
        FixedCostInterval.HalfYearly => 2,
        _ => 1,
    };

    public long PerMonthCents => (long)Math.Round(PerYearCents / 12.0, MidpointRounding.AwayFromZero);

    /// <summary>The day the next payment is expected.</summary>
    public DateOnly NextDate => Interval switch
    {
        FixedCostInterval.Monthly => LastDate.AddMonths(1),
        FixedCostInterval.FourWeekly => LastDate.AddDays(28),
        FixedCostInterval.Quarterly => LastDate.AddMonths(3),
        FixedCostInterval.HalfYearly => LastDate.AddMonths(6),
        _ => LastDate.AddYears(1),
    };

    /// <summary>How much more it is than a year ago, or null when it is not more.</summary>
    public long? RiseCents => YearAgoCents is { } before && AmountCents > before ? AmountCents - before : null;
}
