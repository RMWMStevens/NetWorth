namespace NetWorth.App;

/// <summary>What one file gave. A stopped file saved nothing at all.</summary>
public sealed class FileImportReport
{
    public required string FileName { get; init; }

    public bool Stopped { get; set; }

    public DateOnly? ConflictDate { get; set; }

    /// <summary>The error that stopped the file, kept per file so each file shows its own message.</summary>
    public Exception? Error { get; set; }

    /// <summary>The file could not be read at all, so it never reached the import.</summary>
    public bool Refused { get; init; }

    public List<AccountImportReport> Accounts { get; } = [];
}
