namespace NetWorth.Lib;

/// <summary>
/// Gives a payment its category, in this order: own transfer, the manual choice for the one
/// payment, the category saved with the row, then the learned rules from the most specific key to
/// the least, then nothing. Pure: every input comes in as a parameter. What it leaves open can get
/// a suggestion from <see cref="CategoryClassifier"/>, which is never saved.
/// </summary>
public static class Categorizer
{
    /// <summary>
    /// The category of one payment. <paramref name="householdIbanKeys"/> holds the
    /// <see cref="Ibans.KeyOf"/> of every account in the household; a payment to one of them is an
    /// own transfer. <paramref name="saved"/> is the category saved with the row (a Trade Republic
    /// row type, or computed at a level that hides the texts); it ranks above the rules.
    /// </summary>
    public static Categorization Of(PaymentFields fields, ISet<string> householdIbanKeys, IReadOnlyList<CategoryRule> rules, Category? manual, Category? saved)
    {
        if (fields.CounterpartyIban is { } iban && householdIbanKeys.Contains(Ibans.KeyOf(iban)))
        {
            return new Categorization(Category.OwnTransfer, CategoryWhy.OwnTransfer);
        }

        if (manual is { } choice)
        {
            return new Categorization(choice, CategoryWhy.Manual);
        }

        if (saved is { } kept)
        {
            return new Categorization(kept, CategoryWhy.Saved);
        }

        var processor = RuleKey.IsProcessorPayment(fields);
        foreach (var kind in Enum.GetValues<RuleKind>())
        {
            foreach (var rule in InMatchOrder(rules, kind))
            {
                if (Matches(rule, kind, fields, processor))
                {
                    return new Categorization(rule.Category, WhyOf(kind), MatchedRuleKey: rule.Key);
                }
            }
        }

        return new Categorization(null, null);
    }

    // Within one kind a rule with a payee name wins over one learned without a name, which wins
    // over a rule from before the payee name existed; within a pass the insertion order decides,
    // as before. Name and keyword rules keep a null payee name, so for them this is one pass.
    private static IEnumerable<CategoryRule> InMatchOrder(IReadOnlyList<CategoryRule> rules, RuleKind kind)
    {
        foreach (var rule in rules)
        {
            if (rule.Kind == kind && rule.PayeeName is { Length: > 0 })
            {
                yield return rule;
            }
        }

        foreach (var rule in rules)
        {
            if (rule.Kind == kind && rule.PayeeName is { Length: 0 })
            {
                yield return rule;
            }
        }

        foreach (var rule in rules)
        {
            if (rule.Kind == kind && rule.PayeeName is null)
            {
                yield return rule;
            }
        }
    }

    // A processor payment never matches an IBAN or creditor ID rule: one processor IBAN serves many
    // shops and one creditor ID collects for all of them, so such a rule would catch every shop.
    private static bool Matches(CategoryRule rule, RuleKind kind, PaymentFields fields, bool processor) => kind switch
    {
        RuleKind.CreditorId => !processor && fields.CreditorId is not null
            && RuleKey.IsSame(kind, rule.Key, fields.CreditorId) && PayeeMatches(rule.PayeeName, fields.CounterpartyName),
        RuleKind.Iban => !processor && fields.CounterpartyIban is not null
            && RuleKey.IsSame(kind, rule.Key, fields.CounterpartyIban) && PayeeMatches(rule.PayeeName, fields.CounterpartyName),
        RuleKind.Name => fields.CounterpartyName is not null
            && RuleKey.IsSame(kind, rule.Key, RuleKey.NameToMatch(fields.CounterpartyName)),
        RuleKind.Keyword => fields.Description is not null && fields.Description.Contains(rule.Key, StringComparison.OrdinalIgnoreCase),
        _ => false,
    };

    // A rule from before the payee name existed matches as before; one learned without a name
    // matches only payments without one; a named rule matches only payments with that name.
    private static bool PayeeMatches(string? payeeName, string? counterpartyName) =>
        payeeName is null
            ? true
            : payeeName.Length == 0
                ? string.IsNullOrEmpty(counterpartyName)
                : string.Equals(payeeName, counterpartyName, StringComparison.OrdinalIgnoreCase);

    private static CategoryWhy WhyOf(RuleKind kind) => kind switch
    {
        RuleKind.CreditorId => CategoryWhy.RuleCreditorId,
        RuleKind.Iban => CategoryWhy.RuleIban,
        RuleKind.Name => CategoryWhy.RuleName,
        RuleKind.Keyword => CategoryWhy.RuleKeyword,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "A rule kind without a why."),
    };
}
