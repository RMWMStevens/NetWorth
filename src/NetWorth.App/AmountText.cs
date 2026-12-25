using System.Globalization;

namespace NetWorth.App;

/// <summary>
/// Amounts as text, in the Dutch notation in both languages: a dot for the thousands, a comma for
/// the cents. The account rows show whole cents; the strip and the month table round to whole euros,
/// and the chart axes write thousands from 10.000 euro up.
/// </summary>
public static class AmountText
{
    private static readonly CultureInfo Dutch = CultureInfo.GetCultureInfo("nl-NL");

    /// <summary>
    /// Whether every amount is written as dots: the Hide amounts button. Per thread, because the
    /// app writes on its UI thread only, and tests that run side by side must not see each other's.
    /// </summary>
    [field: ThreadStatic]
    public static bool Hidden { get; set; }

    public static string Euros(long cents, bool withCents = false) => InCurrency("EUR", cents, withCents);

    /// <summary>An amount in its own currency: the euro sign for EUR, the dollar sign for USD, the code for the others.</summary>
    public static string InCurrency(string currency, long cents, bool withCents = false)
    {
        if (Hidden)
            return $"{SymbolOf(currency)} •••";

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
        // A plus would still tell whether there is more or less.
        return !Hidden && Math.Round(cents / 100.0, MidpointRounding.ToEven) > 0 ? $"+{text}" : text;
    }

    /// <summary>
    /// An amount on a chart axis: from 10.000 euro on in thousands ("€ 22,5k"), below that in full
    /// euros ("€ 9.000"), with cents when the amount is not whole euros. Hidden amounts show dots,
    /// as everywhere.
    /// </summary>
    public static string Axis(long cents)
    {
        if (Hidden)
            return Euros(cents);

        var euros = cents / 100.0;
        if (Math.Abs(euros) >= 10_000)
        {
            var thousands = (Math.Abs(euros) / 1000.0).ToString("0.#", Dutch);
            var sign = euros < 0 ? "-" : "";
            return $"{sign}{SymbolOf("EUR")} {thousands}k";
        }

        return cents % 100 == 0 ? Euros(cents) : Euros(cents, withCents: true);
    }

    private static string SymbolOf(string currency) => currency switch
    {
        "EUR" => "€",
        "USD" => "$",
        _ => currency,
    };
}
