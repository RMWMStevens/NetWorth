using NetWorth.Lib;

namespace NetWorth.DAL;

/// <summary>
/// An account of the household that has no bank file: its IBAN as <c>Ibans.KeyOf</c> gives it, the
/// name typed for it (empty when none was typed), and whose it is, null when that is not said.
/// </summary>
public sealed record OwnIban(string Iban, string Name, AccountOwner? Owner = null);
