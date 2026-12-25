using System.ComponentModel;
using System.Globalization;

namespace NetWorth.App;

/// <summary>
/// One row of the import tables, before and after the import: a file and the account its rows
/// belong to, with what the import does with them. Before the import nothing is saved yet; the
/// counts say what the import will do.
/// </summary>
public sealed class ImportTableRow : INotifyPropertyChanged
{
    private readonly Func<Texts> _texts;

    public ImportTableRow(Func<Texts> texts) => _texts = texts;

    public enum BalanceKind
    {
        Ok,
        Gap,
        None,
        Stopped,
    }

    private bool _noPaymentsSaved;

    public required string FileName { get; init; }

    public required string AccountName { get; init; }

    /// <summary>Whose the account is; shown in the report only.</summary>
    public string? OwnerName { get; init; }

    /// <summary>The booking dates of the file's rows for this account; empty in the report, which has no period column.</summary>
    public string PeriodText { get; init; } = "";

    public int New { get; init; }

    public int Known { get; init; }

    /// <summary>The file stops at a row with the same key and other content, so it saves nothing.</summary>
    public bool Stopped { get; init; }

    /// <summary>The account cell reads as a refusal, not as an account.</summary>
    public bool AccountIsBad { get; init; }

    public required string BalanceText { get; init; }

    public required BalanceKind Kind { get; init; }

    /// <summary>The preview this row belongs to, so a level choice can update its counts.</summary>
    public AccountPreview? Preview { get; init; }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>The chosen level saves no payments: the count cells show a dash, as the report does.</summary>
    public bool NoPaymentsSaved
    {
        get => _noPaymentsSaved;
        set
        {
            if (value == _noPaymentsSaved)
                return;

            _noPaymentsSaved = value;
            Changed(nameof(NoPaymentsSaved));
            Changed(nameof(NewText));
            Changed(nameof(KnownText));
            Changed(nameof(AutomationName));
        }
    }

    public string NewText => Stopped || NoPaymentsSaved ? "-" : New.ToString("N0", CultureInfo.CurrentCulture);

    public string KnownText => Stopped || NoPaymentsSaved ? "-" : Known.ToString("N0", CultureInfo.CurrentCulture);

    public bool IsOk => Kind == BalanceKind.Ok;

    public bool IsGap => Kind == BalanceKind.Gap;

    public bool IsNone => Kind == BalanceKind.None;

    public bool IsBad => Kind == BalanceKind.Stopped;

    /// <summary>What a screen reader reads for the row: the words of the current language, and the owner when the table shows it.</summary>
    public string AutomationName
    {
        get
        {
            var texts = _texts();
            var parts = new List<string> { FileName, AccountName };
            if (OwnerName is { Length: > 0 } owner)
            {
                parts.Add(owner);
            }

            if (PeriodText.Length > 0)
            {
                parts.Add(PeriodText);
            }

            parts.Add($"{NewText} {texts.NewColumn}");
            parts.Add($"{KnownText} {texts.KnownColumn}");
            parts.Add(BalanceText);
            return string.Join(", ", parts);
        }
    }

    private void Changed(string property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
}
