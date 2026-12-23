using System.Text;
using NetWorth.Lib;

namespace NetWorth.Tests;

/// <summary>The Rabobank reader: both headers, both encodings, several accounts, refusals that show no row.</summary>
public sealed class RabobankCsvReaderTests
{
    [Fact]
    public void Parse_DutchFile_ReadsEveryRowByColumnName()
    {
        var rows = RabobankCsvReader.Parse(TestFiles.BytesOf("rabobank.csv"));

        Assert.Equal(5, rows.Count);
        var first = rows[0];
        Assert.Equal("NL00TEST0000000001", first.Iban);
        Assert.Equal("EUR", first.Currency);
        Assert.Equal("1", first.Volgnr);
        Assert.Equal(new DateOnly(2026, 1, 2), first.BookingDate);
        Assert.Equal(100000, first.AmountCents);
        Assert.Equal(100000, first.BalanceAfterCents);
        Assert.Equal("NL00TEST0000000002", first.CounterpartyIban);
        Assert.Equal("Werkgever Voorbeeld BV", first.CounterpartyName);
        Assert.Equal("Salaris januari", first.Description);
        Assert.Null(rows[0].ValueDate);
        Assert.Equal(new DateOnly(2026, 1, 31), rows[4].ValueDate);
    }

    [Fact]
    public void Parse_EnglishFileWithReorderedColumns_ReadsTheSameRows()
    {
        var dutch = RabobankCsvReader.Parse(TestFiles.BytesOf("rabobank.csv"));
        var english = RabobankCsvReader.Parse(TestFiles.BytesOf("rabobank-english.csv"));

        Assert.Equal(dutch, english);
    }

    [Fact]
    public void Parse_Windows1252File_ReadsTheSpecialCharacters()
    {
        var rows = RabobankCsvReader.Parse(TestFiles.BytesOf("rabobank-windows-1252.csv"));

        Assert.Equal(3, rows.Count);
        Assert.Equal("Café Voorbeeld", rows[1].CounterpartyName);
        Assert.Equal("Koffie € 5", rows[1].Description);
        Assert.Equal("Terugbetaling café", rows[2].Description);
    }

    [Fact]
    public void Parse_TwoAccountsInOneFile_ReadsBothWithTheirOwnNumbering()
    {
        var rows = RabobankCsvReader.Parse(TestFiles.BytesOf("rabobank-two-accounts.csv"));

        Assert.Equal(5, rows.Count);
        Assert.Equal(3, rows.Count(row => row.Iban == "NL00TEST0000000001"));
        Assert.Equal(2, rows.Count(row => row.Iban == "NL00TEST0000000002"));
        Assert.Equal("1", rows[3].Volgnr);
    }

    [Fact]
    public void Parse_LoneQuoteFile_ReadsTheDescriptionWithItsQuotes()
    {
        var rows = RabobankCsvReader.Parse(TestFiles.BytesOf("rabobank-lone-quote.csv"));

        Assert.Equal(2, rows.Count);
        Assert.Equal("Factuur \"januari\" 2026", rows[0].Description);
    }

    [Fact]
    public void Parse_Utf8Bom_ReadsPastIt()
    {
        var bytes = TestFiles.BytesOf("rabobank.csv");
        var withBom = new byte[3 + bytes.Length];
        withBom[0] = 0xEF;
        withBom[1] = 0xBB;
        withBom[2] = 0xBF;
        bytes.CopyTo(withBom, 3);

        var rows = RabobankCsvReader.Parse(withBom);

        Assert.Equal(5, rows.Count);
    }

    [Fact]
    public void Parse_LoneCrLineEnds_ReadsTheSameRows()
    {
        // Some exports end their rows with a lone \r; every row must still read, not merge into one.
        var text = File.ReadAllText(TestFiles.PathOf("rabobank.csv"))
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace("\n", "\r", StringComparison.Ordinal);

        var rows = RabobankCsvReader.Parse(Encoding.UTF8.GetBytes(text));

        Assert.Equal(RabobankCsvReader.Parse(TestFiles.BytesOf("rabobank.csv")), rows);
    }

    [Fact]
    public void Parse_UnknownHeader_RefusesWithTheMissingColumnNamesAndNoRow()
    {
        var error = Assert.Throws<KnownErrorException>(() => RabobankCsvReader.Parse(TestFiles.BytesOf("trade-republic.csv")));

        Assert.Equal(ErrorKind.MissingColumns, error.Kind);
        Assert.Contains("Bedrag (Amount)", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("CARD_TRANSACTION", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Supermarkt", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_BadAmount_RefusesTheFile()
    {
        var text = File.ReadAllText(TestFiles.PathOf("rabobank.csv")).Replace("+1000,00", "abc", StringComparison.Ordinal);

        var error = Assert.Throws<KnownErrorException>(() => RabobankCsvReader.Parse(Encoding.UTF8.GetBytes(text)));

        Assert.Equal(ErrorKind.NotARabobankCsv, error.Kind);
    }

    [Fact]
    public void Parse_DescriptionColumns_KeepASpaceAtAColumnEnd()
    {
        var text = File.ReadAllText(TestFiles.PathOf("rabobank.csv"))
            .Replace("\"Boodschappen\",\"\",\"\"", "\"Boodschappen \",\"week 1\",\"\"", StringComparison.Ordinal);

        var rows = RabobankCsvReader.Parse(Encoding.UTF8.GetBytes(text));

        Assert.Equal("Boodschappen week 1", rows[1].Description);
    }

    [Fact]
    public void Parse_AmountWithADot_RefusesTheFile()
    {
        // A decimal point must never be read as a thousands group: -42.17 would become -421700 cents.
        var text = File.ReadAllText(TestFiles.PathOf("rabobank.csv")).Replace("-42,17", "-42.17", StringComparison.Ordinal);

        var error = Assert.Throws<KnownErrorException>(() => RabobankCsvReader.Parse(Encoding.UTF8.GetBytes(text)));

        Assert.Equal(ErrorKind.NotARabobankCsv, error.Kind);
    }

    [Fact]
    public void Parse_BadDate_RefusesTheFile()
    {
        var text = File.ReadAllText(TestFiles.PathOf("rabobank.csv")).Replace("2026-01-02", "2026-13-02", StringComparison.Ordinal);

        var error = Assert.Throws<KnownErrorException>(() => RabobankCsvReader.Parse(Encoding.UTF8.GetBytes(text)));

        Assert.Equal(ErrorKind.NotARabobankCsv, error.Kind);
    }

    [Fact]
    public void Parse_RowWithAnotherShapeThanTheHeader_RefusesTheFile()
    {
        var text = File.ReadAllText(TestFiles.PathOf("rabobank.csv")).Replace("\"Rente over januari\"", "\"Rente over januari\",\"extra\"", StringComparison.Ordinal);

        var error = Assert.Throws<KnownErrorException>(() => RabobankCsvReader.Parse(Encoding.UTF8.GetBytes(text)));

        Assert.Equal(ErrorKind.NotARabobankCsv, error.Kind);
    }
}
