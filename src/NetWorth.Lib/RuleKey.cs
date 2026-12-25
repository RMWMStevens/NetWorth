namespace NetWorth.Lib;

/// <summary>
/// The key a correction "always for this payee" saves: the most specific field the payment has. A
/// payment processor's IBAN or creditor ID never becomes a key, because one processor serves many
/// shops; on such a payment the rule keys on the shop name, else on the description as a keyword.
/// </summary>
public static class RuleKey
{
    // The processors the app knows by name. Real IBANs stay out of the repo (the data guard refuses
    // them), so the name in the counterparty or the description is what gives a processor payment away.
    private static readonly string[] ProcessorNames = ["mollie", "adyen", "buckaroo"];

    public static bool IsProcessorPayment(PaymentFields fields) =>
        ContainsProcessor(fields.CounterpartyName) || ContainsProcessor(fields.Description);

    public static bool IsProcessorName(string word) => ProcessorNames.Contains(word, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Whether two keys are the same rule key of a kind: the case is ignored, and an IBAN is
    /// compared without its spaces. Every place that asks "same rule" uses this one comparison.
    /// </summary>
    public static bool IsSame(RuleKind kind, string a, string b) => kind == RuleKind.Iban
        ? Ibans.KeyOf(a) == Ibans.KeyOf(b)
        : string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>The kind and key for a new rule, or null when the payment holds nothing a rule can key on.</summary>
    public static RuleKeyMatch? For(PaymentFields fields)
    {
        if (IsProcessorPayment(fields))
        {
            // One processor IBAN serves many shops and its creditor ID collects for all of them, so
            // neither keys a rule: the shop name does, else the description as a keyword.
            if (fields.CounterpartyName is { Length: > 0 } shopName && !ContainsProcessor(shopName))
            {
                return new RuleKeyMatch(RuleKind.Name, shopName);
            }

            if (fields.Description is { Length: > 0 } processorDescription)
            {
                return new RuleKeyMatch(RuleKind.Keyword, processorDescription);
            }

            return null;
        }

        if (fields.CreditorId is { Length: > 0 } creditorId)
        {
            return new RuleKeyMatch(RuleKind.CreditorId, creditorId);
        }

        if (fields.CounterpartyIban is { Length: > 0 } iban)
        {
            return new RuleKeyMatch(RuleKind.Iban, iban);
        }

        if (fields.CounterpartyName is { Length: > 0 } name)
        {
            return new RuleKeyMatch(RuleKind.Name, name);
        }

        if (fields.Description is { Length: > 0 } description)
        {
            return new RuleKeyMatch(RuleKind.Keyword, description);
        }

        return null;
    }

    private static bool ContainsProcessor(string? text) =>
        text is not null && ProcessorNames.Any(name => text.Contains(name, StringComparison.OrdinalIgnoreCase));
}
