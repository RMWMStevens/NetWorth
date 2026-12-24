namespace NetWorth.Lib;

/// <summary>Reads a bank file with the reader its header asks for.</summary>
public static class BankCsv
{
    /// <summary>Reads a file that stays untouched: it opens read only.</summary>
    public static BankFile Read(string path)
    {
        var bytes = File.ReadAllBytes(path);
        return TradeRepublicCsvReader.Is(bytes)
            ? new BankFile(Bank.TradeRepublic, TradeRepublicCsvReader.Parse(bytes))
            : new BankFile(Bank.Rabobank, RabobankCsvReader.Parse(bytes));
    }
}

/// <summary>The rows of one file and the bank that made it.</summary>
public sealed record BankFile(Bank Bank, IReadOnlyList<ImportRow> Rows);

/// <summary>The banks the app reads. The numbers are stored with the account.</summary>
public enum Bank
{
    Rabobank = 0,
    TradeRepublic = 1,
}
