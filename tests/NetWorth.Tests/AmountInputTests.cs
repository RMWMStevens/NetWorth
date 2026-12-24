using NetWorth.Lib;

namespace NetWorth.Tests;

/// <summary>How a typed amount is read.</summary>
public sealed class AmountInputTests
{
    [Theory]
    [InlineData("412000", 41_200_000)]
    [InlineData("412.000", 41_200_000)]
    [InlineData(" € 412.000,50 ", 41_200_050)]
    [InlineData("1.234.567,5", 123_456_750)]
    [InlineData("0", 0)]
    public void TryParse_DutchNotation_ReadsTheCents(string typed, long cents)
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
    public void TryParse_WhatCouldBeReadWrong_IsRefused(string typed) => Assert.False(AmountInput.TryParse(typed, out _));
}
