namespace NetWorth.Lib;

/// <summary>What the household may see of an account. The order is the order of strictness.</summary>
public enum AccountLevel
{
    Everything,
    AmountsAndCategories,
    BalancesOnly,
}
