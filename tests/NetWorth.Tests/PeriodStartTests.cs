using NetWorth.Lib;

namespace NetWorth.Tests;

/// <summary>Where the period "All" starts, per person.</summary>
public sealed class PeriodStartTests
{
    private static readonly DateOnly Joint = new(2018, 1, 1);
    private static readonly DateOnly Mine = new(2019, 2, 2);
    private static readonly DateOnly Theirs = new(2020, 3, 3);
    private static readonly DateOnly Typed = new(2015, 5, 5);

    private static (AccountOwner, DateOnly? From)[] All =>
        [(AccountOwner.Both, Joint), (AccountOwner.Me, Mine), (AccountOwner.Partner, Theirs)];

    [Fact]
    public void Of_APerson_IsTheirFirstDateWithTheJointAccounts()
    {
        Assert.Equal(Joint, PeriodStart.Of(All, [], PersonFilter.Me));
        Assert.Equal(Mine, PeriodStart.Of([(AccountOwner.Me, Mine), (AccountOwner.Partner, Theirs)], [], PersonFilter.Me));
    }

    [Fact]
    public void Of_TheHousehold_IsTheLaterOfTheTwoOwnFirstDates() =>
        Assert.Equal(Theirs, PeriodStart.Of(All, [], PersonFilter.Household));

    [Fact]
    public void Of_TheHouseholdWhenOnlyOneHasData_IsThatPersons() =>
        Assert.Equal(Mine, PeriodStart.Of([(AccountOwner.Both, Joint), (AccountOwner.Me, Mine), (AccountOwner.Partner, null)], [], PersonFilter.Household));

    [Fact]
    public void Of_TheHouseholdWithOnlyJointData_IsTheFirstJointDate() =>
        Assert.Equal(Joint, PeriodStart.Of([(AccountOwner.Both, Joint), (AccountOwner.Me, null)], [], PersonFilter.Household));

    [Fact]
    public void Of_WithoutAccountData_IsTheFirstTypedValueOfThePerson()
    {
        (AccountOwner, DateOnly)[] typed = [(AccountOwner.Partner, Typed), (AccountOwner.Me, Mine)];

        Assert.Equal(Typed, PeriodStart.Of([], typed, PersonFilter.Household));
        Assert.Equal(Mine, PeriodStart.Of([], typed, PersonFilter.Me));
        Assert.Null(PeriodStart.Of([], [], PersonFilter.Household));
    }
}
