using NetWorth.Lib;

namespace NetWorth.Tests;

/// <summary>The lenient CSV reader: quoted fields, escaped and lone quotes, line ends.</summary>
public sealed class CsvParserTests
{
    private static string Row(params string[] fields) => string.Join(",", fields.Select(field => "\"" + field + "\""));

    [Fact]
    public void Parse_QuotedFields_ReadsThemWithoutTheQuotes()
    {
        var rows = CsvParser.Parse(Row("a", "b") + "\n" + Row("c", "d"));

        Assert.Equal(2, rows.Count);
        Assert.Equal(new[] { "a", "b" }, rows[0]);
        Assert.Equal(new[] { "c", "d" }, rows[1]);
    }

    [Fact]
    public void Parse_UnquotedFields_ReadsThem()
    {
        var rows = CsvParser.Parse("a,b\nc,d");

        Assert.Equal(new[] { "a", "b" }, rows[0]);
        Assert.Equal(new[] { "c", "d" }, rows[1]);
    }

    [Fact]
    public void Parse_CommaInsideQuotes_StaysInTheField()
    {
        var rows = CsvParser.Parse(Row("a,b", "c"));

        Assert.Equal(new[] { "a,b", "c" }, rows[0]);
    }

    [Fact]
    public void Parse_EscapedQuote_ReadsOneQuote()
    {
        var rows = CsvParser.Parse("\"a\"\"b\",\"c\"");

        Assert.Equal(new[] { "a\"b", "c" }, rows[0]);
    }

    [Fact]
    public void Parse_LoneUnescapedQuote_ReadsItAsALiteralCharacter()
    {
        // The shape one real export holds: a quote inside a quoted field that is not doubled.
        var rows = CsvParser.Parse("\"Factuur \"januari\" 2026\",\"x\"");

        Assert.Equal(new[] { "Factuur \"januari\" 2026", "x" }, rows[0]);
    }

    [Fact]
    public void Parse_ClosingQuoteBeforeWhitespaceAndDelimiter_ClosesTheField()
    {
        var rows = CsvParser.Parse("\"a\" ,\"b\"");

        Assert.Equal(new[] { "a", "b" }, rows[0]);
    }

    [Fact]
    public void Parse_CrLf_EndsTheRowsWithoutAPhantomRow()
    {
        var rows = CsvParser.Parse("\"a\",\"b\"\r\n\"c\",\"d\"\r\n");

        Assert.Equal(2, rows.Count);
    }

    [Fact]
    public void Parse_LoneCr_EndsTheRows()
    {
        var rows = CsvParser.Parse("\"a\",\"b\"\r\"c\",\"d\"\r");

        Assert.Equal(2, rows.Count);
        Assert.Equal(new[] { "a", "b" }, rows[0]);
        Assert.Equal(new[] { "c", "d" }, rows[1]);
    }

    [Fact]
    public void Parse_NewlineInsideQuotes_StaysInTheField()
    {
        var rows = CsvParser.Parse("\"a\nb\",\"c\"");

        Assert.Equal(new[] { "a\nb", "c" }, rows[0]);
    }

    [Fact]
    public void Parse_TrailingDelimiter_AddsAnEmptyField()
    {
        var rows = CsvParser.Parse("a,");

        Assert.Equal(new[] { "a", "" }, rows[0]);
    }
}
