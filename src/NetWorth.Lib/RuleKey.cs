namespace NetWorth.Lib;

/// <summary>
/// The key a correction "always for this payee" saves: the most specific field the payment has. A
/// payment processor's IBAN or creditor ID never becomes a key on its own, because one processor
/// serves many shops; on such a payment the rule keys on the shop name, else on words from the
/// description as a keyword. A rule on an IBAN or creditor ID also holds the payee name, so two
/// shops on one unknown service's IBAN keep their own rule.
/// </summary>
public static class RuleKey
{
    // The processors the app knows by name. Real IBANs stay out of the repo (the data guard refuses
    // them), so the name in the counterparty or the description is what gives a processor payment away.
    private static readonly string[] ProcessorNames =
    [
        "online payment platform", "multisafepay", "gocardless", "targetpay", "digiwallet",
        "buckaroo", "afterpay", "klarna", "riverty", "icepay", "paypal", "stripe", "tikkie",
        "mollie", "adyen", "sisow", "pay.nl", "ppro",
    ];

    public static bool IsProcessorPayment(PaymentFields fields) =>
        ContainsProcessor(fields.CounterpartyName) || ContainsProcessor(fields.Description);

    /// <summary>
    /// Whether two keys are the same rule key of a kind: the case is ignored, and an IBAN is
    /// compared without its spaces. Every place that asks "same rule" uses this one comparison.
    /// </summary>
    public static bool IsSame(RuleKind kind, string a, string b) => kind == RuleKind.Iban
        ? Ibans.KeyOf(a) == Ibans.KeyOf(b)
        : string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether two payee names of a rule are the same: null equals null, else the case is ignored.</summary>
    public static bool IsSamePayee(string? a, string? b) =>
        string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>The kind, key and payee name for a new rule, or null when the payment holds nothing a rule can key on.</summary>
    public static RuleKeyMatch? For(PaymentFields fields)
    {
        if (IsProcessorPayment(fields))
        {
            // One processor IBAN serves many shops and its creditor ID collects for all of them, so
            // neither keys a rule: the shop name does, else the description as a keyword.
            if (ShopNameOf(fields.CounterpartyName) is { Length: > 0 } shop)
            {
                return new RuleKeyMatch(RuleKind.Name, shop);
            }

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

        // A rule on an IBAN or creditor ID holds the payee name too, so it changes only payments
        // with both the same; learned without a name, it matches only payments without one.
        var payeeName = fields.CounterpartyName ?? "";

        if (fields.CreditorId is { Length: > 0 } creditorId)
        {
            return new RuleKeyMatch(RuleKind.CreditorId, creditorId, payeeName);
        }

        if (fields.CounterpartyIban is { Length: > 0 } iban)
        {
            return new RuleKeyMatch(RuleKind.Iban, iban, payeeName);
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

    /// <summary>
    /// The shop part of a payee named "{shop} via {service}" or "{shop} by {service}", with a
    /// service the app knows, or null when the name has no such suffix.
    /// </summary>
    public static string? ShopNameOf(string? counterpartyName)
    {
        if (counterpartyName is null)
        {
            return null;
        }

        foreach (var service in ProcessorNames)
        {
            foreach (var link in new[] { " via ", " by " })
            {
                var suffix = link + service;
                if (counterpartyName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                {
                    var shop = counterpartyName[..^suffix.Length].TrimEnd();
                    return shop.Length > 0 ? shop : null;
                }
            }
        }

        return null;
    }

    /// <summary>The payee name a name rule compares with: without a "via"/"by" suffix that names a known service.</summary>
    public static string NameToMatch(string counterpartyName) => ShopNameOf(counterpartyName) ?? counterpartyName;

    /// <summary>Whether the text holds the name of a payment processor, as a whole word: "Stripes" is not Stripe.</summary>
    public static bool ContainsProcessor(string? text)
    {
        if (text is null)
        {
            return false;
        }

        var normalized = Normalized(text);
        return ProcessorNames.Any(name => WholeWordsAt(normalized, name).Any());
    }

    /// <summary>
    /// The text with zeros where a processor's name stands, so what is left of a name reads as a
    /// number, not as words. A name of several words is found too: runs of whitespace count as one.
    /// </summary>
    public static string MaskProcessors(string text)
    {
        var normalized = Normalized(text);
        var masked = normalized.ToCharArray();
        foreach (var name in ProcessorNames)
        {
            foreach (var at in WholeWordsAt(normalized, name))
            {
                for (var index = at; index < at + name.Length; index++)
                {
                    if (masked[index] != ' ')
                    {
                        masked[index] = '0';
                    }
                }
            }
        }

        return new string(masked);
    }

    /// <summary>
    /// The words a keyword rule starts with: the longest run of words in the description without
    /// digits or a processor's name. An order number or the service's own name breaks the run.
    /// </summary>
    public static string KeywordDefault(string? description)
    {
        var best = "";
        var run = new List<string>();
        foreach (var token in WordsOf(description is null ? null : MaskProcessors(description)))
        {
            if (token.Any(char.IsDigit))
            {
                best = LongerOf(best, run);
                run.Clear();
                continue;
            }

            run.Add(token);
        }

        return LongerOf(best, run);

        static string LongerOf(string best, List<string> run)
        {
            var joined = string.Join(' ', run);
            return joined.Length > best.Length ? joined : best;
        }
    }

    /// <summary>
    /// Whether a keyword text can save a rule: at least 3 letters or digits, and contained in this
    /// payment's description.
    /// </summary>
    public static bool KeywordIsUsable(string? text, string? description) =>
        text is not null
        && description is not null
        && text.Count(char.IsLetterOrDigit) >= 3
        && KeywordMatches(text, description);

    /// <summary>Whether a description holds the words of a keyword rule: the case and the number of spaces are ignored.</summary>
    public static bool KeywordMatches(string keyword, string description) =>
        Normalized(description).Contains(Normalized(keyword), StringComparison.OrdinalIgnoreCase);

    // Whitespace runs count as one space, so a text typed with single spaces still matches. Most
    // texts are like that already, and matching runs for every payment and rule, so those are
    // returned as they are.
    private static string Normalized(string text) => IsNormalized(text) ? text : string.Join(' ', WordsOf(text));

    private static bool IsNormalized(string text)
    {
        var afterSpace = true;
        foreach (var c in text)
        {
            if (char.IsWhiteSpace(c) && (c != ' ' || afterSpace))
            {
                return false;
            }

            afterSpace = c == ' ';
        }

        return text.Length == 0 || !afterSpace;
    }

    private static string[] WordsOf(string? text) =>
        text is null ? [] : text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    // Where the text holds the word as a whole word.
    private static IEnumerable<int> WholeWordsAt(string text, string word)
    {
        for (var at = text.IndexOf(word, StringComparison.OrdinalIgnoreCase); at >= 0; at = text.IndexOf(word, at + 1, StringComparison.OrdinalIgnoreCase))
        {
            var before = at == 0 ? '\0' : text[at - 1];
            var after = at + word.Length >= text.Length ? '\0' : text[at + word.Length];
            if (!char.IsLetterOrDigit(before) && !char.IsLetterOrDigit(after))
            {
                yield return at;
            }
        }
    }
}
