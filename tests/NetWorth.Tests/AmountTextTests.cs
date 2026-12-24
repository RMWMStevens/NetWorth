using System.Globalization;
using NetWorth.App;

namespace NetWorth.Tests;

public class AmountTextTests
{
    [Fact]
    public void Euros_WithCents_UsesTheDutchNotation()
    {
        Assert.Equal("€ 825,75", AmountText.Euros(82575, withCents: true));
        Assert.Equal("€ 1.234.567,89", AmountText.Euros(123456789, withCents: true));
        Assert.Equal("-€ 42,17", AmountText.Euros(-4217, withCents: true));
    }

    [Fact]
    public void Euros_WithoutCents_RoundsToWholeEuros()
    {
        Assert.Equal("€ 826", AmountText.Euros(82575));
        Assert.Equal("€ 48.584", AmountText.Euros(4858400));
    }

    [Fact]
    public void SignedEuros_WithADifference_ShowsTheSign()
    {
        Assert.Equal("+€ 48.584", AmountText.SignedEuros(4858400));
        Assert.Equal("-€ 1.234", AmountText.SignedEuros(-123400));
    }

    [Fact]
    public void Euros_InAnEnglishCulture_StillUsesTheDutchNotation()
    {
        // R18: the Dutch number notation in both languages.
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-GB");
            Assert.Equal("€ 1.234,56", AmountText.Euros(123456, withCents: true));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}
