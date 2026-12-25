using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>
/// One category of the spending of a month: its amount against the average of the months before,
/// as texts and as parts of the largest value for the bar. A null category is spending without one.
/// </summary>
public sealed record CategorySpendingRow(
    Category? Category,
    string Name,
    double NowPart,
    double? AveragePart,
    string Amount,
    string Difference,
    bool IsMore,
    bool IsLess)
{
    /// <summary>Whether this row is the category the detail panel shows.</summary>
    public bool IsPicked { get; init; }

    /// <summary>The name a screen reader announces for the row.</summary>
    public string AutomationName => $"{Name}, {Amount}, {Difference}";
}
