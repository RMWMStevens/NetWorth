using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>The owner and level chosen for an account that is new to the database.</summary>
public readonly record struct NewAccountChoice(AccountOwner Owner, AccountLevel Level);
