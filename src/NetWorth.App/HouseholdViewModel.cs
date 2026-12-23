using System.ComponentModel;
using System.Globalization;
using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>
/// The Household screen: the accounts with their owner and level, and the editor for the selected
/// account. A stricter level deletes what it hides from the rows already saved (older backups keep
/// them); a wider level says the file is needed again.
/// </summary>
public sealed class HouseholdViewModel : INotifyPropertyChanged
{
    private readonly Func<VaultSession?> _session;
    private readonly Func<Texts> _texts;
    private AccountRow? _selected;
    private int _ownerIndex;
    private int _levelIndex;
    private string? _error;
    private string? _note;

    public HouseholdViewModel(Func<VaultSession?> session, Func<Texts> texts)
    {
        _session = session;
        _texts = texts;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public Texts Texts => _texts();

    public IReadOnlyList<AccountRow> Accounts { get; private set; } = [];

    public bool HasAccounts => Accounts.Count > 0;

    public AccountRow? Selected
    {
        get => _selected;
        set
        {
            _selected = value;
            if (value is not null)
            {
                _ownerIndex = (int)value.Account.Owner;
                _levelIndex = (int)value.Account.Level;
            }

            _note = null;
            Changed(nameof(Selected));
            Changed(nameof(HasSelection));
            Changed(nameof(OwnerIndex));
            Changed(nameof(LevelIndex));
            Changed(nameof(Note));
            Changed(nameof(HasNote));
        }
    }

    public bool HasSelection => Selected is not null;

    public IReadOnlyList<string> OwnerNames => [Texts.OwnerMe, Texts.OwnerPartner, Texts.OwnerBoth];

    public IReadOnlyList<string> LevelNames => [Texts.LevelEverything, Texts.LevelAmountsAndCategories, Texts.LevelBalancesOnly];

    public int OwnerIndex
    {
        get => _ownerIndex;
        set
        {
            _ownerIndex = value;
            Changed(nameof(OwnerIndex));
        }
    }

    public int LevelIndex
    {
        get => _levelIndex;
        set
        {
            _levelIndex = value;
            Changed(nameof(LevelIndex));
            UpdateNote();
        }
    }

    public string? Error
    {
        get => _error;
        private set
        {
            _error = value;
            Changed(nameof(Error));
            Changed(nameof(HasError));
        }
    }

    public bool HasError => Error is not null;

    public string? Note
    {
        get => _note;
        private set
        {
            _note = value;
            Changed(nameof(Note));
            Changed(nameof(HasNote));
        }
    }

    public bool HasNote => Note is not null;

    /// <summary>Reads the accounts from the database, keeping the selection when it still exists.</summary>
    public void Refresh()
    {
        Error = null;
        var session = _session();
        var previousId = Selected?.Id;
        Accounts = session is null
            ? []
            : session.ListAccounts().Select(account => new AccountRow(account, () => Texts)).ToList();
        Changed(nameof(Accounts));
        Changed(nameof(HasAccounts));
        Selected = Accounts.FirstOrDefault(row => row.Id == previousId) ?? Accounts.FirstOrDefault();
    }

    /// <summary>Saves the owner and the level of the selected account, deleting what a stricter level hides.</summary>
    public void Save()
    {
        Error = null;
        Note = null;
        var session = _session();
        var selected = Selected;
        if (session is null || selected is null)
        {
            return;
        }

        var account = selected.Account;
        var newOwner = (AccountOwner)_ownerIndex;
        var newLevel = (AccountLevel)_levelIndex;
        var oldLevel = account.Level;
        try
        {
            using var transaction = session.BeginTransaction();
            if ((int)newLevel > (int)oldLevel)
            {
                if (newLevel == AccountLevel.BalancesOnly)
                {
                    KeepMonthlyBalances(session, account.Id);
                    session.DeleteTransactions(account.Id);
                }
                else
                {
                    session.ClearHiddenDetails(account.Id);
                }
            }

            account.Owner = newOwner;
            account.Level = newLevel;
            session.UpdateAccount(account);
            transaction.Commit();
            Refresh();
            Note = (int)newLevel < (int)oldLevel ? Texts.LevelWiderNote : Texts.SavedNote;
        }
        catch (Exception error)
        {
            Error = ErrorText.For(Texts, error);
        }
    }

    /// <summary>Re-reads every text after a language switch.</summary>
    public void RefreshTexts()
    {
        Changed(nameof(Texts));
        Changed(nameof(OwnerNames));
        Changed(nameof(LevelNames));
        Changed(nameof(Accounts));
        UpdateNote();
    }

    // One balance per month before the payments go: the balance after the last row of that month.
    private static void KeepMonthlyBalances(VaultSession session, long accountId)
    {
        foreach (var month in session.ListTransactions(accountId).GroupBy(row => row.BookingDate.ToString("yyyy-MM", CultureInfo.InvariantCulture)))
        {
            var last = month.OrderBy(row => row.BookingDate).ThenBy(row => SequenceOf(row.Volgnr) ?? long.MaxValue).ThenBy(row => row.Id).Last();
            if (last.BalanceAfterCents is { } balance)
            {
                session.SetMonthlyBalance(new MonthlyBalance
                {
                    AccountId = accountId,
                    Month = month.Key,
                    BalanceDate = last.BookingDate,
                    BalanceCents = balance,
                });
            }
        }
    }

    private static long? SequenceOf(string? volgnr) => volgnr is not null && long.TryParse(volgnr, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : null;

    private void UpdateNote()
    {
        var account = Selected?.Account;
        Note = account is null
            ? null
            : _levelIndex > (int)account.Level
                ? Texts.LevelStricterNote
                : _levelIndex < (int)account.Level
                    ? Texts.LevelWiderNote
                    : null;
    }

    private void Changed(string property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
}
