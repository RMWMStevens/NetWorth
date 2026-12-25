using System.Globalization;
using NetWorth.App;

namespace NetWorth.Tests;

public sealed class DisplayTextTests
{
    public DisplayTextTests() => CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-GB");

    [Theory]
    [InlineData("2026-12-08", "8 Dec")]
    [InlineData("2025-12-08", "8 Dec 2025")]
    public void Date_HasTheYearOnlyWhenItIsNotThisYear(string date, string expected) =>
        Assert.Equal(expected, DisplayText.Date(DateOnly.Parse(date, CultureInfo.InvariantCulture), new DateOnly(2026, 3, 15)));

    [Fact]
    public void Iban_IsWrittenInGroupsOfFour() =>
        Assert.Equal("NL00 TEST 0000 0000 01", DisplayText.Iban("NL00TEST0000000001"));
}
