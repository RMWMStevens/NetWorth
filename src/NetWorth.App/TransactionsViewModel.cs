using System.ComponentModel;
using System.Globalization;
using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>
/// The Transactions screen: every payment under the filters, with its category and the step that
/// gave it, the payments that wait with a suggested category, and the correction panel. A
/// correction saves a choice for one payment or a learned rule for its payee. The panel first shows
/// how many payments the rule changes, and a rule never overrules a choice made by hand. Answering
/// a suggestion also counts whether it was right.
/// </summary>
public sealed class TransactionsViewModel : INotifyPropertyChanged
{
    private static readonly Category[] PickerCategories = [.. Categories.All];

    private readonly Func<VaultSession?> _session;
    private readonly Func<Texts> _texts;
    private readonly FiltersViewModel _filters;
    private readonly TimeProvider _clock;
    private List<TransactionRow> _read = [];
    private string _searchText = "";
    private TransactionRow? _selected;
    private int _categoryIndex = -1;
    private bool _replacingRows;
    private string? _error;
    private string? _readError;
    private string? _note;
    private string? _previewText;
    private bool _canAlways;
    private bool _canOnlyThisOne;
    private bool _showOwnTransferNote;
    private bool _showOwnTransferPickNote;
    private bool _showMovedPickNote;
    private bool _showKeywordBox;
    private string _keywordText = "";
    private (int Right, int Answered) _score;
    private Counted? _counted;

    private sealed record Counted(
        HashSet<string> IbanKeys,
        IReadOnlyList<CategoryRule> Rules,
        List<(PaymentFields Fields, Category? Manual, Category? Saved, Category? Before)> Payments);

    // Below this the panel asks to check the suggestion.
    private const double SureEnough = 0.75;

    public TransactionsViewModel(Func<VaultSession?> session, Func<Texts> texts, FiltersViewModel filters, TimeProvider? clock = null)
    {
        _session = session;
        _texts = texts;
        _filters = filters;
        _clock = clock ?? TimeProvider.System;
        _filters.Changed += OnFiltersChanged;
        _filters.CategoryChanged += OnCategoryChanged;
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
            // While the rows are replaced, the list box writes what it has selected itself. That is
            // not a pick: the selection is restored right after.
            if (_replacingRows)
                return;

            _selected = value;
            // The picker starts at the row's own category, a suggested one too, so one click
            // accepts a suggestion. Without one it starts at nothing picked (-1), so one click
            // cannot save a category nobody saw.
            _categoryIndex = value?.CurrentCategory is { } current ? Array.IndexOf(PickerCategories, current) : -1;
            // A new payment starts the keyword box with the words the description offers.
            _keywordText = RuleKey.KeywordDefault(value?.Fields.Description);
            Changed(nameof(Selected));
            Changed(nameof(HasSelection));
            Changed(nameof(ShowPickHint));
            Changed(nameof(CategoryIndex));
            Changed(nameof(KeywordText));
            ChangedSelectedSuggestion();
            UpdatePreview();
        }
    }

    /// <summary>The payments in the table that wait with a suggested category, newest first.</summary>
    public IReadOnlyList<TransactionRow> Waiting { get; private set; } = [];

    public bool HasWaiting => Waiting.Count > 0;

    /// <summary>The selected payment in the list of waiting ones, or null when it does not wait.</summary>
    public TransactionRow? SelectedWaiting
    {
        get => Selected is { IsSuggestion: true } row ? row : null;
        set
        {
            // The list box reports no selection when the selected payment is not in its list.
            if (value is not null)
            {
                Selected = value;
            }
        }
    }

    /// <summary>
    /// How many payments wait under the person, account and period filters, whatever the search and
    /// category filter show.
    /// </summary>
    public int WaitingCount => _read.Count(row => row.IsSuggestion);

    public bool HasSuggestion => Selected is { IsSuggestion: true };

    public string? SuggestionNote => Selected is { Sure: { } sure }
        ? sure >= SureEnough ? Texts.SuggestionSure : Texts.SuggestionUnsure
        : null;

    /// <summary>How often an answered suggestion was right.</summary>
    public string ScoreText => _score.Answered == 0
        ? Texts.SuggestionScoreEmpty
        : string.Format(Texts.SuggestionScore, _score.Right, _score.Answered);

    public bool ShowSuggestions => HasWaiting || _score.Answered > 0;

    /// <summary>Selects the waiting payment after the selected one, the first after the last.</summary>
    public void SelectNextWaiting()
    {
        if (!HasWaiting)
        {
            return;
        }

        var at = IndexInWaiting(Selected?.Id);
        Selected = Waiting[(at + 1) % Waiting.Count];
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

    public bool ShowOwnTransferPickNote
    {
        get => _showOwnTransferPickNote;
        private set
        {
            _showOwnTransferPickNote = value;
            Changed(nameof(ShowOwnTransferPickNote));
        }
    }

    /// <summary>Whether the panel shows the text box for the words a keyword rule keys on.</summary>
    public bool ShowKeywordBox
    {
        get => _showKeywordBox;
        private set
        {
            if (value == _showKeywordBox)
                return;

            _showKeywordBox = value;
            Changed(nameof(ShowKeywordBox));
            Changed(nameof(AlwaysButtonText));
        }
    }

    /// <summary>The words a keyword rule keys on; typing moves the count of payments that change.</summary>
    public string KeywordText
    {
        get => _keywordText;
        set
        {
            if (value == _keywordText)
                return;

            _keywordText = value;
            Changed(nameof(KeywordText));
            // Only the words changed, so the payments read for the count still hold.
            UpdatePreview(typing: true);
        }
    }

    public string AlwaysButtonText => ShowKeywordBox ? Texts.AlwaysForWords : Texts.AlwaysForPayee;

    public bool ShowMovedPickNote
    {
        get => _showMovedPickNote;
        private set
        {
            _showMovedPickNote = value;
            Changed(nameof(ShowMovedPickNote));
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
            // A damaged data page must not stop the app: the table shows the error, and Restore on
            // Household stays reachable.
            ReadError = ErrorText.For(Texts, error);
            _read = [];
        }

        ApplySearchAndCategory();
    }

    /// <summary>Reads again, keeping a category and keyword picked for the selected payment but not saved.</summary>
    public void KeepPick(Action readAgain)
    {
        var (id, category, keyword) = (Selected?.Id, CategoryIndex, KeywordText);
        readAgain();
        if (id is not null && Selected?.Id == id)
        {
            CategoryIndex = category;
            KeywordText = keyword;
        }
    }

    /// <summary>Saves the picked category for the selected payment only.</summary>
    public void ApplyOnlyThisOne()
    {
        var row = Selected;
        var category = PickedCategory;
        var session = _session();
        if (row is null || row.OwnByIban || category is null || session is null)
        {
            return;
        }

        var position = IndexInWaiting(row.Id);
        Exception? failed = null;
        try
        {
            using var transaction = session.BeginTransaction();
            session.SetManualCategory(row.Id, category.Value);
            CountAnswer(session, row, category.Value);
            transaction.Commit();
        }
        catch (Exception error)
        {
            failed = error;
        }

        Refresh();
        Report(failed, row.Id, position);
    }

    /// <summary>Saves the picked category as a learned rule for the payee of the selected payment.</summary>
    public void ApplyAlways()
    {
        var row = Selected;
        var category = PickedCategory;
        var session = _session();
        if (row is null || row.OwnByIban || category is null || session is null)
        {
            return;
        }

        var key = RuleKey.For(row.Fields);
        if (key is null)
        {
            return;
        }

        // A keyword rule saves the words in the box, not the whole description with its order number.
        var ruleKey = key.Kind == RuleKind.Keyword ? _keywordText.Trim() : key.Key;
        if (key.Kind == RuleKind.Keyword && !RuleKey.KeywordIsUsable(ruleKey, row.Fields.Description))
        {
            return;
        }

        var position = IndexInWaiting(row.Id);
        Exception? failed = null;
        try
        {
            using var transaction = session.BeginTransaction();
            session.AddOrUpdateRule(row.AccountId, key.Kind, ruleKey, category.Value, key.PayeeName);
            CountAnswer(session, row, category.Value);
            transaction.Commit();
        }
        catch (Exception error)
        {
            failed = error;
        }

        Refresh();
        Report(failed, row.Id, position);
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
        if (IsShown)
        {
            Refresh();
        }
    }

    private void OnCategoryChanged()
    {
        if (IsShown)
        {
            ApplySearchAndCategory();
        }
    }

    // The answer to a suggestion is the category saved for it: right when it is the suggested one.
    private static void CountAnswer(VaultSession session, TransactionRow row, Category category)
    {
        if (row.IsSuggestion)
        {
            session.CountSuggestionAnswer(row.CurrentCategory == category);
        }
    }

    private int IndexInWaiting(long? rowId)
    {
        for (var index = 0; index < Waiting.Count; index++)
        {
            if (Waiting[index].Id == rowId)
            {
                return index;
            }
        }

        return -1;
    }

    private void Report(Exception? failed, long rowId, int waitingPosition)
    {
        // First the selection: a new selection clears the message of the one before. An answered
        // suggestion moves on to the payment that waits in its place.
        Selected = failed is null && waitingPosition >= 0 && HasWaiting
            ? Waiting[Math.Min(waitingPosition, Waiting.Count - 1)]
            : Rows.FirstOrDefault(row => row.Id == rowId);
        if (failed is not null)
        {
            Error = ErrorText.For(Texts, failed);
        }
        else
        {
            Note = Texts.SavedNote;
        }
    }

    private void ReadAll()
    {
        var session = _session();
        if (session is null)
        {
            _read = [];
            _score = default;
            return;
        }

        _score = session.SuggestionScore();
        var today = DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);
        var currentMonth = BalanceSeries.MonthOf(today);
        var firstMonth = BalanceSeries.MonthsBefore(currentMonth, _filters.PeriodMonthsUpTo(currentMonth) - 1);

        var read = new List<TransactionRow>();
        foreach (var (account, transaction, fields, categorization, amount) in CategorizedPayments.Of(session, _filters, firstMonth))
        {
            read.Add(new TransactionRow(
                transaction.Id,
                account.Id,
                DisplayText.Date(transaction.BookingDate, today),
                transaction.CounterpartyName ?? "-",
                account.DisplayName(),
                categorization.Category is { } category ? CategoryNames.Of(Texts, category) : "-",
                categorization.Why is { } why ? CategoryNames.WhyOf(Texts, why) : "-",
                AmountText.InCurrency(account.Currency, amount, withCents: true),
                transaction.BookingDate,
                fields,
                categorization.Category,
                transaction.SavedCategory is not null,
                categorization.Why == CategoryWhy.OwnTransfer,
                categorization.Sure));
        }

        _read = read.OrderByDescending(row => row.BookingDate).ThenByDescending(row => row.Id).ToList();
    }

    private void ApplySearchAndCategory()
    {
        var filter = _filters.SelectedCategoryFilter;
        var search = _searchText.Trim();
        var selected = Selected;
        Rows = _read.Where(row => filter.Matches(row.CurrentCategory) && MatchesSearch(row, search)).ToList();
        Waiting = Rows.Where(row => row.IsSuggestion).ToList();
        _replacingRows = true;
        Changed(nameof(Rows));
        Changed(nameof(Waiting));
        _replacingRows = false;
        Changed(nameof(HasWaiting));
        Changed(nameof(WaitingCount));
        Changed(nameof(ScoreText));
        Changed(nameof(ShowSuggestions));
        Changed(nameof(HasRows));
        Changed(nameof(ShowNoTransactions));
        Changed(nameof(ShowPickHint));

        // Keep the selection on the rebuilt row. When the filters hide the picked row, or none was
        // picked, the first payment that waits takes its place, so the panel stays open while
        // payments wait. The rebuilt row is a new instance and can hold new data (an import, a
        // level change), so the preview is computed again for it.
        var kept = selected is null ? null : Rows.FirstOrDefault(row => row.Id == selected.Id);
        if (kept is null)
        {
            var pick = Waiting.FirstOrDefault();
            if (!ReferenceEquals(pick, Selected))
            {
                Selected = pick;
            }

            return;
        }

        // Also for the same instance: the list box lost its selection with the old list.
        _selected = kept;
        Changed(nameof(Selected));
        ChangedSelectedSuggestion();
        if (!ReferenceEquals(kept, selected))
        {
            UpdatePreview();
        }
    }

    private static bool MatchesSearch(TransactionRow row, string search) =>
        search.Length == 0
        || (row.Fields.CounterpartyName?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false)
        || (row.Fields.Description?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false);

    // The count the panel shows before a rule is saved: how many payments would get another
    // category, over every account, because a rule works everywhere. Choices made by hand and own
    // transfers found by IBAN never change, so the categorizer itself keeps them out of the count. A
    // suggestion counts as no category here, so a payment the rule confirms counts too.
    private void UpdatePreview(bool typing = false)
    {
        var row = Selected;
        var category = PickedCategory;
        if (!typing)
        {
            _counted = null;
        }

        CanAlways = false;
        CanOnlyThisOne = false;
        PreviewText = null;
        ShowOwnTransferNote = false;
        ShowOwnTransferPickNote = false;
        ShowMovedPickNote = false;
        // A rule never overrules a saved category, so it could not change such a payment. The box
        // is set once: hiding it for a moment would take the focus from the one who types in it.
        var key = row is { OwnByIban: false, HasSavedCategory: false } && category is not null ? RuleKey.For(row.Fields) : null;
        ShowKeywordBox = key is { Kind: RuleKind.Keyword };
        // A message is about the payment and the pick it came with.
        Error = null;
        Note = null;

        if (row is null)
        {
            return;
        }

        if (row.OwnByIban)
        {
            // Detected by IBAN, which ranks above every choice: there is nothing to correct.
            ShowOwnTransferNote = true;
            return;
        }

        if (category is null)
        {
            return;
        }

        ShowOwnTransferPickNote = category == Category.OwnTransfer;
        ShowMovedPickNote = category == Category.Moved;

        CanOnlyThisOne = true;
        try
        {
            // A keyword rule needs words that are in this payment's description.
            var ruleKey = key is { Kind: RuleKind.Keyword } ? _keywordText.Trim() : key?.Key;
            CanAlways = key is not null
                && (key.Kind != RuleKind.Keyword || RuleKey.KeywordIsUsable(ruleKey, row.Fields.Description));
            if (key is { } match && CanAlways)
            {
                PreviewText = string.Format(Texts.PaymentsChange, CountChanges(row.AccountId, match.Kind, ruleKey!, category.Value, match.PayeeName));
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

    private int CountChanges(long accountId, RuleKind kind, string key, Category category, string? payeeName)
    {
        var session = _session();
        if (session is null)
        {
            return 0;
        }

        var (ibanKeys, rules, payments) = _counted ??= ReadForCount(session);
        var withRule = rules.Where(rule => !(rule.Kind == kind && RuleKey.IsSame(kind, rule.Key, key) && RuleKey.IsSamePayee(rule.PayeeName, payeeName))).ToList();
        // The highest ID, as the saved rule gets: it wins over an older rule that matches too.
        withRule.Add(new CategoryRule(long.MaxValue, accountId, kind, key, category, payeeName));

        return payments.Count(payment => Categorizer.Of(payment.Fields, ibanKeys, withRule, payment.Manual, payment.Saved).Category != payment.Before);
    }

    // Every payment of every account with the category it has now, read once per selection and pick.
    private static Counted ReadForCount(VaultSession session)
    {
        var (accounts, ibanKeys, rules) = CategorizationInputs.Of(session);
        var payments = new List<(PaymentFields, Category?, Category?, Category?)>();
        foreach (var account in accounts)
        {
            foreach (var transaction in session.ListTransactions(account.Id))
            {
                var fields = CategorizationInputs.FieldsOf(transaction);
                var before = Categorizer.Of(fields, ibanKeys, rules, transaction.ManualCategory, transaction.SavedCategory).Category;
                payments.Add((fields, transaction.ManualCategory, transaction.SavedCategory, before));
            }
        }

        return new Counted(ibanKeys, rules, payments);
    }

    private void ChangedSelectedSuggestion()
    {
        Changed(nameof(SelectedWaiting));
        Changed(nameof(HasSuggestion));
        Changed(nameof(SuggestionNote));
    }

    private void Changed(string property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
}
