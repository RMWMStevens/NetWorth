namespace NetWorth.Lib;

/// <summary>
/// The kind, key and payee name of a learned rule, as <see cref="RuleKey"/> chooses them for a
/// payment. <paramref name="PayeeName"/> is null for a name or keyword rule, whose key already is
/// the name or the words; for an IBAN or creditor ID rule it is the payee name, or empty when the
/// payment had none.
/// </summary>
public sealed record RuleKeyMatch(RuleKind Kind, string Key, string? PayeeName = null);
