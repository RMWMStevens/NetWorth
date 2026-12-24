using System.Text;
using NetWorth.Lib;

namespace NetWorth.Tests;

/// <summary>The Trade Republic reader over the made-up fixture and over broken files.</summary>
public sealed class TradeRepublicCsvReaderTests
{
    [Fact]
    public void Parse_TheFixture_GivesCashPerRowWithFeeAndTax()
    {
        var rows = TradeRepublicCsvReader.Parse(TestFiles.BytesOf("trade-republic.csv"));

        Assert.Equal([-2345L, 50_000L, -25_223L, 850L, 12L], rows.Select(row => row.AmountCents));
        Assert.Equal(new DateOnly(2026, 1, 11), rows[1].BookingDate);
        Assert.Equal("NL00TEST0000000004", rows[1].CounterpartyIban);
        Assert.Equal("Voorbeeld Wereldfonds", rows[2].CounterpartyName);
        Assert.All(rows, row => Assert.Equal((TradeRepublicCsvReader.AccountName, "EUR"), (row.Iban, row.Currency)));
        Assert.All(rows, row => Assert.False(string.IsNullOrEmpty(row.TransactionId)));
        Assert.Equal([null, null, Category.OwnTransfer, Category.Income, Category.Income], rows.Select(row => row.FixedCategory));
    }

    [Fact]
    public void Read_PicksTheReaderByTheHeader()
    {
        Assert.Equal(Bank.TradeRepublic, BankCsv.Read(TestFiles.PathOf("trade-republic.csv")).Bank);
        Assert.Equal(Bank.Rabobank, BankCsv.Read(TestFiles.PathOf("rabobank.csv")).Bank);
    }

    [Fact]
    public void Parse_WithoutAColumnItNeeds_NamesTheColumn()
    {
        var file = Encoding.UTF8.GetBytes(TradeRepublicFile.Columns.Replace(",currency", "", StringComparison.Ordinal) + "\n");

        var error = Assert.Throws<KnownErrorException>(() => TradeRepublicCsvReader.Parse(file));

        Assert.Equal(ErrorKind.MissingColumns, error.Kind);
        Assert.Contains("currency", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_AnUnreadableAmount_RefusesTheFile()
    {
        using var temp = new TempFolder();
        var path = TradeRepublicFile.Write(temp, "broken.csv", TradeRepublicFile.Row(1, new DateOnly(2026, 1, 5), "CARD_TRANSACTION", "twelve"));

        var error = Assert.Throws<KnownErrorException>(() => BankCsv.Read(path));

        Assert.Equal(ErrorKind.NotATradeRepublicCsv, error.Kind);
    }
}
