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
            foreach (var rule in rules)
            {
                if (rule.Kind == kind && Matches(rule.Key, kind, fields, processor))
                {
                    return new Categorization(rule.Category, WhyOf(kind));
                }
            }
        }

        return new Categorization(null, null);
    }

    // A processor payment never matches an IBAN or creditor ID rule: one processor IBAN serves many
    // shops and one creditor ID collects for all of them, so such a rule would catch every shop.
    private static bool Matches(string key, RuleKind kind, PaymentFields fields, bool processor) => kind switch
    {
        RuleKind.CreditorId => !processor && fields.CreditorId is not null && RuleKey.IsSame(kind, key, fields.CreditorId),
        RuleKind.Iban => !processor && fields.CounterpartyIban is not null && RuleKey.IsSame(kind, key, fields.CounterpartyIban),
        RuleKind.Name => fields.CounterpartyName is not null && RuleKey.IsSame(kind, key, fields.CounterpartyName),
        RuleKind.Keyword => fields.Description is not null && fields.Description.Contains(key, StringComparison.OrdinalIgnoreCase),
        _ => false,
    };

    private static CategoryWhy WhyOf(RuleKind kind) => kind switch
    {
        RuleKind.CreditorId => CategoryWhy.RuleCreditorId,
        RuleKind.Iban => CategoryWhy.RuleIban,
        RuleKind.Name => CategoryWhy.RuleName,
        RuleKind.Keyword => CategoryWhy.RuleKeyword,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "A rule kind without a why."),
    };
}
