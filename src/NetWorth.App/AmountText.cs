using System.Globalization;

namespace NetWorth.App;

/// <summary>
/// Amounts as text, in the Dutch notation in both languages: a dot for the thousands, a comma for
/// the cents. The account rows show whole cents; the strip, the month table and the chart round to
/// whole euros.
/// </summary>
public static class AmountText
{
    private static readonly CultureInfo Dutch = CultureInfo.GetCultureInfo("nl-NL");

    public static string Euros(long cents, bool withCents = false) => InCurrency("EUR", cents, withCents);

    /// <summary>An amount in its own currency: the euro sign for EUR, the dollar sign for USD, the code for the others.</summary>
    public static string InCurrency(string currency, long cents, bool withCents = false)
    {
        // Round first, so the sign follows the rounded value: -40 cents is € 0, not -€ 0. The
        // rounding stays half to even, the rule the number formatting used before.
        var rounded = Math.Round(cents / 100.0, withCents ? 2 : 0, MidpointRounding.ToEven);
        var number = Math.Abs(rounded).ToString(withCents ? "N2" : "N0", Dutch);
        var sign = rounded < 0 ? "-" : "";
        return $"{sign}{SymbolOf(currency)} {number}";
    }

    /// <summary>An amount with its sign, for a difference: +€ 48.584 or -€ 1.234. Zero has no sign.</summary>
    public static string SignedEuros(long cents)
    {
        var text = Euros(cents);
        return Math.Round(cents / 100.0, MidpointRounding.ToEven) > 0 ? $"+{text}" : text;
    }

    private static string SymbolOf(string currency) => currency switch
    {
        "EUR" => "€",
        "USD" => "$",
        _ => currency,
    };
}
