namespace NetWorth.Lib;

/// <summary>
/// A learned rule: payments whose field matches the key get the category. The rule remembers the
/// account the correction came from, so a stricter level on that account can delete the rules that
/// hold its hidden texts. The Id is 0 before the rule is saved.
/// </summary>
public sealed record CategoryRule(long Id, long AccountId, RuleKind Kind, string Key, Category Category);
