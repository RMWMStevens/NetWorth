namespace NetWorth.App;

/// <summary>What one account gave in one file.</summary>
public sealed class AccountImportReport
{
    public required AccountKey Account { get; init; }

    public int Imported { get; set; }

    public int AlreadyThere { get; set; }

    public bool NoPaymentsSaved { get; set; }

    /// <summary>The bank gives no balance, so it is the sum of all rows.</summary>
    public bool SumsAllRows { get; init; }

    /// <summary>The account's IBAN is not typed in, so money sent to it counts as spending.</summary>
    public bool AsksTransferIban { get; init; }

    public IReadOnlyList<DateOnly> BalanceGaps { get; set; } = [];
}
