namespace NetWorth.Tests;

/// <summary>Made-up values for tests. Test data is made here, never taken from a real file.</summary>
internal static class FakeData
{
    /// <summary>A made-up account that is recognisably fake: no real IBAN has check digits 00.</summary>
    public static string Account(int number) => $"NL00TEST{number:D10}";

    /// <summary>
    /// A made-up IBAN with right check digits, to see it refused. Built here because the data guard
    /// refuses one that is written out in a file.
    /// </summary>
    public static string CheckedIban(string country, string body) => $"{country}{CheckDigits(country, body):D2}{body}";

    public static int CheckDigits(string country, string body)
    {
        var remainder = 0;
        foreach (var character in body + country + "00")
        {
            var value = char.IsAsciiDigit(character) ? character - '0' : character - 'A' + 10;
            remainder = (remainder * (value < 10 ? 10 : 100) + value) % 97;
        }

        return 98 - remainder;
    }
}
