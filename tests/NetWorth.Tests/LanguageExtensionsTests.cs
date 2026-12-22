using System.Globalization;
using NetWorth.Lib;

namespace NetWorth.Tests;

public class LanguageExtensionsTests
{
    [Theory]
    [InlineData(Language.English, "€ 1.234,50", "December")]
    [InlineData(Language.Dutch, "€ 1.234,50", "december")]
    public void ToCulture_EitherLanguage_UsesDutchNumbersAndOwnMonthNames(Language language, string amount, string month)
    {
        var culture = language.ToCulture();

        Assert.Equal(amount, 1234.5m.ToString("C", culture).Replace('\u00a0', ' '));
        Assert.Equal(month, new DateOnly(2026, 12, 1).ToString("MMMM", culture));
    }

    [Theory]
    [InlineData(null, "nl-NL", Language.Dutch)]
    [InlineData(null, "nl-BE", Language.Dutch)]
    [InlineData(null, "en-US", Language.English)]
    [InlineData(null, "de-DE", Language.English)]
    [InlineData("Dutch", "en-US", Language.Dutch)]
    [InlineData("English", "nl-NL", Language.English)]
    [InlineData("", "nl-NL", Language.Dutch)]
    [InlineData("7", "en-US", Language.English)]
    public void ToLanguage_SavedChoiceOrWindows_PicksLanguage(string? saved, string windows, Language expected) =>
        Assert.Equal(expected, new CultureInfo(windows).ToLanguage(saved));
}
