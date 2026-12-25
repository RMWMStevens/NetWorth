namespace NetWorth.Lib;

/// <summary>Where the period "All" starts.</summary>
public static class PeriodStart
{
    /// <summary>
    /// For a person, the first date of their own and the joint accounts. For the household, the later
    /// of the two people's first dates on their own accounts, so both are there from the start; when
    /// only one has data on an own account, theirs; when nobody has, that of the joint accounts.
    /// Without any account data, the first typed value.
    /// </summary>
    /// <param name="accounts">Per account its owner and the date of its first payment or saved month balance.</param>
    /// <param name="typed">The values typed by hand.</param>
    public static DateOnly? Of(
        IReadOnlyCollection<(AccountOwner Owner, DateOnly? From)> accounts,
        IEnumerable<(AccountOwner Owner, DateOnly Date)> typed,
        PersonFilter person)
    {
        DateOnly? From(Func<AccountOwner, bool> counts) => accounts.Where(account => counts(account.Owner)).Min(account => account.From);

        DateOnly? data;
        if (person == PersonFilter.Household)
        {
            var me = From(owner => owner == AccountOwner.Me);
            var partner = From(owner => owner == AccountOwner.Partner);
            data = me is { } mine && partner is { } theirs
                ? (mine > theirs ? mine : theirs)
                : me ?? partner ?? From(owner => owner == AccountOwner.Both);
        }
        else
        {
            data = From(owner => Shares.Of(owner, person) > 0);
        }

        return data ?? typed.Where(value => Shares.Of(value.Owner, person) > 0).Min(value => (DateOnly?)value.Date);
    }
}
