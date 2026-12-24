namespace NetWorth.Lib;

/// <summary>
/// A value typed by hand, as it was on a date. The amount is never negative: a mortgage is the
/// debt. A pension is an amount per year.
/// </summary>
public sealed record HandValue(HandValueKind Kind, AccountOwner Owner, DateOnly Date, long Cents);
