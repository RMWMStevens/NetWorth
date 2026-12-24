namespace NetWorth.Lib;

/// <summary>IBANs compared without their spaces and case, so the same account matches however a file writes it.</summary>
public static class Ibans
{
    public static string KeyOf(string iban) => iban.Replace(" ", "", StringComparison.Ordinal).ToUpperInvariant();

    /// <summary>
    /// Whether a key from <see cref="KeyOf"/> has the shape of an IBAN: two letters, two digits,
    /// then letters and digits. The check digits are not tested: a wrong IBAN only fails to match,
    /// and the made-up ones never pass.
    /// </summary>
    public static bool LooksLikeIban(string key) =>
        key.Length is >= 15 and <= 34
        && char.IsAsciiLetter(key[0]) && char.IsAsciiLetter(key[1])
        && char.IsAsciiDigit(key[2]) && char.IsAsciiDigit(key[3])
        && key.All(char.IsAsciiLetterOrDigit);
}
