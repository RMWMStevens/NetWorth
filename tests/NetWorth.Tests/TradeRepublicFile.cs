namespace NetWorth.Tests;

/// <summary>
/// A made-up Trade Republic export with only the columns the app reads. Built here because the data
/// guard refuses a data row that is written out in a file.
/// </summary>
internal static class TradeRepublicFile
{
    public const string Columns = "datetime,date,category,type,amount,fee,tax,currency,transaction_id,name,counterparty_iban,counterparty_name,description";

    public static string Row(
        int id,
        DateOnly date,
        string type,
        string amount,
        string category = "CASH",
        string name = "",
        string counterpartyIban = "",
        string counterpartyName = "",
        string description = "",
        string currency = "EUR") =>
        Line(
            $"{date:yyyy-MM-dd}T12:00:00Z",
            $"{date:yyyy-MM-dd}",
            category,
            type,
            amount,
            "",
            "",
            currency,
            $"made-up-{id}",
            name,
            counterpartyIban,
            counterpartyName,
            description);

    public static string Write(TempFolder temp, string name, params string[] rows)
    {
        var path = temp.PathTo(name);
        File.WriteAllLines(path, [Line(Columns.Split(',')), .. rows]);
        return path;
    }

    private static string Line(params string[] fields) => string.Join(",", fields.Select(field => $"\"{field}\""));
}
