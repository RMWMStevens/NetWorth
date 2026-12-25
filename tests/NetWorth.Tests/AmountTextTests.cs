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
        // Half to even, the rule the number formatting used before the sign moved after the rounding.
        Assert.Equal("€ 2", AmountText.Euros(250));
        Assert.Equal("€ 4", AmountText.Euros(350));
    }

    [Fact]
    public void Euros_WithASmallNegativeAmount_ShowsNoSignOnZero()
    {
        Assert.Equal("€ 0", AmountText.Euros(-40));
        Assert.Equal("€ 0", AmountText.Euros(40));
    }

    [Fact]
    public void SignedEuros_WithADifference_ShowsTheSign()
    {
        Assert.Equal("+€ 48.584", AmountText.SignedEuros(4858400));
        Assert.Equal("-€ 1.234", AmountText.SignedEuros(-123400));
    }

    [Fact]
    public void SignedEuros_WithoutADifference_ShowsNoSign()
    {
        Assert.Equal("€ 0", AmountText.SignedEuros(0));
        Assert.Equal("€ 0", AmountText.SignedEuros(-40));
        Assert.Equal("€ 0", AmountText.SignedEuros(40));
    }

    [Fact]
    public void Euros_InAnEnglishCulture_StillUsesTheDutchNotation()
    {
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

    [Fact]
    public void Axis_FromTenThousandEuroOn_UsesThousands()
    {
        Assert.Equal("€ 24k", AmountText.Axis(2_400_000));
        Assert.Equal("€ 22,5k", AmountText.Axis(2_250_000));
        Assert.Equal("€ 10k", AmountText.Axis(1_000_000));
        Assert.Equal("-€ 22,5k", AmountText.Axis(-2_250_000));
    }

    [Fact]
    public void Axis_BelowTenThousandEuro_UsesFullEuros()
    {
        Assert.Equal("€ 9.000", AmountText.Axis(900_000));
        Assert.Equal("€ 0", AmountText.Axis(0));
        Assert.Equal("€ 2,50", AmountText.Axis(250));
    }

    [Fact]
    public void Axis_WithHiddenAmounts_ShowsDots()
    {
        try
        {
            AmountText.Hidden = true;
            Assert.Equal("€ •••", AmountText.Axis(2_400_000));
        }
        finally
        {
            AmountText.Hidden = false;
        }
    }
}
