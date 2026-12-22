using System.Globalization;

namespace NetWorth.Lib;

public static class LanguageExtensions
{
    /// <summary>Returns month and day names in the language, with Dutch number notation in both.</summary>
    public static CultureInfo ToCulture(this Language language)
    {
        var culture = new CultureInfo(language == Language.Dutch ? "nl-NL" : "en-GB", useUserOverride: false);
        culture.NumberFormat = new CultureInfo("nl-NL", useUserOverride: false).NumberFormat;
        return culture;
    }

    /// <summary>Returns the saved choice, or else the language that Windows is shown in.</summary>
    public static Language ToLanguage(this CultureInfo windows, string? saved)
    {
        if (Enum.TryParse<Language>(saved, out var language) && Enum.IsDefined(language))
            return language;

        return windows.TwoLetterISOLanguageName == "nl" ? Language.Dutch : Language.English;
    }
}
