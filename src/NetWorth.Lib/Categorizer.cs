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

        // The most specific kind wins. Within one, a rule that holds a payee name, also an empty one,
        // wins over a rule without one; then the rule saved last, so a correction wins over an older
        // rule that matches too.
        var processor = RuleKey.IsProcessorPayment(fields);
        var match = rules.Where(rule => Matches(rule, fields, processor))
            .OrderBy(RankOf)
            .ThenBy(rule => rule.PayeeName is null)
            .ThenByDescending(rule => rule.Id)
            .FirstOrDefault();

        return match is null
            ? new Categorization(null, null)
            : new Categorization(match.Category, WhyOf(match.Kind), MatchedRuleKey: match.Key);
    }

    // A name key that holds a service and no shop can only be older than that service's place on
    // the list. A correction makes a keyword rule there, so the two rank alike and the last one wins.
    private static RuleKind RankOf(CategoryRule rule) =>
        rule.Kind == RuleKind.Name && RuleKey.ContainsProcessor(rule.Key) && RuleKey.ShopNameOf(rule.Key) is not { Length: > 0 }
            ? RuleKind.Keyword
            : rule.Kind;

    // A processor payment never matches an IBAN or creditor ID rule: one processor IBAN serves many
    // shops and one creditor ID collects for all of them, so such a rule would catch every shop.
    private static bool Matches(CategoryRule rule, PaymentFields fields, bool processor) => rule.Kind switch
    {
        RuleKind.CreditorId => !processor && fields.CreditorId is not null
            && RuleKey.IsSame(rule.Kind, rule.Key, fields.CreditorId) && PayeeMatches(rule.PayeeName, fields.CounterpartyName),
        RuleKind.Iban => !processor && fields.CounterpartyIban is not null
            && RuleKey.IsSame(rule.Kind, rule.Key, fields.CounterpartyIban) && PayeeMatches(rule.PayeeName, fields.CounterpartyName),
        // A name key can be the whole payee name or the shop part of "{shop} via {service}".
        RuleKind.Name => fields.CounterpartyName is not null
            && (RuleKey.IsSame(rule.Kind, rule.Key, fields.CounterpartyName)
                || RuleKey.IsSame(rule.Kind, rule.Key, RuleKey.NameToMatch(fields.CounterpartyName))),
        RuleKind.Keyword => fields.Description is not null && RuleKey.KeywordMatches(rule.Key, fields.Description),
        _ => false,
    };

    // A rule without a payee name matches any payee; one with an empty name only payments without
    // one; else only payments with that name.
    private static bool PayeeMatches(string? payeeName, string? counterpartyName) =>
        payeeName is null || string.Equals(payeeName, counterpartyName ?? "", StringComparison.OrdinalIgnoreCase);

    private static CategoryWhy WhyOf(RuleKind kind) => kind switch
    {
        RuleKind.CreditorId => CategoryWhy.RuleCreditorId,
        RuleKind.Iban => CategoryWhy.RuleIban,
        RuleKind.Name => CategoryWhy.RuleName,
        RuleKind.Keyword => CategoryWhy.RuleKeyword,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "A rule kind without a why."),
    };
}
