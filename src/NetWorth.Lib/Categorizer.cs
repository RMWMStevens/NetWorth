namespace NetWorth.Lib;

/// <summary>
/// Gives a payment its category, in the order of R11: own transfer, the manual choice for the one
/// payment, then the learned rules from the most specific key to the least, then nothing (the
/// classifier comes in a later PR). Pure: every input comes in as a parameter.
/// </summary>
public static class Categorizer
{
    /// <summary>
    /// The category of one payment. <paramref name="householdIbanKeys"/> holds the
    /// <see cref="Ibans.KeyOf"/> of every account in the household; a payment to one of them is an
    /// own transfer.
    /// </summary>
    public static Categorization Of(PaymentFields fields, ISet<string> householdIbanKeys, IReadOnlyList<CategoryRule> rules, Category? manual)
    {
        if (fields.CounterpartyIban is { } iban && householdIbanKeys.Contains(Ibans.KeyOf(iban)))
        {
            return new Categorization(Category.OwnTransfer, CategoryWhy.OwnTransfer);
        }

        if (manual is { } choice)
        {
            return new Categorization(choice, CategoryWhy.Manual);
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
        RuleKind.CreditorId => !processor && fields.CreditorId is not null && string.Equals(fields.CreditorId, key, StringComparison.OrdinalIgnoreCase),
        RuleKind.Iban => !processor && fields.CounterpartyIban is not null && Ibans.KeyOf(fields.CounterpartyIban) == Ibans.KeyOf(key),
        RuleKind.Name => fields.CounterpartyName is not null && string.Equals(fields.CounterpartyName, key, StringComparison.OrdinalIgnoreCase),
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
