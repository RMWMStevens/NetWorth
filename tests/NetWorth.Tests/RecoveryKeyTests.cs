using NetWorth.DAL;

namespace NetWorth.Tests;

public sealed class RecoveryKeyTests
{
    [Fact]
    public void ToString_ThenParse_GivesTheSameKey()
    {
        var key = RecoveryKey.Generate();

        var parsed = RecoveryKey.Parse(key.ToString());

        Assert.Equal(key.ToString(), parsed.ToString());
    }

    [Fact]
    public void ToString_HasEightGroupsOfFiveHexCharacters()
    {
        var text = RecoveryKey.Generate().ToString();

        var groups = text.Split('-');
        Assert.Equal(8, groups.Length);
        Assert.All(groups, group => Assert.Equal(5, group.Length));
        Assert.All(groups, group => Assert.Matches("^[0-9A-F]{5}$", group));
    }

    [Fact]
    public void Parse_IgnoresDashesSpacesAndCase()
    {
        var key = RecoveryKey.Generate();
        var plain = key.ToString().Replace("-", " ").ToLowerInvariant();

        Assert.Equal(key.ToString(), RecoveryKey.Parse(plain).ToString());
    }

    [Theory]
    [InlineData("A3F9C")]
    [InlineData("A3F9C-A3F9C-A3F9C-A3F9C-A3F9C-A3F9C")]
    [InlineData("ZZZZZ-A3F9C-A3F9C-A3F9C-A3F9C-A3F9C-A3F9C-A3F9C")]
    public void Parse_WhatIsNotAKey_Throws(string text)
    {
        Assert.Throws<WrongRecoveryKeyException>(() => RecoveryKey.Parse(text));
    }
}
