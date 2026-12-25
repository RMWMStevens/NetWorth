namespace NetWorth.Lib;

/// <summary>
/// A cost that comes back at an interval: what the newest payment was, what one a year earlier was,
/// since when it has the newest amount, and whether that is a price rise.
/// </summary>
public sealed record FixedCost(
    long LatestPaymentId,
    FixedCostInterval Interval,
    long AmountCents,
    DateOnly LastDate,
    long? YearAgoCents,
    DateOnly AmountSince,
    bool IsRise)
{
    /// <summary>The payments of the series this cost was found from.</summary>
    public IReadOnlyList<long> PaymentIds { get; init; } = [];

    public long PerYearCents => AmountCents * Interval switch
    {
        FixedCostInterval.Monthly => 12,
        FixedCostInterval.FourWeekly => 13,
        FixedCostInterval.Quarterly => 4,
        FixedCostInterval.HalfYearly => 2,
        _ => 1,
    };

    public long PerMonthCents => (long)Math.Round(PerYearCents / 12.0, MidpointRounding.AwayFromZero);

    /// <summary>
    /// The first day on or after <paramref name="day"/> that a payment is expected, counted on from
    /// the newest one: the payments may not be imported up to that day.
    /// </summary>
    public DateOnly NextDateFrom(DateOnly day)
    {
        var times = 1;
        while (Expected(times) < day)
        {
            times++;
        }

        return Expected(times);
    }

    /// <summary>How much more it is than a year ago, or null when it did not go up in price.</summary>
    public long? RiseCents => IsRise ? AmountCents - YearAgoCents : null;

    // Counted from the last payment each time, so the 31st stays the 31st after February.
    private DateOnly Expected(int times) => Interval switch
    {
        FixedCostInterval.Monthly => LastDate.AddMonths(times),
        FixedCostInterval.FourWeekly => LastDate.AddDays(28 * times),
        FixedCostInterval.Quarterly => LastDate.AddMonths(3 * times),
        FixedCostInterval.HalfYearly => LastDate.AddMonths(6 * times),
        _ => LastDate.AddYears(times),
    };
}
