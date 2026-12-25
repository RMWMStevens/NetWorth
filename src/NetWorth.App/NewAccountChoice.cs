using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>The owner, level and name chosen for an account that is new to the database.</summary>
public readonly record struct NewAccountChoice(AccountOwner Owner, AccountLevel Level, string? Name = null);
