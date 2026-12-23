using System.Globalization;
using System.Text;

namespace NetWorth.Lib;

/// <summary>
/// Reads a Rabobank CSV export: Dutch or English header, columns by name, UTF-8 or Windows-1252,
/// several accounts in one file. Anything that is not a readable Rabobank export is refused with
/// <see cref="ErrorKind.NotARabobankCsv"/>, or <see cref="ErrorKind.MissingColumns"/> when the
/// header lacks a required column; the message shows no row.
/// </summary>
public static class RabobankCsvReader
{
    // The columns the app reads, each under its Dutch and its English name. The first six are
    // required: without them the file is not a Rabobank export. The English names come from the
    // beancount-rabobank reader (rabobank.py), read 2026-12-23.
    private static readonly (string Dutch, string English, bool Required)[] Columns =
    [
        ("IBAN/BBAN", "IBAN/BBAN", true),
        ("Munt", "Ccy", true),
        ("BIC", "BIC", true),
        ("Datum", "Date", true),
        ("Bedrag", "Amount", true),
        ("Saldo na trn", "Bal After Bkng", true),
        ("Volgnr", "Seq No", false),
        ("Rentedatum", "Value Date", false),
        ("Tegenrekening IBAN/BBAN", "Counterpty IBAN/BBAN", false),
        ("Naam tegenpartij", "Name Counterpty", false),
        ("Incassant ID", "Collector ID", false),
        ("Omschrijving-1", "Description-1", false),
        ("Omschrijving-2", "Description-2", false),
        ("Omschrijving-3", "Description-3", false),
    ];

    /// <summary>Reads a file that stays untouched: it opens read only.</summary>
    public static IReadOnlyList<RabobankRow> Read(string path) => Parse(File.ReadAllBytes(path));

    public static IReadOnlyList<RabobankRow> Parse(byte[] bytes)
    {
        var table = CsvParser.Parse(Decode(bytes));
        if (table.Count == 0)
        {
            throw Refused();
        }

        var header = table[0];
        var positions = PositionsOf(header);
        var rows = new List<RabobankRow>();
        foreach (var fields in table.Skip(1))
        {
            // A row that holds nothing at all carries no data; a row with another shape than the
            // header is not a Rabobank row.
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

        return rows;
    }

    private static KnownErrorException Refused() =>
        new(ErrorKind.NotARabobankCsv, "That file is not a Rabobank CSV export, or a row in it is unreadable. No row was read from it.");

    private static string Decode(byte[] bytes)
    {
        try
        {
            return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(bytes).TrimStart('\uFEFF');
        }
        catch (DecoderFallbackException)
        {
            return Windows1252.GetString(bytes);
        }
    }

    // The position of each column in this file, by name. A missing required column refuses the
    // file with the names of the missing columns; they are the app's own constants, so the refusal
    // shows no row of the file.
    private static int?[] PositionsOf(string[] header)
    {
        var byName = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var index = 0; index < header.Length; index++)
        {
            byName.TryAdd(header[index], index);
        }

        var positions = new int?[Columns.Length];
        var missing = new List<string>();
        for (var column = 0; column < Columns.Length; column++)
        {
            var (dutch, english, required) = Columns[column];
            var found = -1;
            if (byName.TryGetValue(dutch, out var at) || byName.TryGetValue(english, out at))
            {
                found = at;
            }

            if (found < 0 && required)
            {
                missing.Add(dutch == english ? dutch : string.Create(CultureInfo.InvariantCulture, $"{dutch} ({english})"));
            }

            positions[column] = found < 0 ? null : found;
        }

        if (missing.Count > 0)
        {
            throw new KnownErrorException(ErrorKind.MissingColumns, string.Join(", ", missing));
        }

        return positions;
    }

    private static RabobankRow RowOf(string[] fields, int?[] positions)
    {
        string Text(int column) => positions[column] is { } at ? fields[at].Trim() : "";

        // The description columns keep their own spaces: a space at a column's end is part of the
        // text the keyword rules will read. Only the joined result is trimmed.
        string Raw(int column) => positions[column] is { } at ? fields[at] : "";

        var iban = Text(0);
        var currency = Text(1);
        var date = Text(3);
        var amount = Text(4);
        if (iban.Length == 0 || currency.Length == 0 || date.Length == 0 || amount.Length == 0)
        {
            throw Refused();
        }

        var description = string.Concat(Raw(11), Raw(12), Raw(13)).Trim();
        return new RabobankRow
        {
            Iban = iban,
            Currency = currency,
            Volgnr = NullWhenEmpty(Text(6)),
            BookingDate = DateOf(date),
            ValueDate = Text(7) is { Length: > 0 } valueDate ? DateOf(valueDate) : null,
            AmountCents = CentsOf(amount),
            BalanceAfterCents = Text(5) is { Length: > 0 } balance ? CentsOf(balance) : null,
            CounterpartyIban = NullWhenEmpty(Text(8)),
            CounterpartyName = NullWhenEmpty(Text(9)),
            CreditorId = NullWhenEmpty(Text(10)),
            Description = NullWhenEmpty(description),
        };
    }

    private static string? NullWhenEmpty(string value) => value.Length == 0 ? null : value;

    private static DateOnly DateOf(string text) =>
        DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date
            : throw Refused();

    // Dutch notation: the comma separates the decimals and a sign comes first. A dot is refused:
    // the exports never use one, and reading it as a thousands group would misread a decimal point.
    private static long CentsOf(string text)
    {
        var sign = 1;
        if (text.StartsWith("+", StringComparison.Ordinal))
        {
            text = text[1..];
        }
        else if (text.StartsWith("-", StringComparison.Ordinal))
        {
            sign = -1;
            text = text[1..];
        }

        var comma = text.IndexOf(',', StringComparison.Ordinal);
        var whole = comma < 0 ? text : text[..comma];
        var decimals = comma < 0 ? "" : text[(comma + 1)..];
        if (whole.Length == 0 || !whole.All(char.IsAsciiDigit) || decimals.Length > 2 || !decimals.All(char.IsAsciiDigit))
        {
            throw Refused();
        }

        if (!long.TryParse(whole, NumberStyles.None, CultureInfo.InvariantCulture, out var euros) || euros > long.MaxValue / 100)
        {
            throw Refused();
        }

        var cents = decimals.Length == 0 ? 0 : int.Parse(decimals.PadRight(2, '0'), CultureInfo.InvariantCulture);
        return sign * (euros * 100 + cents);
    }
}
