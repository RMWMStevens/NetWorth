using System.ComponentModel;
using System.Globalization;
using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>
/// The Transactions screen: every payment under the filters, with its category and the step that
/// gave it, and the correction panel. A correction saves a choice for one payment or a learned rule
/// for its payee. The panel first shows how many payments the rule changes, and a rule never
/// overrules a choice made by hand.
/// </summary>
public sealed class TransactionsViewModel : INotifyPropertyChanged
{
    // Own transfer is missing on purpose: the app detects it itself, it is not a choice.
    private static readonly Category[] PickerCategories = Categories.All.Where(category => category != Category.OwnTransfer).ToArray();

    private readonly Func<VaultSession?> _session;
    private readonly Func<Texts> _texts;
    private readonly FiltersViewModel _filters;
    private readonly TimeProvider _clock;
    private List<TransactionRow> _read = [];
    private PersonFilter _readPerson;
    private long? _readAccount;
    private int _readPeriod;
    private string _searchText = "";
    private TransactionRow? _selected;
    private int _categoryIndex = -1;
    private string? _error;
    private string? _readError;
    private string? _note;
    private string? _previewText;
    private bool _canAlways;
    private bool _canOnlyThisOne;
    private bool _showOwnTransferNote;

    public TransactionsViewModel(Func<VaultSession?> session, Func<Texts> texts, FiltersViewModel filters, TimeProvider? clock = null)
    {
        _session = session;
        _texts = texts;
        _filters = filters;
        _clock = clock ?? TimeProvider.System;
        _filters.Changed += OnFiltersChanged;
    }

    /// <summary>
    /// Whether the window shows this screen. A hidden screen does not read on a filter pick; the
    /// window refreshes it when it opens. True until the window says otherwise, so a screen built
    /// on its own (a test) keeps refreshing.
    /// </summary>
    public bool IsShown { get; set; } = true;

    public event PropertyChangedEventHandler? PropertyChanged;

    public Texts Texts => _texts();

    public IReadOnlyList<TransactionRow> Rows { get; private set; } = [];

    public bool HasRows => Rows.Count > 0;

    // The empty text shows only when no error hides the rows: after a failed read the table would
    // otherwise claim there are no payments.
    public bool ShowNoTransactions => !HasRows && Error is null && ReadError is null;

    public bool ShowPickHint => HasRows && !HasSelection;

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (value == _searchText)
                return;

            _searchText = value;
            Changed(nameof(SearchText));
            ApplySearchAndCategory();
        }
    }

    public TransactionRow? Selected
    {
        get => _selected;
        set
        {
            _selected = value;
            // The picker starts at the row's own category, else at nothing picked yet (-1), so one
            // click cannot save a category nobody chose.
            _categoryIndex = value?.CurrentCategory is { } current ? Array.IndexOf(PickerCategories, current) : -1;
            Changed(nameof(Selected));
            Changed(nameof(HasSelection));
            Changed(nameof(ShowPickHint));
            Changed(nameof(CategoryIndex));
            UpdatePreview();
        }
    }

    public bool HasSelection => Selected is not null;

    public IReadOnlyList<string> PickerNames => PickerCategories.Select(category => CategoryNames.Of(Texts, category)).ToList();

    public int CategoryIndex
    {
        get => _categoryIndex;
        set
        {
            // The combo box reports -1 while its list is replaced (a language switch); keep the value.
            if (value < 0 || value == _categoryIndex)
                return;

            _categoryIndex = value;
            Changed(nameof(CategoryIndex));
            UpdatePreview();
        }
    }

    public Category? PickedCategory => _categoryIndex >= 0 && _categoryIndex < PickerCategories.Length ? PickerCategories[_categoryIndex] : null;

    public string? PreviewText
    {
        get => _previewText;
        private set
        {
            _previewText = value;
            Changed(nameof(PreviewText));
            Changed(nameof(HasPreview));
        }
    }

    public bool HasPreview => PreviewText is not null;

    public bool CanAlways
    {
        get => _canAlways;
        private set
        {
            _canAlways = value;
            Changed(nameof(CanAlways));
        }
    }

    public bool CanOnlyThisOne
    {
        get => _canOnlyThisOne;
        private set
        {
            _canOnlyThisOne = value;
            Changed(nameof(CanOnlyThisOne));
        }
    }

    public bool ShowOwnTransferNote
    {
        get => _showOwnTransferNote;
        private set
        {
            _showOwnTransferNote = value;
            Changed(nameof(ShowOwnTransferNote));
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
            Changed(nameof(ShowNoTransactions));
        }
    }

    public bool HasError => Error is not null;

    /// <summary>The error of reading the rows, shown in the table panel, not the correction panel.</summary>
    public string? ReadError
    {
        get => _readError;
        private set
        {
            _readError = value;
            Changed(nameof(ReadError));
            Changed(nameof(HasReadError));
            Changed(nameof(ShowNoTransactions));
        }
    }

    public bool HasReadError => ReadError is not null;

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

    /// <summary>Reads the database and rebuilds the rows for the current filters.</summary>
    public void Refresh()
    {
        Error = null;
        Note = null;
        ReadError = null;
        try
        {
            ReadAll();
        }
        catch (Exception error)
        {
            // A damaged data page must not stop the app: the table shows the error and the Data
            // menu with Restore stays reachable.
            ReadError = ErrorText.For(Texts, error);
            _read = [];
        }

        ApplySearchAndCategory();
    }

    /// <summary>Saves the picked category for the selected payment only.</summary>
    public void ApplyOnlyThisOne()
    {
        var row = Selected;
        var category = PickedCategory;
        var session = _session();
        if (row is null || category is null || session is null)
        {
            return;
        }

        Exception? failed = null;
        try
        {
            session.SetManualCategory(row.Id, category.Value);
        }
        catch (Exception error)
        {
            failed = error;
        }

        Refresh();
        Report(failed, row.Id);
    }

    /// <summary>Saves the picked category as a learned rule for the payee of the selected payment.</summary>
    public void ApplyAlways()
    {
        var row = Selected;
        var category = PickedCategory;
        var session = _session();
        if (row is null || category is null || session is null)
        {
            return;
        }

        var key = RuleKey.For(row.Fields);
        if (key is null)
        {
            return;
        }

        Exception? failed = null;
        try
        {
            using var transaction = session.BeginTransaction();
            session.AddOrUpdateRule(row.AccountId, key.Kind, key.Key, category.Value);
            transaction.Commit();
        }
        catch (Exception error)
        {
            failed = error;
        }

        Refresh();
        Report(failed, row.Id);
    }

    /// <summary>Re-builds every text after a language switch.</summary>
    public void RefreshTexts()
    {
        Changed(nameof(Texts));
        Changed(nameof(PickerNames));
        // The new name list clears the combo box; push the kept index back into it.
        Changed(nameof(CategoryIndex));
        Refresh();
    }

    private void OnFiltersChanged()
    {
        if (!IsShown)
        {
            return;
        }

        // A category pick only re-filters the rows already read; the person, account and period
        // picks change what is read, so they read the database again.
        if (_filters.Person != _readPerson || _filters.AccountId != _readAccount || _filters.PeriodMonths != _readPeriod)
        {
            Refresh();
        }
        else
        {
            ApplySearchAndCategory();
        }
    }

    private void Report(Exception? failed, long rowId)
    {
        if (failed is not null)
        {
            Error = ErrorText.For(Texts, failed);
        }
        else
        {
            Note = Texts.SavedNote;
        }

        Selected = Rows.FirstOrDefault(row => row.Id == rowId);
    }

    private void ReadAll()
    {
        var session = _session();
        if (session is null)
        {
            _read = [];
            return;
        }

        var (accounts, ibanKeys, rules) = CategorizationInputs(session);
        _readPerson = _filters.Person;
        _readAccount = _filters.AccountId;
        _readPeriod = _filters.PeriodMonths;
        var currentMonth = BalanceSeries.MonthOf(DateOnly.FromDateTime(_clock.GetLocalNow().DateTime));
        var firstMonth = BalanceSeries.MonthsBefore(currentMonth, _filters.PeriodMonths - 1);
        var pickedAccount = _filters.AccountId;

        var read = new List<TransactionRow>();
        foreach (var account in accounts)
        {
            var share = Shares.Of(account.Owner, _filters.Person);
            if (share == 0 || (pickedAccount is { } id && account.Id != id))
            {
                continue;
            }

            foreach (var transaction in session.ListTransactions(account.Id))
            {
                if (string.CompareOrdinal(BalanceSeries.MonthOf(transaction.BookingDate), firstMonth) < 0)
                {
                    continue;
                }

                var fields = FieldsOf(transaction);
                var categorization = Categorizer.Of(fields, ibanKeys, rules, transaction.ManualCategory, transaction.SavedCategory);
                // The same share and rounding as the overview: with one person picked, a joint
                // account counts for that person's half.
                var amount = (long)Math.Round(share * transaction.AmountCents, MidpointRounding.AwayFromZero);
                read.Add(new TransactionRow(
                    transaction.Id,
                    account.Id,
                    transaction.BookingDate.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture),
                    transaction.CounterpartyName ?? "-",
                    account.Iban,
                    categorization.Category is { } category ? CategoryNames.Of(Texts, category) : "-",
                    categorization.Why is { } why ? CategoryNames.WhyOf(Texts, why) : "-",
                    AmountText.InCurrency(account.Currency, amount, withCents: true),
                    transaction.BookingDate,
                    fields,
                    categorization.Category));
            }
        }

        _read = read.OrderByDescending(row => row.BookingDate).ThenByDescending(row => row.Id).ToList();
    }

    private void ApplySearchAndCategory()
    {
        var filter = _filters.SelectedCategoryFilter;
        var search = _searchText.Trim();
        Rows = _read.Where(row => MatchesCategory(row, filter) && MatchesSearch(row, search)).ToList();
        Changed(nameof(Rows));
        Changed(nameof(HasRows));
        Changed(nameof(ShowNoTransactions));
        Changed(nameof(ShowPickHint));

        // Keep the selection on the rebuilt row, and drop it when the filters hide the row. The
        // rebuilt row is a new instance and can hold new data (an import, a level change), so the
        // preview is computed again for it.
        if (Selected is { } selected)
        {
            var kept = Rows.FirstOrDefault(row => row.Id == selected.Id);
            if (kept is null)
            {
                Selected = null;
            }
            else if (!ReferenceEquals(kept, selected))
            {
                _selected = kept;
                Changed(nameof(Selected));
                UpdatePreview();
            }
        }
    }

    private static bool MatchesCategory(TransactionRow row, CategoryFilter filter)
    {
        if (filter.Group is { } group)
        {
            return row.CurrentCategory is { } category && Categories.GroupOf(category) == group;
        }

        return filter.Category is null || row.CurrentCategory == filter.Category;
    }

    private static bool MatchesSearch(TransactionRow row, string search) =>
        search.Length == 0
        || (row.Fields.CounterpartyName?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false)
        || (row.Fields.Description?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false);

    // The count the panel shows before a rule is saved: how many payments would get another
    // category, over every account, because a rule works everywhere. Choices made by hand and own
    // transfers never change, so the categorizer itself keeps them out of the count.
    private void UpdatePreview()
    {
        var row = Selected;
        var category = PickedCategory;
        CanAlways = false;
        CanOnlyThisOne = false;
        PreviewText = null;
        ShowOwnTransferNote = false;
        if (row is null)
        {
            return;
        }

        if (row.CurrentCategory == Category.OwnTransfer)
        {
            // The app detects own transfers itself; there is nothing to correct.
            ShowOwnTransferNote = true;
            return;
        }

        if (category is null)
        {
            return;
        }

        CanOnlyThisOne = true;
        try
        {
            var key = RuleKey.For(row.Fields);
            CanAlways = key is not null;
            if (key is { } ruleKey)
            {
                PreviewText = string.Format(Texts.PaymentsChange, CountChanges(row.AccountId, ruleKey.Kind, ruleKey.Key, category.Value));
            }
        }
        catch (Exception error)
        {
            // A damaged data page must not stop the app: the count reads every account, also ones
            // outside the filter. The panel shows the error and the save buttons stay reachable.
            Error = ErrorText.For(Texts, error);
            CanAlways = false;
        }
    }

    private int CountChanges(long accountId, RuleKind kind, string key, Category category)
    {
        var session = _session();
        if (session is null)
        {
            return 0;
        }

        var (accounts, ibanKeys, rules) = CategorizationInputs(session);
        var withRule = rules.Where(rule => !(rule.Kind == kind && RuleKey.IsSame(kind, rule.Key, key))).ToList();
        withRule.Add(new CategoryRule(0, accountId, kind, key, category));

        var changed = 0;
        foreach (var account in accounts)
        {
            foreach (var transaction in session.ListTransactions(account.Id))
            {
                var fields = FieldsOf(transaction);
                var before = Categorizer.Of(fields, ibanKeys, rules, transaction.ManualCategory, transaction.SavedCategory).Category;
                var after = Categorizer.Of(fields, ibanKeys, withRule, transaction.ManualCategory, transaction.SavedCategory).Category;
                if (before != after)
                {
                    changed++;
                }
            }
        }

        return changed;
    }

    private void Changed(string property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));

    // What the categorizer needs besides the payment itself: the accounts, the household IBAN keys
    // and the learned rules. The rows and the preview count share one read of them.
    private static (IReadOnlyList<Account> Accounts, HashSet<string> IbanKeys, IReadOnlyList<CategoryRule> Rules) CategorizationInputs(VaultSession session)
    {
        var accounts = session.ListAccounts();
        var ibanKeys = new HashSet<string>(accounts.Select(account => Ibans.KeyOf(account.Iban)), StringComparer.Ordinal);
        return (accounts, ibanKeys, session.ListRules());
    }

    private static PaymentFields FieldsOf(Transaction transaction) =>
        new(transaction.CounterpartyIban, transaction.CounterpartyName, transaction.CreditorId, transaction.Description);
}
