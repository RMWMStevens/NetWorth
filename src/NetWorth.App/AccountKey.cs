using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>The IBAN and currency that together name an account in a file.</summary>
public readonly record struct AccountKey(string Iban, string Currency);
