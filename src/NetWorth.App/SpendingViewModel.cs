using System.ComponentModel;
using System.Globalization;
using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>
/// The Spending screen: the spending of the last full month per category against the months before,
/// the picked category per month with its payments, and twelve months per category. The filters
/// decide which payments count; the month math is in NetWorth.Lib.
/// </summary>
public sealed class SpendingViewModel : INotifyPropertyChanged
{
    private const int YearMonths = 12;

    // The payments of the picked category the screen lists; the Transactions screen has them all.
    private const int ListedPayments = 8;

    private readonly Func<VaultSession?> _session;
    private readonly Func<Texts> _texts;
    private readonly FiltersViewModel _filters;
    private readonly TimeProvider _clock;
    private MonthlyFlows? _flows;
    private IReadOnlyList<CategorizedPayment> _payments = [];
    private CategorySpendingRow? _selected;
    // The picked category, kept over a refresh; a null category is spending without one.
    private (bool Has, Category? Category) _pick;
    private bool _replacingRows;
    private bool _isTableVisible;

    public SpendingViewModel(Func<VaultSession?> session, Func<Texts> texts, FiltersViewModel filters, TimeProvider? clock = null)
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

    public bool HasPayments { get; private set; }

    // The empty text shows only when no error hides the payments.
    public bool HasNoPayments => !HasPayments && !HasError;

    public string? Error { get; private set; }

    public bool HasError => Error is not null;

    public string? BalancesOnlyNote { get; private set; }

    public bool HasBalancesOnlyNote => BalancesOnlyNote is not null;

    public string? DataUpToNote { get; private set; }

    public bool HasDataUpToNote => DataUpToNote is not null;

    public string PaymentsTitle { get; private set; } = "";

    public string Title { get; private set; } = "";

    public string TotalText { get; private set; } = "";

    public string MonthHeader { get; private set; } = "";

    public IReadOnlyList<CategorySpendingRow> Rows { get; private set; } = [];

    public bool HasRows => Rows.Count > 0;

    public bool HasNoRows => !HasRows;

    public CategorySpendingRow? Selected
    {
        get => _selected;
        set
        {
            // While the rows are replaced, the list box writes what it has selected itself. That is
            // not a pick: the selection is restored right after. It also reports no selection while
            // it is torn down.
            if (_replacingRows || value is null)
                return;

            _selected = value;
            _pick = (true, value.Category);
            Changed(nameof(Selected));
            BuildDetail();
        }
    }

    public string DetailTitle { get; private set; } = "";

    /// <summary>The names of the rows, for the box that picks the category to show.</summary>
    public IReadOnlyList<string> PickerNames => Rows.Select(row => row.Name).ToList();

    /// <summary>The picked row in that box: the category the detail panel shows.</summary>
    public int PickerIndex
    {
        get
        {
            for (var index = 0; index < Rows.Count; index++)
            {
                if (ReferenceEquals(Rows[index], _selected))
                    return index;
            }

            return -1;
        }
        set
        {
            // The box reports -1 while its list is replaced; keep the pick then.
            if (_replacingRows || value < 0 || value >= Rows.Count)
                return;

            Selected = Rows[value];
        }
    }

    /// <summary>The spending in the picked category per month, over the period of the filters.</summary>
    public IReadOnlyList<MonthBar> Bars { get; private set; } = [];

    public long? AverageCents { get; private set; }

    /// <summary>
    /// Whether the chart has a dashed line: not without a month before the shown one, and not when
    /// the picked period has no month to draw.
    /// </summary>
    public bool HasAverage => AverageCents is not null && Bars.Count > 0;

    public IReadOnlyList<MonthRow> DetailMonths { get; private set; } = [];

    public IReadOnlyList<SpendingPaymentRow> Payments { get; private set; } = [];

    public string? MorePaymentsText { get; private set; }

    public bool HasMorePayments => MorePaymentsText is not null;

    public IReadOnlyList<string> YearHeaders { get; private set; } = [];

    public IReadOnlyList<SpendingYearRow> YearRows { get; private set; } = [];

    /// <summary>The platforms money went out to, with what came back; hidden without such a payment.</summary>
    public IReadOnlyList<MovedRow> MovedRows { get; private set; } = [];

    public bool HasMoved => MovedRows.Count > 0;

    public bool IsTableVisible
    {
        get => _isTableVisible;
        private set
        {
            _isTableVisible = value;
            Changed(nameof(IsTableVisible));
            Changed(nameof(TableButtonText));
        }
    }

    public string TableButtonText => IsTableVisible ? Texts.HideTable : Texts.ShowAsTable;

    /// <summary>Shows or hides the table next to the chart of the picked category.</summary>
    public void ToggleTable() => IsTableVisible = !IsTableVisible;

    /// <summary>Reads the database and rebuilds every number and row for the current filters.</summary>
    public void Refresh()
    {
        Error = null;
        _flows = null;
        _payments = [];
        BalancesOnlyNote = null;
        try
        {
            if (_session() is { } session)
            {
                var (flows, payments, balancesOnly) = SpendingPanels.Read(session, _filters);
                _flows = flows;
                _payments = payments;
                BalancesOnlyNote = SpendingPanels.BalancesOnlyNote(Texts, balancesOnly);
            }
        }
        catch (Exception error)
        {
            // A damaged data page must not stop the app: the screen shows the error, and Restore on
            // Household stays reachable.
            Error = ErrorText.For(Texts, error);
        }

        HasPayments = _flows?.FirstMonth is not null;
        Changed(nameof(HasPayments));
        Changed(nameof(HasNoPayments));
        Changed(nameof(Error));
        Changed(nameof(HasError));
        Changed(nameof(BalancesOnlyNote));
        Changed(nameof(HasBalancesOnlyNote));
        BuildRows();
    }

    /// <summary>Re-builds every text after a language switch.</summary>
    public void RefreshTexts()
    {
        Changed(nameof(Texts));
        Changed(nameof(TableButtonText));
        Changed(nameof(PickerNames));
        Changed(nameof(PickerIndex));
        Refresh();
    }

    private void OnFiltersChanged()
    {
        if (IsShown)
        {
            Refresh();
        }
    }

    // A category pick only filters what is already read.
    private void OnCategoryChanged()
    {
        if (IsShown)
        {
            BuildRows();
        }
    }

    // The category table of the month and the twelve months under it, then the picked category.
    private void BuildRows()
    {
        var month = SpendingPanels.LastFullMonth(_clock);
        var filter = _filters.SelectedCategoryFilter;
        var flows = HasPayments ? _flows : null;
        // The column is narrow and the title above it has the year, so the heading is the month alone.
        MonthHeader = BalanceSeries.DateOf(month).ToString("MMMM", CultureInfo.CurrentCulture);
        Title = string.Format(Texts.SpendingIn, SpendingPanels.MonthName(month));
        TotalText = flows is null ? "-" : SpendingPanels.TotalText(flows, month, filter);
        DataUpToNote = flows is null ? null : SpendingPanels.PaymentsUpToNote(Texts, flows, month, _clock);
        PaymentsTitle = string.Format(Texts.PaymentsIn, SpendingPanels.MonthName(month));
        Rows = flows is null ? [] : SpendingPanels.Rows(flows, month, filter, Texts);
        // A month the payments do not reach shows a dash, as in the rest of the screen.
        MovedRows = MovedPanels.Rows(Texts, _payments, month, YearMonths, flows?.Known([month]).Count > 0);
        BuildYear(flows, month, filter);

        _replacingRows = true;
        Changed(nameof(Rows));
        _replacingRows = false;
        // Keep the picked category when the filters still show it, else take the largest.
        _selected = Rows.FirstOrDefault(row => _pick.Has && row.Category == _pick.Category) ?? Rows.FirstOrDefault();
        Changed(nameof(Selected));
        Changed(nameof(PickerNames));
        Changed(nameof(PickerIndex));
        Changed(nameof(MonthHeader));
        Changed(nameof(Title));
        Changed(nameof(TotalText));
        Changed(nameof(DataUpToNote));
        Changed(nameof(HasDataUpToNote));
        Changed(nameof(PaymentsTitle));
        Changed(nameof(HasRows));
        Changed(nameof(HasNoRows));
        Changed(nameof(MovedRows));
        Changed(nameof(HasMoved));
        BuildDetail();
    }

    private void BuildYear(MonthlyFlows? flows, string month, CategoryFilter filter)
    {
        var months = BalanceSeries.MonthsUpTo(month, YearMonths);
        YearHeaders = months.Select((shown, index) => ChartParts.MonthLabel(shown, index == 0)).ToList();
        if (flows is null || Rows.Count == 0)
        {
            YearRows = [];
        }
        else
        {
            // A month the payments do not reach shows a dash, not zero.
            var known = flows.Known(months).ToHashSet(StringComparer.Ordinal);
            SpendingYearRow RowOf(string name, Func<string, long> spent, bool isTotal)
            {
                var cents = months.Select(spent).ToList();
                var cells = months.Select((shown, index) => known.Contains(shown) ? AmountText.Euros(cents[index]) : "-").ToList();
                return new SpendingYearRow(name, cells, known.Count > 0 ? AmountText.Euros(cents.Sum()) : "-", isTotal);
            }

            var rows = Rows.Select(row => RowOf(row.Name, shown => flows.Spending(shown, row.Category), false)).ToList();
            rows.Add(RowOf(Texts.Total, shown => SpendingPanels.Total(flows, shown, filter), true));
            YearRows = rows;
        }

        Changed(nameof(YearHeaders));
        Changed(nameof(YearRows));
    }

    private void BuildDetail()
    {
        var month = SpendingPanels.LastFullMonth(_clock);
        if (_flows is { } flows && _selected is { } picked)
        {
            var months = flows.Known(BalanceSeries.MonthsUpTo(month, _filters.PeriodMonthsUpTo(month)));
            DetailTitle = string.Format(Texts.CategoryPerMonth, picked.Name);
            Bars = months.Select(shown => new MonthBar(shown, flows.Spending(shown, picked.Category))).ToList();
            // The same average the table holds the month against, so the screen has one.
            AverageCents = SpendingPanels.Average(flows, month, picked.Category);
            DetailMonths = months.Reverse()
                .Select(shown => new MonthRow(SpendingPanels.MonthName(shown), AmountText.Euros(flows.Spending(shown, picked.Category))))
                .ToList();
            var payments = _payments
                .Where(payment => BalanceSeries.MonthOf(payment.Transaction.BookingDate) == month
                    && payment.Categorization.Category == picked.Category
                    && MonthlyFlows.KindOf(payment.Categorization.Category, payment.AmountCents) == FlowKind.Spending)
                .OrderByDescending(payment => payment.Transaction.BookingDate)
                .ThenByDescending(payment => payment.Transaction.Id)
                .ToList();
            var today = DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);
            Payments = payments.Take(ListedPayments)
                .Select(payment => new SpendingPaymentRow(
                    DisplayText.Date(payment.Transaction.BookingDate, today),
                    payment.Transaction.CounterpartyName ?? "-",
                    payment.Account.DisplayName(),
                    AmountText.Euros(payment.AmountCents, withCents: true)))
                .ToList();
            MorePaymentsText = payments.Count > ListedPayments ? string.Format(Texts.MorePayments, payments.Count - ListedPayments) : null;
        }
        else
        {
            DetailTitle = "";
            Bars = [];
            AverageCents = null;
            DetailMonths = [];
            Payments = [];
            MorePaymentsText = null;
        }

        Changed(nameof(DetailTitle));
        Changed(nameof(Bars));
        Changed(nameof(AverageCents));
        Changed(nameof(HasAverage));
        Changed(nameof(DetailMonths));
        Changed(nameof(Payments));
        Changed(nameof(MorePaymentsText));
        Changed(nameof(HasMorePayments));
    }

    private void Changed(string property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
}
