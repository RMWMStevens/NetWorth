using System.Globalization;
using System.Text;

namespace NetWorth.Lib;

/// <summary>
/// Reads a Trade Republic transaction export: cash, card and securities in one file. The file names
/// no account and gives no balance. The amount of a row is what happens to the cash: amount, fee
/// and tax together. Trade Republic publishes no format; the shape follows libtraderepublic's
/// SCHEMA.md, read 2026-12-24. Refusals show no row.
/// </summary>
public static class TradeRepublicCsvReader
{
    /// <summary>The name a Trade Republic account gets, since the file holds no IBAN.</summary>
    public const string AccountName = "Trade Republic";

    private const string TransactionIdColumn = "transaction_id";

    private static readonly string[] Required = ["datetime", "date", "category", "type", "amount", "currency", TransactionIdColumn];

    /// <summary>Whether the header line is that of a Trade Republic export.</summary>
    public static bool Is(byte[] bytes)
    {
        var end = Array.IndexOf(bytes, (byte)'\n');
        var header = Encoding.UTF8.GetString(bytes, 0, end < 0 ? bytes.Length : end);
        return header.Contains(TransactionIdColumn, StringComparison.Ordinal);
    }

    /// <summary>The rows, oldest first.</summary>
    public static IReadOnlyList<ImportRow> Parse(byte[] bytes)
    {
        var table = CsvParser.Parse(Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF'));
        if (table.Count == 0)
        {
            throw Refused();
        }

        var header = table[0];
        var positions = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var index = 0; index < header.Length; index++)
        {
            positions.TryAdd(header[index], index);
        }

        var missing = Required.Where(column => !positions.ContainsKey(column)).ToList();
        if (missing.Count > 0)
        {
            throw new KnownErrorException(ErrorKind.MissingColumns, string.Join(", ", missing), missing);
        }

        var rows = new List<ImportRow>();
        foreach (var fields in table.Skip(1))
        {
            if (fields.All(string.IsNullOrWhiteSpace))
            {
                continue;
            }

            if (fields.Length != header.Length)
            {
                throw Refused();
            }

            rows.Add(RowOf(fields, positions));
        }

        // A stable sort: rows of one day keep the order of the file.
        return rows.OrderBy(row => row.BookingDate).ToList();
    }

    private static ImportRow RowOf(string[] fields, Dictionary<string, int> positions)
    {
        string Text(string column) => positions.TryGetValue(column, out var at) ? fields[at].Trim() : "";

        var type = Text("type");
        if (type.Length == 0 || !DateOnly.TryParseExact(Text("date"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            throw Refused();
        }

        // An empty currency is what a corporate action has; the account is in euros.
        var currency = Text("currency");
        var note = Text("description") is { Length: > 0 } description ? description : Text("payment_reference");
        return new ImportRow
        {
            Iban = AccountName,
            Currency = currency.Length == 0 ? "EUR" : currency,
            BookingDate = date,
            AmountCents = CentsOf(Text("amount"), Text("fee"), Text("tax")),
            CounterpartyIban = NullWhenEmpty(Text("counterparty_iban")),
            CounterpartyName = NullWhenEmpty(Text("counterparty_name")) ?? NullWhenEmpty(Text("name")),
            // The type stays in front, so a type the app does not know is still to be seen.
            Description = note.Length == 0 ? type : $"{type}: {note}",
            TransactionId = NullWhenEmpty(Text(TransactionIdColumn)),
            FixedCategory = FixedCategoryOf(Text("category"), type),
        };
    }

    /// <summary>
    /// Whether a row is a bank transfer, so that its counterparty is a bank account's holder and not
    /// a fund, a shop or a creditor. <paramref name="description"/> starts with the row type.
    /// </summary>
    public static bool IsTransfer(string? description) =>
        description is not null
        && description.StartsWith("TRANSFER_", StringComparison.Ordinal)
        && !description.StartsWith("TRANSFER_DIRECT_DEBIT", StringComparison.Ordinal);

    // What the type alone settles. Buying and selling moves own money between cash and investments;
    // the other types go through the rules like any payment.
    private static Category? FixedCategoryOf(string category, string type) => type switch
    {
        "DIVIDEND" or "INTEREST_PAYMENT" or "BENEFITS_SAVEBACK" => Category.Income,
        "PRIVATE_MARKET_BUY" or "CUSTOMER_INPAYMENT" or "FINAL_MATURITY" or "LIQUIDATION_PROCEEDS" => Category.OwnTransfer,
        _ => category is "TRADING" or "CORPORATE_ACTION" ? Category.OwnTransfer : null,
    };

    // Decimals with a dot, empty when there is none. The sum is rounded to whole cents, half away
    // from zero.
    private static long CentsOf(params string[] parts)
    {
        var sum = 0m;
        foreach (var part in parts)
        {
            if (part.Length == 0)
            {
                continue;
            }

            if (!decimal.TryParse(part, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)
                || Math.Abs(value) > 1_000_000_000_000m)
            {
                throw Refused();
            }

            sum += value;
        }

        return (long)Math.Round(sum * 100, MidpointRounding.AwayFromZero);
    }

    private static string? NullWhenEmpty(string value) => value.Length == 0 ? null : value;

    private static KnownErrorException Refused() =>
        new(ErrorKind.NotATradeRepublicCsv, "That file is not a Trade Republic export, or a row in it is unreadable. No row was read from it.");
}
