namespace NetWorth.Lib;

/// <summary>
/// One payment on a joint account. <paramref name="Payer"/> is whose own account the other side is,
/// null when it is none of the household's or its owner is not said.
/// </summary>
public readonly record struct JointPayment(AccountOwner? Payer, Category? Category, long AmountCents);

/// <summary>An amount split between the two people; the two parts add up to it.</summary>
public readonly record struct SplitParts(long Mine, long Partner);

/// <summary>
/// What the joint accounts were paid for and by whom.
/// <list type="bullet">
/// <item>Money from a person's own account is paid in by that person, minus what goes back to it. A
/// move between two joint accounts counts for nothing.</item>
/// <item>Any other payment counts as on the Spending screen: a cost, where money back lowers it, or
/// money in, which is paid in by neither. A move to or from an own account without a said owner is
/// no cost; what it brings in is paid in by neither. Money in the category Moved is no cost either,
/// and what comes back from a platform is paid in by neither.</item>
/// </list>
/// </summary>
public sealed class SharedSplit
{
    public SharedSplit(IEnumerable<JointPayment> payments)
    {
        var costs = new List<(Category? Category, long Cents)>();
        long mine = 0, partner = 0;
        foreach (var (payer, category, amount) in payments)
        {
            switch (payer)
            {
                case AccountOwner.Me:
                    mine += amount;
                    break;
                case AccountOwner.Partner:
                    partner += amount;
                    break;
                case AccountOwner.Both:
                    break;
                default:
                    var kind = MonthlyFlows.KindOf(category, amount);
                    if (kind == FlowKind.Spending)
                    {
                        costs.Add((category, -amount));
                    }
                    else if (kind == FlowKind.Income || (amount > 0 && category is not Category.Moved))
                    {
                        // Money back from an investment platform is still the person's own money,
                        // so a Moved payment never counts as from others.
                        FromOthersCents += amount;
                    }

                    break;
            }
        }

        PaidIn = new SplitParts(mine, partner);
        CostCents = costs.Sum(cost => cost.Cents);
        Costs = costs
            .GroupBy(cost => cost.Category)
            .Select(group => (Category: group.Key, Cents: group.Sum(cost => cost.Cents)))
            .Where(cost => cost.Cents != 0)
            .OrderByDescending(cost => cost.Cents)
            .ToList();
    }

    public SplitParts PaidIn { get; }

    /// <summary>Money in that neither person paid in: a refund without a category, a gift, an unknown account.</summary>
    public long FromOthersCents { get; }

    public long CostCents { get; }

    /// <summary>The costs per category, the largest first; a null category is a cost without one. Money back can make one negative.</summary>
    public IReadOnlyList<(Category? Category, long Cents)> Costs { get; }

    /// <summary>Each pays half; an odd cent goes to "me".</summary>
    public SplitParts Half() => Parts(0.5);

    /// <summary>
    /// Each pays by their part of the two incomes. Null when one of them has no income: the split
    /// would then put everything on the other.
    /// </summary>
    public SplitParts? ByIncome(long myIncomeCents, long partnerIncomeCents) =>
        myIncomeCents > 0 && partnerIncomeCents > 0 ? Parts(ShareOf(myIncomeCents, partnerIncomeCents)) : null;

    /// <summary>The part the first amount is of the two together, from 0 to 1.</summary>
    public static double ShareOf(long first, long second) => first / (double)(first + second);

    private SplitParts Parts(double mine)
    {
        var cents = (long)Math.Round(CostCents * mine, MidpointRounding.AwayFromZero);
        return new SplitParts(cents, CostCents - cents);
    }
}
