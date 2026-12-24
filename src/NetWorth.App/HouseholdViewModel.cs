using System.ComponentModel;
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
            // The combo box reports -1 while its list is replaced (a language switch); keep the value.
            if (value < 0)
                return;

            _ownerIndex = value;
            Changed(nameof(OwnerIndex));
        }
    }

    public int LevelIndex
    {
        get => _levelIndex;
        set
        {
            // The combo box reports -1 while its list is replaced (a language switch); keep the value.
            if (value < 0)
                return;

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
                // The rules that came from this account's corrections key on the texts the stricter
                // level hides, and what the level hides is not saved.
                session.DeleteRulesOfAccount(account.Id);
                if (newLevel == AccountLevel.BalancesOnly)
                {
                    KeepMonthlyBalances(session, account.Id);
                    session.DeleteTransactions(account.Id);
                }
                else
                {
                    SaveComputedCategories(session, account);
                    session.ClearHiddenDetails(account.Id);
                    RehashSavedRows(session, account, newLevel);
                }
            }

            // A new Account carries the new owner and level, so a failed save leaves the selected
            // row untouched and a retry sees the stricter step again. Refresh reloads the row.
            session.UpdateAccount(new Account
            {
                Id = account.Id,
                Iban = account.Iban,
                Currency = account.Currency,
                Owner = newOwner,
                Level = newLevel,
            });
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
        // The new name lists clear the combo boxes; push the kept indices back into them.
        Changed(nameof(OwnerIndex));
        Changed(nameof(LevelIndex));
        // New rows carry the new language; the same list instance would leave the old words drawn.
        var previousId = Selected?.Id;
        Accounts = Accounts.Select(row => new AccountRow(row.Account, () => Texts)).ToList();
        Changed(nameof(Accounts));
        _selected = Accounts.FirstOrDefault(row => row.Id == previousId) ?? Accounts.FirstOrDefault();
        Changed(nameof(Selected));
        Changed(nameof(HasSelection));
        UpdateNote();
    }

    // At the level that hides the texts, the category is computed now, while the texts are still
    // there, and saved with each row: on read no rule could find the row again. The rules of this
    // account are already deleted, so the computation sees what a read after the save would see.
    private static void SaveComputedCategories(VaultSession session, Account account)
    {
        var accounts = session.ListAccounts();
        var ibanKeys = new HashSet<string>(accounts.Select(item => Ibans.KeyOf(item.Iban)), StringComparer.Ordinal);
        var rules = session.ListRules();
        foreach (var transaction in session.ListTransactions(account.Id))
        {
            var fields = new PaymentFields(transaction.CounterpartyIban, transaction.CounterpartyName, transaction.CreditorId, transaction.Description);
            var category = Categorizer.Of(fields, ibanKeys, rules, transaction.ManualCategory, null).Category;
            session.SetSavedCategory(transaction.Id, category);
        }
    }

    // A stricter level saves less, so the stored content hash is recomputed from what is left: a
    // re-import at this level then finds the same content, and the hash of the hidden texts does
    // not stay in the database.
    private static void RehashSavedRows(VaultSession session, Account account, AccountLevel level)
    {
        foreach (var transaction in session.ListTransactions(account.Id))
        {
            var row = new RabobankRow
            {
                Iban = account.Iban,
                Currency = account.Currency,
                Volgnr = transaction.Volgnr,
                BookingDate = transaction.BookingDate,
                ValueDate = transaction.ValueDate,
                AmountCents = transaction.AmountCents,
                BalanceAfterCents = transaction.BalanceAfterCents,
                CounterpartyIban = transaction.CounterpartyIban,
                CounterpartyName = transaction.CounterpartyName,
                CreditorId = transaction.CreditorId,
                Description = transaction.Description,
            };
            session.UpdateContentHash(transaction.Id, ImportKey.ContentHashOf(row, level));
        }
    }

    // One balance per month before the payments go: the balance after the last row of that month
    // that has one, so a month whose last row has no balance keeps its balance.
    private static void KeepMonthlyBalances(VaultSession session, long accountId)
    {
        foreach (var row in MonthlyBalanceRows.LastWithBalancePerMonth(session.ListBalanceRows(accountId)))
        {
            session.SetMonthlyBalance(new MonthlyBalance
            {
                AccountId = accountId,
                Month = BalanceSeries.MonthOf(row.Date),
                BalanceDate = row.Date,
                BalanceCents = row.BalanceAfterCents!.Value,
            });
        }
    }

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
