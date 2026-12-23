namespace NetWorth.App;

/// <summary>What one account gave in one file.</summary>
public sealed class AccountImportReport
{
    public required AccountKey Account { get; init; }

    public int Imported { get; set; }

    public int AlreadyThere { get; set; }

    public bool NoPaymentsSaved { get; set; }

    public IReadOnlyList<DateOnly> BalanceGaps { get; set; } = [];
}
