using NetWorth.Lib;

namespace NetWorth.Tests;

/// <summary>How typed values count.</summary>
public sealed class HandValuesTests
{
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
    public void SignedCents_OfAMortgage_IsNegativeAndAPensionIsNotCounted()
    {
        Assert.Equal(-50, HandValues.SignedCents(new HandValue(HandValueKind.Mortgage, AccountOwner.Me, new DateOnly(2026, 1, 1), 50)));
        Assert.False(HandValues.CountsInNetWorth(HandValueKind.Pension));
        Assert.True(HandValues.CountsInNetWorth(HandValueKind.Investments));
    }
}
