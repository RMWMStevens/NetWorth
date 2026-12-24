namespace NetWorth.Lib;

/// <summary>
/// The field of a payment a learned rule keys on. The declaration order is the priority: the
/// categorizer tries the kinds in this order, the most specific first. The database stores the
/// number, so a new kind goes at the end.
/// </summary>
public enum RuleKind
{
    CreditorId,
    Iban,
    Name,
    Keyword,
}
