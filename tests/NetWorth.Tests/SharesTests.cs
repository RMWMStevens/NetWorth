using NetWorth.Lib;

namespace NetWorth.Tests;

public class SharesTests
{
    [Theory]
    [InlineData(AccountOwner.Me, PersonFilter.Household, 1.0)]
    [InlineData(AccountOwner.Partner, PersonFilter.Household, 1.0)]
    [InlineData(AccountOwner.Both, PersonFilter.Household, 1.0)]
    [InlineData(AccountOwner.Me, PersonFilter.Me, 1.0)]
    [InlineData(AccountOwner.Both, PersonFilter.Me, 0.5)]
    [InlineData(AccountOwner.Partner, PersonFilter.Me, 0.0)]
    [InlineData(AccountOwner.Partner, PersonFilter.Partner, 1.0)]
    [InlineData(AccountOwner.Both, PersonFilter.Partner, 0.5)]
    [InlineData(AccountOwner.Me, PersonFilter.Partner, 0.0)]
    public void Of_AnyOwnerAndPerson_CountsTheRightShare(AccountOwner owner, PersonFilter person, double expected)
    {
        Assert.Equal(expected, Shares.Of(owner, person));
    }
}
