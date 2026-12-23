using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace NetWorth.Lib;

/// <summary>A row with the key that detects it again and the hash of the content it saves.</summary>
public sealed record KeyedRow(RabobankRow Row, string DedupKey, string ContentHash);

/// <summary>
/// The dedup key: IBAN + currency + Volgnr, and without Volgnr a hash of the content plus a counter
/// for equal rows. The counter counts within one file, in row order, so importing a month, its year
/// and both again gives the same database. The hash covers only what the account's level saves, so
/// a re-import at the same level finds the same content.
/// </summary>
public static class ImportKey
{
    public static IReadOnlyList<KeyedRow> Assign(IReadOnlyList<RabobankRow> rows, AccountLevel level)
    {
        var counters = new Dictionary<string, int>(StringComparer.Ordinal);
        var keyed = new List<KeyedRow>();
        foreach (var row in rows)
        {
            var hash = ContentHashOf(row, level);
            string key;
            if (row.Volgnr is { Length: > 0 } volgnr)
            {
                key = "V:" + volgnr;
            }
            else
            {
                counters.TryGetValue(hash, out var count);
                counters[hash] = count + 1;
                key = string.Create(CultureInfo.InvariantCulture, $"H:{hash}#{count + 1}");
            }

            keyed.Add(new KeyedRow(row, key, hash));
        }

        return keyed;
    }

    private static string ContentHashOf(RabobankRow row, AccountLevel level)
    {
        var parts = new List<string>
        {
            row.BookingDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            row.ValueDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "",
            row.AmountCents.ToString(CultureInfo.InvariantCulture),
            row.BalanceAfterCents?.ToString(CultureInfo.InvariantCulture) ?? "",
        };
        if (level == AccountLevel.Everything)
        {
            parts.Add(row.CounterpartyIban ?? "");
            parts.Add(row.CounterpartyName ?? "");
            parts.Add(row.CreditorId ?? "");
            parts.Add(row.Description ?? "");
        }

        // Length-prefixed, so fields cannot shift into each other.
        var joined = string.Concat(parts.Select(part => part.Length.ToString(CultureInfo.InvariantCulture) + ":" + part));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(joined)));
    }
}
