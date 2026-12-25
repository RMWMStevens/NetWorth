using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>The words for what a value typed by hand is of.</summary>
public static class HandValueNames
{
    public static string Of(Texts texts, HandValueKind kind) => kind switch
    {
        HandValueKind.House => texts.ValueHouse,
        HandValueKind.Mortgage => texts.ValueMortgage,
        HandValueKind.Investments => texts.ValueInvestments,
        HandValueKind.Pension => texts.ValuePension,
        HandValueKind.Savings => texts.ValueSavings,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "A value kind without a name."),
    };
}
