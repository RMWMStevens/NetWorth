namespace NetWorth.Lib;

/// <summary>The kind and key of a learned rule, as <see cref="RuleKey"/> chooses them for a payment.</summary>
public sealed record RuleKeyMatch(RuleKind Kind, string Key);
