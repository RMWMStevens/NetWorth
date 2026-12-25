namespace NetWorth.Lib;

/// <summary>
/// The local classifier: naive Bayes over the words of the payee and the description, learned from
/// the payments that have a category. Nothing is saved or sent: it learns again on each read. A
/// word that more than half of the categories share, such as the fixed words of a card payment,
/// says nothing and does not count. A payee name that holds a payment processor's name does not
/// count either, and neither does the processor's name in a description.
/// </summary>
public sealed class CategoryClassifier
{
    private const int MinWordLength = 3;

    // Per word, how many payments of each category hold it.
    private readonly Dictionary<string, int[]> _words = new(StringComparer.OrdinalIgnoreCase);
    private readonly int[] _payments = new int[Categories.All.Count];
    private readonly long[] _wordsPerCategory = new long[Categories.All.Count];

    private CategoryClassifier()
    {
    }

    public static CategoryClassifier Learn(IEnumerable<(PaymentFields Fields, Category Category)> examples)
    {
        var classifier = new CategoryClassifier();
        foreach (var (fields, category) in examples)
        {
            var index = (int)category;
            var words = WordsOf(fields);
            foreach (var word in words)
            {
                if (!classifier._words.TryGetValue(word, out var counts))
                {
                    classifier._words.Add(word, counts = new int[Categories.All.Count]);
                }

                counts[index]++;
                classifier._wordsPerCategory[index]++;
            }

            // A payment without a word teaches nothing, so it does not weigh its category either.
            if (words.Count > 0)
            {
                classifier._payments[index]++;
            }
        }

        return classifier;
    }

    /// <summary>
    /// The category the words of a payment point to, or null when there is nothing to go on: fewer
    /// than two categories learned, or no word that tells them apart.
    /// </summary>
    public CategoryGuess? Guess(PaymentFields fields)
    {
        var learned = _payments.Count(payments => payments > 0);
        if (learned < 2)
        {
            return null;
        }

        var telling = new List<int[]>();
        foreach (var word in WordsOf(fields))
        {
            if (_words.TryGetValue(word, out var counts) && counts.Count(count => count > 0) * 2 <= learned)
            {
                telling.Add(counts);
            }
        }

        if (telling.Count == 0)
        {
            return null;
        }

        var total = (double)_payments.Sum();
        var scores = new double[_payments.Length];
        var best = -1;
        for (var category = 0; category < scores.Length; category++)
        {
            if (_payments[category] == 0)
            {
                scores[category] = double.NegativeInfinity;
                continue;
            }

            var score = Math.Log(_payments[category] / total);
            foreach (var counts in telling)
            {
                // Each count starts at one, so a word unknown to a category does not rule it out.
                score += Math.Log((counts[category] + 1.0) / (_wordsPerCategory[category] + _words.Count));
            }

            scores[category] = score;
            if (best < 0 || score > scores[best])
            {
                best = category;
            }
        }

        var sure = 1 / scores.Sum(score => Math.Exp(score - scores[best]));
        return new CategoryGuess((Category)best, sure);
    }

    // The words of the payee and the description, each once: runs of letters, so dates, terminal
    // numbers and references drop out.
    private static HashSet<string> WordsOf(PaymentFields fields)
    {
        var words = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // A processor's own payee name, such as a foundation behind it, is the same for many shops.
        // A payee named "{shop} via {service}" still teaches the shop's words.
        var payee = RuleKey.ShopNameOf(fields.CounterpartyName) ?? fields.CounterpartyName;
        if (!RuleKey.ContainsProcessor(payee))
        {
            AddWords(words, payee);
        }

        AddWords(words, fields.Description);
        return words;
    }

    private static void AddWords(HashSet<string> words, string? text)
    {
        if (text is null)
        {
            return;
        }

        var start = 0;
        for (var index = 0; index <= text.Length; index++)
        {
            if (index < text.Length && char.IsLetter(text[index]))
            {
                continue;
            }

            if (index - start >= MinWordLength)
            {
                var word = text[start..index];
                if (!RuleKey.ContainsProcessor(word))
                {
                    words.Add(word);
                }
            }

            start = index + 1;
        }
    }
}
