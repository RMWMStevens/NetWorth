namespace NetWorth.Lib;

/// <summary>
/// The categories a payment can get, in the order of the tree: the Nibud groups first, then income
/// and own transfer, which sit outside the tree, then moved, money sent to an investment platform.
/// The database stores the number, so new categories go at the end, never between existing ones.
/// </summary>
public enum Category
{
    Housing,
    Energy,
    Insurance,
    Phone,
    Tax,
    Holiday,
    Personal,
    Gifts,
    Groceries,
    Leisure,
    Transport,
    Income,
    OwnTransfer,
    Moved,
}
