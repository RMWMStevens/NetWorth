using System.ComponentModel;
using System.Globalization;
using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>
/// The Household screen: the accounts with their owner and level, and the editor for the selected
/// account. A stricter level deletes what it hides from the rows already saved (older backups keep
/// them); a wider level says the file is needed again. Below them are the IBANs of own accounts
/// without a bank file: a payment to or from one is an own transfer.
/// </summary>
public sealed partial class HouseholdViewModel : INotifyPropertyChanged
{
    private readonly Func<VaultSession?> _session;
    private readonly Func<Texts> _texts;
    private readonly TimeProvider _clock;
    private AccountRow? _selected;
    private string _name = "";
    private int _kindIndex;
    private int _ownerIndex;
    private int _levelIndex;
    private string _transferIban = "";
    private string? _error;
    private string? _note;
    private bool _noteIsWarning;
    // Set while a language switch replaces the account list: the pickers report no selection for a
    // moment then, and the note must not clear, so an open (i) on it stays open.
    private bool _replacingAccounts;
    private List<(OwnIban Own, int Payments)> _ownRead = [];
    private OwnIbanRow? _selectedOwnIban;
    private string _newIban = "";
    private string _newIbanName = "";
    private int _newOwnerIndex;
    // How to say the message, so it follows a language switch.
    private Func<Texts, string>? _ownError;

    public HouseholdViewModel(Func<VaultSession?> session, Func<Texts> texts, TimeProvider? clock = null)
    {
        _session = session;
        _texts = texts;
        _clock = clock ?? TimeProvider.System;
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
                _transferIban = value.Account.TransferIban ?? "";
                _name = value.Account.Name ?? "";
                _kindIndex = (int)value.Account.Kind;
            }

            Changed(nameof(Name));
            Changed(nameof(NamePlaceholder));
            Changed(nameof(KindIndex));
            Changed(nameof(AsksKind));
            Error = null;
            Changed(nameof(Selected));
            Changed(nameof(HasSelection));
            Changed(nameof(OwnerIndex));
            Changed(nameof(LevelIndex));
            Changed(nameof(TransferIban));
            Changed(nameof(AsksTransferIban));
            if (!_replacingAccounts)
            {
                SetNote(null, false);
            }
        }
    }

    public bool HasSelection => Selected is not null;

    public string Name
    {
        get => _name;
        set
        {
            _name = value ?? "";
            Changed(nameof(Name));
        }
    }

    /// <summary>What the account is called while its name is empty.</summary>
    public string NamePlaceholder => Selected is { } row ? AccountNames.Default(row.Account.Bank, row.Account.Iban) : "";

    public IReadOnlyList<string> KindNames => [Texts.KindCurrent, Texts.KindSavings];

    /// <summary>A Trade Republic account holds investments, so it has no kind to pick.</summary>
    public bool AsksKind => Selected is { } row && row.Account.Bank != Bank.TradeRepublic;

    public int KindIndex
    {
        get => _kindIndex;
        set
        {
            // The combo box reports -1 while its list is replaced (a language switch); keep the value.
            if (value < 0)
                return;

            _kindIndex = value;
            Changed(nameof(KindIndex));
        }
    }

    /// <summary>A Trade Republic file names no IBAN, so it is typed here.</summary>
    public bool AsksTransferIban => Selected?.Account.Bank == Bank.TradeRepublic;

    public string TransferIban
    {
        get => _transferIban;
        set
        {
            _transferIban = value ?? "";
            Changed(nameof(TransferIban));
        }
    }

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

    public string? Note => _note;

    public bool HasNote => Note is not null;

    /// <summary>Whether the note warns that Save deletes data, so it carries an (i) and the warn colour.</summary>
    public bool NoteIsWarning => _noteIsWarning;

    /// <summary>The text behind the (i) of the note, when the note warns; null otherwise, so no button shows.</summary>
    public string? NoteMore => _noteIsWarning ? Texts.LevelStricterNoteMore : null;

    public IReadOnlyList<OwnIbanRow> OwnIbans { get; private set; } = [];

    public bool HasOwnIbans => OwnIbans.Count > 0;

    public OwnIbanRow? SelectedOwnIban
    {
        get => _selectedOwnIban;
        set
        {
            _selectedOwnIban = value;
            Changed(nameof(SelectedOwnIban));
            Changed(nameof(HasSelectedOwnIban));
            Changed(nameof(SelectedOwnOwnerIndex));
        }
    }

    /// <summary>Whose an own account without a bank file can be: not said, or an owner.</summary>
    public IReadOnlyList<string> OwnOwnerNames => [Texts.OwnerNotSaidOption, .. OwnerNames];

    /// <summary>Whose the IBAN to add is, as an index in <see cref="OwnOwnerNames"/>.</summary>
    public int NewOwnerIndex
    {
        get => _newOwnerIndex;
        set
        {
            // The combo box reports -1 while its list is replaced (a language switch); keep the value.
            if (value < 0)
                return;

            _newOwnerIndex = value;
            Changed(nameof(NewOwnerIndex));
        }
    }

    /// <summary>Whose the selected IBAN is, as an index in <see cref="OwnOwnerNames"/>; a pick is saved at once.</summary>
    public int SelectedOwnOwnerIndex
    {
        get => SelectedOwnIban is { } row ? IndexOf(_ownRead.FirstOrDefault(item => item.Own.Iban == row.Iban).Own?.Owner) : -1;
        set
        {
            if (value < 0 || value == SelectedOwnOwnerIndex || SelectedOwnIban is not { } row || _session() is not { } session)
                return;

            SayOwn(null);
            try
            {
                session.SetOwnIbanOwner(row.Iban, OwnerAt(value));
            }
            catch (Exception error)
            {
                SayOwn(texts => ErrorText.For(texts, error));
                // The box shows the pick that was not saved; put it back.
                Changed(nameof(SelectedOwnOwnerIndex));
                return;
            }

            ReadOwnIbans();
        }
    }

    public bool HasSelectedOwnIban => SelectedOwnIban is not null;

    public string NewIban
    {
        get => _newIban;
        set
        {
            _newIban = value ?? "";
            Changed(nameof(NewIban));
        }
    }

    public string NewIbanName
    {
        get => _newIbanName;
        set
        {
            _newIbanName = value ?? "";
            Changed(nameof(NewIbanName));
        }
    }

    public string? OwnError => _ownError?.Invoke(Texts);

    public bool HasOwnError => _ownError is not null;

    /// <summary>Whether an account saves no texts, so a typed IBAN finds its older payments only after a new import.</summary>
    public bool ShowOldPaymentsNote => Accounts.Any(row => row.Account.Level == AccountLevel.AmountsAndCategories);

    /// <summary>Reads the whole screen from the database, when it opens or the database is replaced.</summary>
    public void Refresh()
    {
        ReadAccounts();
        ReadPeople();
    }

    // Keeps the selection when it still exists. After a save only this is read: reading the names
    // again would drop one typed but not saved.
    private void ReadAccounts()
    {
        var session = _session();
        var previousId = Selected?.Id;
        string? failed = null;
        try
        {
            var today = DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);
            Accounts = session is null
                ? []
                : session.ListAccounts()
                    .Select(account => new AccountRow(account, () => Texts, session.FindDates(account.Id), today))
                    .ToList();
        }
        catch (Exception error)
        {
            // A damaged data page must not stop the app: the screen shows the error.
            Accounts = [];
            failed = ErrorText.For(Texts, error);
        }

        Changed(nameof(Accounts));
        Changed(nameof(HasAccounts));
        Changed(nameof(ShowOldPaymentsNote));
        Selected = Accounts.FirstOrDefault(row => row.Id == previousId) ?? Accounts.FirstOrDefault();
        // Picking a row clears the error, so it is set after.
        Error = failed;
        SayOwn(null);
        ReadOwnIbans();
    }

    /// <summary>Adds the typed IBAN as an own account, unless it is no IBAN or already one of the household's.</summary>
    public void AddOwnIban()
    {
        SayOwn(null);
        var session = _session();
        if (session is null)
        {
            return;
        }

        var key = Ibans.KeyOf(_newIban);
        if (!Ibans.LooksLikeIban(key))
        {
            SayOwn(texts => texts.NotAnIban);
            return;
        }

        try
        {
            if (CategorizationInputs.Of(session).IbanKeys.Contains(key))
            {
                SayOwn(texts => texts.IbanAlreadyOwn);
                return;
            }

            session.AddOwnIban(new OwnIban(key, _newIbanName.Trim(), OwnerAt(_newOwnerIndex)));
        }
        catch (Exception error)
        {
            SayOwn(texts => ErrorText.For(texts, error));
            return;
        }

        NewIban = "";
        NewIbanName = "";
        NewOwnerIndex = 0;
        // Only this list: reading the accounts again would drop a level picked but not saved yet.
        ReadOwnIbans();
    }

    /// <summary>
    /// Removes the selected IBAN, so its payments count again as they did before. A payment saved
    /// without its details keeps its saved category.
    /// </summary>
    public void RemoveOwnIban()
    {
        SayOwn(null);
        var session = _session();
        if (session is null || SelectedOwnIban is not { } row)
        {
            return;
        }

        try
        {
            session.DeleteOwnIban(row.Iban);
        }
        catch (Exception error)
        {
            SayOwn(texts => ErrorText.For(texts, error));
            return;
        }

        ReadOwnIbans();
    }

    private void ReadOwnIbans()
    {
        try
        {
            var session = _session();
            var payments = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var (iban, count) in session?.CountPaymentsPerCounterpartyIban() ?? [])
            {
                var key = Ibans.KeyOf(iban);
                payments[key] = payments.GetValueOrDefault(key) + count;
            }

            _ownRead = (session?.ListOwnIbans() ?? []).Select(own => (own, payments.GetValueOrDefault(own.Iban))).ToList();
        }
        catch (Exception error)
        {
            _ownRead = [];
            SayOwn(texts => ErrorText.For(texts, error));
        }

        ShowOwnIbans();
    }

    private void SayOwn(Func<Texts, string>? message)
    {
        _ownError = message;
        Changed(nameof(OwnError));
        Changed(nameof(HasOwnError));
    }

    // New rows, so their words follow the language; the selection stays on the same IBAN.
    private void ShowOwnIbans()
    {
        var selected = SelectedOwnIban?.Iban;
        OwnIbans = _ownRead.Select(RowOf).ToList();
        Changed(nameof(OwnIbans));
        Changed(nameof(HasOwnIbans));
        SelectedOwnIban = OwnIbans.FirstOrDefault(row => row.Iban == selected);
    }

    private OwnIbanRow RowOf((OwnIban Own, int Payments) item)
    {
        var (own, count) = item;
        var payments = count == 0 ? Texts.OwnIbanNoPayments : count.ToString(CultureInfo.InvariantCulture);
        var name = own.Name.Length == 0 ? "" : $"{own.Name}, ";
        var owner = OwnOwnerNames[IndexOf(own.Owner)];
        var iban = DisplayText.Iban(own.Iban);
        return new OwnIbanRow(own.Iban, iban, own.Name, owner, payments, $"{name}{iban}, {Texts.OwnIbanOwner}: {owner}, {Texts.OwnIbanPayments}: {payments}");
    }

    private static int IndexOf(AccountOwner? owner) => owner is { } said ? (int)said + 1 : 0;

    private static AccountOwner? OwnerAt(int index) => index == 0 ? null : (AccountOwner)(index - 1);

    /// <summary>Saves the name, kind, owner, level and transfer IBAN of the selected account, deleting what a
    /// stricter level hides.</summary>
    public void Save()
    {
        Error = null;
        SetNote(null, false);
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
        var transferIban = account.TransferIban;
        if (AsksTransferIban)
        {
            var typed = Ibans.KeyOf(_transferIban);
            if (typed.Length > 0 && !Ibans.LooksLikeIban(typed))
            {
                Error = Texts.NotAnIban;
                UpdateNote();
                return;
            }

            transferIban = typed.Length == 0 ? null : typed;
        }

        try
        {
            using var transaction = session.BeginTransaction();
            if ((int)newLevel > (int)oldLevel)
            {
                if (newLevel == AccountLevel.BalancesOnly)
                {
                    KeepMonthlyBalances(session, account);
                    session.DeleteTransactions(account.Id);
                }
                else
                {
                    SaveComputedCategories(session, account);
                    session.ClearHiddenDetails(account.Id);
                    RehashSavedRows(session, account, newLevel);
                }

                // The rules that came from this account's corrections key on the texts the stricter
                // level hides, and what the level hides is not saved. They go after the categories
                // are computed, so the payments keep the category those rules gave them.
                session.DeleteRulesOfAccount(account.Id);
            }

            // A new Account carries the new owner and level, so a failed save leaves the selected
            // row untouched and a retry sees the stricter step again. ReadAccounts reloads the row.
            session.UpdateAccount(new Account
            {
                Id = account.Id,
                Iban = account.Iban,
                Currency = account.Currency,
                Owner = newOwner,
                Level = newLevel,
                Bank = account.Bank,
                TransferIban = transferIban,
                Name = Given(_name),
                Kind = AsksKind ? (AccountKind)_kindIndex : account.Kind,
            });
            transaction.Commit();
            ReadAccounts();
            SetNote((int)newLevel < (int)oldLevel ? Texts.LevelWiderNote : Texts.SavedNote, false);
        }
        catch (Exception error)
        {
            Error = ErrorText.For(Texts, error);
            UpdateNote();
        }
    }

    /// <summary>Re-reads every text after a language switch.</summary>
    public void RefreshTexts()
    {
        Changed(nameof(Texts));
        Changed(nameof(OwnError));
        Changed(nameof(OwnerNames));
        Changed(nameof(LevelNames));
        Changed(nameof(KindNames));
        Changed(nameof(LastBackupText));
        // The new name lists clear the combo boxes; push the kept indices back into them.
        Changed(nameof(KindIndex));
        Changed(nameof(OwnerIndex));
        Changed(nameof(LevelIndex));
        Changed(nameof(OwnOwnerNames));
        Changed(nameof(NewOwnerIndex));
        // New rows carry the new language; the same list instance would leave the old words drawn.
        var previousId = Selected?.Id;
        var today = DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);
        _replacingAccounts = true;
        try
        {
            Accounts = Accounts.Select(row => new AccountRow(row.Account, () => Texts, row.Data, today)).ToList();
            Changed(nameof(Accounts));
            _selected = Accounts.FirstOrDefault(row => row.Id == previousId) ?? Accounts.FirstOrDefault();
            Changed(nameof(Selected));
            Changed(nameof(HasSelection));
        }
        finally
        {
            _replacingAccounts = false;
        }

        UpdateNote();
        ShowOwnIbans();
    }

    // At the level that hides the texts, the category is computed now, while the texts are still
    // there, and saved with each row: on read no rule could find the row again. A row whose texts
    // are already gone (a wider level without a new import) keeps the category it has saved.
    private static void SaveComputedCategories(VaultSession session, Account account)
    {
        var (_, ibanKeys, rules) = CategorizationInputs.Of(session);
        foreach (var transaction in session.ListTransactions(account.Id))
        {
            var fields = CategorizationInputs.FieldsOf(transaction);
            var category = Categorizer.Of(fields, ibanKeys, rules, transaction.ManualCategory, transaction.SavedCategory).Category;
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
            var row = new ImportRow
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
    private static void KeepMonthlyBalances(VaultSession session, Account account)
    {
        foreach (var row in MonthlyBalanceRows.LastWithBalancePerMonth(session.ListBalanceRows(account)))
        {
            session.SetMonthlyBalance(new MonthlyBalance
            {
                AccountId = account.Id,
                Month = BalanceSeries.MonthOf(row.Date),
                BalanceDate = row.Date,
                BalanceCents = row.BalanceAfterCents!.Value,
            });
        }
    }

    private void UpdateNote()
    {
        var account = Selected?.Account;
        var stricter = account is not null && _levelIndex > (int)account.Level;
        SetNote(
            account is null ? null
                : stricter ? Texts.LevelStricterNote
                : _levelIndex < (int)account.Level ? Texts.LevelWiderNote
                : null,
            stricter);
    }

    private void SetNote(string? note, bool isWarning)
    {
        _note = note;
        _noteIsWarning = isWarning;
        Changed(nameof(Note));
        Changed(nameof(HasNote));
        Changed(nameof(NoteIsWarning));
        Changed(nameof(NoteMore));
    }

    private void Changed(string property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
}
