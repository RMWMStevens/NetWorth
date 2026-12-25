using System.Globalization;
using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>How dates and IBANs are written on every screen.</summary>
internal static class DisplayText
{
    /// <summary>The day and short month in the current language, with the year when it is not this year.</summary>
    public static string Date(DateOnly date, DateOnly today) =>
        date.ToString(date.Year == today.Year ? "d MMM" : "d MMM yyyy", CultureInfo.CurrentCulture);

    /// <summary>The IBAN in groups of four.</summary>
    public static string Iban(string iban) =>
        string.Join(' ', Ibans.KeyOf(iban).Chunk(4).Select(group => new string(group)));
}
