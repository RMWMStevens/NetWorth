using System.Globalization;

namespace NetWorth.App;

/// <summary>
/// Amounts as text, in the Dutch notation in both languages (R18): a dot for the thousands, a comma
/// for the cents. Whole cents are shown in the tables, the strip and the chart round to whole euros.
/// </summary>
public static class AmountText
{
    private static readonly CultureInfo Dutch = CultureInfo.GetCultureInfo("nl-NL");

    public static string Euros(long cents, bool withCents = false)
    {
        var number = Math.Abs(cents / 100.0).ToString(withCents ? "N2" : "N0", Dutch);
        return cents < 0 ? $"-€ {number}" : $"€ {number}";
    }

    /// <summary>An amount with its sign, for a difference: +€ 48.584 or -€ 1.234.</summary>
    public static string SignedEuros(long cents)
    {
        var number = Math.Abs(cents / 100.0).ToString("N0", Dutch);
        return cents < 0 ? $"-€ {number}" : $"+€ {number}";
    }
}
