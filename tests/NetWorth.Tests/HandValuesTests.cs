using NetWorth.Lib;

namespace NetWorth.Tests;

/// <summary>How typed values count, and how a typed amount is read.</summary>
public sealed class HandValuesTests
{
    [Theory]
    [InlineData("412000", 41_200_000)]
    [InlineData("412.000", 41_200_000)]
    [InlineData(" € 412.000,50 ", 41_200_050)]
    [InlineData("1.234.567,5", 123_456_750)]
    [InlineData("0", 0)]
    public void TryParse_ReadsDutchAmounts(string typed, long cents)
    {
        Assert.True(AmountInput.TryParse(typed, out var read));
        Assert.Equal(cents, read);
    }

    [Theory]
    [InlineData("")]
    [InlineData("-5")]
    [InlineData("1234.50")]
    [InlineData("12,345")]
    [InlineData("412,000.50")]
    [InlineData("1234567890123")]
    public void TryParse_RefusesWhatItCouldReadWrong(string typed) => Assert.False(AmountInput.TryParse(typed, out _));

    [Fact]
    public void LatestPerItem_TakesTheNewestValueOnOrBeforeTheDate()
    {
        HandValue[] values =
        [
            new(HandValueKind.House, AccountOwner.Both, new DateOnly(2025, 1, 1), 100),
            new(HandValueKind.House, AccountOwner.Both, new DateOnly(2026, 3, 1), 200),
            new(HandValueKind.Mortgage, AccountOwner.Both, new DateOnly(2026, 3, 1), 50),
        ];

        Assert.Equal([200L, 50L], HandValues.LatestPerItem(values).Select(value => value.Cents));
        Assert.Equal([100L], HandValues.LatestPerItem(values, new DateOnly(2026, 1, 1)).Select(value => value.Cents));
    }

    [Fact]
    public void AMortgageLowersTheNetWorth_AndAPensionIsNotInIt()
    {
        Assert.Equal(-50, HandValues.SignedCents(new HandValue(HandValueKind.Mortgage, AccountOwner.Me, new DateOnly(2026, 1, 1), 50)));
        Assert.False(HandValues.CountsInNetWorth(HandValueKind.Pension));
        Assert.True(HandValues.CountsInNetWorth(HandValueKind.Investments));
    }
}
