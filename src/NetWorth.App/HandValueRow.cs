using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>One item in the table of values typed by hand: its newest value. <see cref="Stored"/> is what Remove deletes.</summary>
public sealed record HandValueRow(HandValue Stored, string What, string OwnerName, string Date, string InNetWorth, string Value)
{
    // The screen reader reads this for the row.
    public string AutomationName => $"{What}, {OwnerName}, {Date}, {Value}";
}
