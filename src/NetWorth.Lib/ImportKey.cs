using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace NetWorth.Lib;

/// <summary>
/// The dedup key within an account: the transaction id or the Volgnr, and without either a hash of
/// the content plus a counter for equal rows. The counter counts within one file, in row order, so importing a month, its year
/// and both again gives the same database. The fallback key covers only what every level saves, so
/// a level change keeps the keys of the rows already stored. The content hash covers what the
/// account's level saves, so a re-import at the same level finds the same content.
/// </summary>
public static class ImportKey
{
    public static IReadOnlyList<KeyedRow> Assign(IReadOnlyList<ImportRow> rows, AccountLevel level)
    {
        var counters = new Dictionary<string, int>(StringComparer.Ordinal);
        var keyed = new List<KeyedRow>();
        foreach (var row in rows)
        {
            var hash = ContentHashOf(row, level);
            string key;
            if (row.TransactionId is { Length: > 0 } id)
            {
                key = OfTransactionId(id);
            }
            else if (row.Volgnr is { Length: > 0 } volgnr)
            {
                key = "V:" + volgnr;
            }
            else
            {
                var fallback = SavedFieldsHashOf(row);
                counters.TryGetValue(fallback, out var count);
                counters[fallback] = count + 1;
                key = string.Create(CultureInfo.InvariantCulture, $"H:{fallback}#{count + 1}");
            }

            keyed.Add(new KeyedRow(row, key, hash));
        }

        return keyed;
    }

    /// <summary>The dedup key of a row that has a transaction id.</summary>
    public static string OfTransactionId(string id) => "T:" + id;

    /// <summary>The hash of what every level saves: the dates, the amount and the balance after.</summary>
    public static string SavedFieldsHashOf(ImportRow row) => HashOf(
        row.BookingDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        row.ValueDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "",
        row.AmountCents.ToString(CultureInfo.InvariantCulture),
        row.BalanceAfterCents?.ToString(CultureInfo.InvariantCulture) ?? "");

    /// <summary>The hash of what the level saves. Below Everything that is what every level saves.</summary>
    public static string ContentHashOf(ImportRow row, AccountLevel level) =>
        level == AccountLevel.Everything
            ? HashOf(
                row.BookingDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                row.ValueDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "",
                row.AmountCents.ToString(CultureInfo.InvariantCulture),
                row.BalanceAfterCents?.ToString(CultureInfo.InvariantCulture) ?? "",
                row.CounterpartyIban ?? "",
                row.CounterpartyName ?? "",
                row.CreditorId ?? "",
                row.Description ?? "")
            : SavedFieldsHashOf(row);

    // Length-prefixed, so fields cannot shift into each other.
    private static string HashOf(params string[] parts)
    {
        var joined = string.Concat(parts.Select(part => part.Length.ToString(CultureInfo.InvariantCulture) + ":" + part));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(joined)));
    }
}
