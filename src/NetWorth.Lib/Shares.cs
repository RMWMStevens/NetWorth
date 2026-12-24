namespace NetWorth.Lib;

/// <summary>
/// The part of an account a person filter counts. A joint account counts for half when one person
/// is picked (the mockup's "joint accounts count for half"); the other person's own account counts
/// for nothing.
/// </summary>
public static class Shares
{
    public static double Of(AccountOwner owner, PersonFilter person) => (owner, person) switch
    {
        (_, PersonFilter.Household) => 1.0,
        (AccountOwner.Both, _) => 0.5,
        (AccountOwner.Me, PersonFilter.Me) => 1.0,
        (AccountOwner.Partner, PersonFilter.Partner) => 1.0,
        _ => 0.0,
    };
}
