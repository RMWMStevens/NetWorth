namespace NetWorth.Lib;

/// <summary>
/// A learned rule: payments whose field matches the key get the category. The rule remembers the
/// account the correction came from, so a stricter level on that account can delete the rules that
/// hold its hidden texts. The Id is 0 before the rule is saved.
/// <paramref name="PayeeName"/> narrows a rule on an IBAN or creditor ID to payments with that
/// payee name too: null is a rule from before that column existed, which matches as before; an
/// empty text matches only payments without a payee name. A name or keyword rule keeps it null.
/// </summary>
public sealed record CategoryRule(long Id, long AccountId, RuleKind Kind, string Key, Category Category, string? PayeeName = null);
