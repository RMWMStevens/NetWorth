namespace NetWorth.Lib;

/// <summary>
/// What a picked file proves about whose account it is. <paramref name="Owner"/> is null when
/// nothing proves an owner. <paramref name="Iban"/> is the proving IBAN, as <see cref="Ibans.KeyOf"/>
/// gives it, when an IBAN proves; <paramref name="Name"/> is the most used name in the file's
/// transfers, as written there, whether it proves or only shows on the screen.
/// </summary>
public sealed record OwnerProof(AccountOwner? Owner, string? Iban, string? Name);
