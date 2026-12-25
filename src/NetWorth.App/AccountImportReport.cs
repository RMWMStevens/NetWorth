using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>What one account gave in one file.</summary>
public sealed class AccountImportReport
{
    public required AccountKey Account { get; init; }

    /// <summary>What the screens call the account.</summary>
    public required string Name { get; init; }

    /// <summary>Whose the account is, so the report can name the owner.</summary>
    public required AccountOwner Owner { get; init; }

    public int Imported { get; set; }

    public int AlreadyThere { get; set; }

    public bool NoPaymentsSaved { get; set; }

    /// <summary>The bank gives no balance, so it is the sum of all rows.</summary>
    public bool SumsAllRows { get; init; }

    /// <summary>The account's IBAN is not typed in, so money sent to it counts as spending.</summary>
    public bool AsksTransferIban { get; init; }

    /// <summary>The first and last booking date of the file's rows for this account.</summary>
    public required DateOnly PeriodFrom { get; init; }

    public required DateOnly PeriodTo { get; init; }

    public IReadOnlyList<DateOnly> BalanceGaps { get; set; } = [];
}
