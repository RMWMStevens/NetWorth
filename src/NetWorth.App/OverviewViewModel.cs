using System.ComponentModel;
using System.Globalization;
using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>
/// The Overview screen: the net worth now and against 12 months ago, the net worth per month as a
/// chart with its table, the accounts with their balances, what was left over in the last full month,
/// the savings rate, income against spending, and that month's spending per category. The filters
/// decide which accounts count and for how much; the month math is in NetWorth.Lib.
/// </summary>
public sealed class OverviewViewModel : INotifyPropertyChanged
{
    // Income against spending covers this many full months; so does the savings rate.
    private const int FlowMonthCount = 12;

    private readonly Func<VaultSession?> _session;
    private readonly Func<Texts> _texts;
    private readonly FiltersViewModel _filters;
    private readonly TimeProvider _clock;
    private bool _isTableVisible;
    private bool _isFlowTableVisible;
    private MonthlyFlows? _flows;

    public OverviewViewModel(Func<VaultSession?> session, Func<Texts> texts, FiltersViewModel filters, TimeProvider? clock = null)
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

    public bool HasAccounts { get; private set; }

    // The empty state shows only when no error hides the accounts.
    public bool HasNoAccounts => !HasAccounts && !HasError;

    public string? Error { get; private set; }

    public bool HasError => Error is not null;

    public string NetWorthText { get; private set; } = "-";

    public string In12MonthsText { get; private set; } = "-";

    public IReadOnlyList<MonthBalance> Series { get; private set; } = [];

    public IReadOnlyList<MonthRow> Months { get; private set; } = [];

    public IReadOnlyList<OverviewAccountRow> Accounts { get; private set; } = [];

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

    /// <summary>Shows or hides the table next to the chart.</summary>
    public void ToggleTable() => IsTableVisible = !IsTableVisible;

    public bool HasPayments { get; private set; }

    public string LeftOverLabel { get; private set; } = "";

    public string LeftOverText { get; private set; } = "-";

    public string SavingsRateText { get; private set; } = "-";

    /// <summary>Income and spending of the last full months, for the chart and its table.</summary>
    public IReadOnlyList<MonthBar> FlowBars { get; private set; } = [];

    public IReadOnlyList<FlowMonthRow> FlowRows { get; private set; } = [];

    public string SpendingTitle { get; private set; } = "";

    /// <summary>The spending of the last full month per category, under the category filter.</summary>
    public IReadOnlyList<CategorySpendingRow> SpendingRows { get; private set; } = [];

    public bool HasNoSpending => SpendingRows.Count == 0;

    public string? BalancesOnlyNote { get; private set; }

    public bool HasBalancesOnlyNote => BalancesOnlyNote is not null;

    public string? DataUpToNote { get; private set; }

    public bool HasDataUpToNote => DataUpToNote is not null;

    public bool IsFlowTableVisible
    {
        get => _isFlowTableVisible;
        private set
        {
            _isFlowTableVisible = value;
            Changed(nameof(IsFlowTableVisible));
            Changed(nameof(FlowTableButtonText));
        }
    }

    public string FlowTableButtonText => IsFlowTableVisible ? Texts.HideTable : Texts.ShowAsTable;

    /// <summary>Shows or hides the table next to the income and spending chart.</summary>
    public void ToggleFlowTable() => IsFlowTableVisible = !IsFlowTableVisible;

    /// <summary>Reads the database and rebuilds every number and row for the current filters.</summary>
    public void Refresh()
    {
        Error = null;
        try
        {
            ReadAll();
        }
        catch (Exception error)
        {
            // A damaged data page must not stop the app: the screen shows the error and the Data
            // menu with Restore stays reachable.
            Error = ErrorText.For(Texts, error);
            HasAccounts = false;
            NetWorthText = "-";
            In12MonthsText = "-";
            Series = [];
            Months = [];
            Accounts = [];
            _flows = null;
            HasPayments = false;
            BalancesOnlyNote = null;
            BuildFlows();
        }

        ChangedFlows();
        Changed(nameof(HasAccounts));
        Changed(nameof(HasNoAccounts));
        Changed(nameof(NetWorthText));
        Changed(nameof(In12MonthsText));
        Changed(nameof(Series));
        Changed(nameof(Months));
        Changed(nameof(Accounts));
        Changed(nameof(Error));
        Changed(nameof(HasError));
    }

    private void OnFiltersChanged()
    {
        if (IsShown)
        {
            Refresh();
        }
    }

    private void ReadAll()
    {
        var session = _session();
        var accounts = session?.ListAccounts() ?? [];
        HasAccounts = accounts.Count > 0;

        var currentMonth = BalanceSeries.MonthOf(DateOnly.FromDateTime(_clock.GetLocalNow().DateTime));
        var period = _filters.PeriodMonths;
        // Twelve months back always stays in reach, for the comparison of the strip.
        var firstMonth = BalanceSeries.MonthsBefore(currentMonth, Math.Max(period - 1, 12));
        var chartFirst = BalanceSeries.MonthsBefore(currentMonth, period - 1);

        var series = new List<AccountSeries>();
        var rows = new List<OverviewAccountRow>();
        foreach (var account in accounts)
        {
            var share = _filters.ShareOf(account);
            if (share == 0)
            {
                continue;
            }

            var (balances, dataUpTo) = BalancesOf(session!, account);
            var carried = BalanceSeries.CarryForward(balances, firstMonth, currentMonth);
            // Only euros count in the total; another currency would add apples and pears. The
            // account stays in the list, with its own currency on its balance.
            if (account.Currency == "EUR")
            {
                series.Add(new AccountSeries(carried, share));
            }

            var balance = carried.Count > 0
                ? AmountText.InCurrency(account.Currency, (long)Math.Round(share * carried[^1].BalanceCents, MidpointRounding.AwayFromZero), withCents: true)
                : "-";
            rows.Add(new OverviewAccountRow(
                account.Iban,
                account.Owner.NameIn(Texts),
                dataUpTo?.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture) ?? "-",
                balance));
        }

        // One total over the whole reach; the chart and its table take the tail the period asks for.
        var totals = NetWorthSeries.TotalPerMonth(series, firstMonth, currentMonth);
        var now = totals.LastOrDefault(row => row.Month == currentMonth);
        var before = totals.FirstOrDefault(row => row.Month == BalanceSeries.MonthsBefore(currentMonth, 12));
        NetWorthText = now is null ? "-" : AmountText.Euros(now.BalanceCents);
        In12MonthsText = now is null || before is null ? "-" : AmountText.SignedEuros(now.BalanceCents - before.BalanceCents);

        var chart = totals.Where(row => string.CompareOrdinal(row.Month, chartFirst) >= 0).ToList();
        Series = chart;
        Months = chart.Select(row => new MonthRow(SpendingPanels.MonthName(row.Month), AmountText.Euros(row.BalanceCents))).ToList();
        Accounts = rows;

        var (flows, _, balancesOnly) = session is null ? (null, [], 0) : SpendingPanels.Read(session, _filters);
        _flows = flows;
        HasPayments = flows?.FirstMonth is not null;
        BalancesOnlyNote = SpendingPanels.BalancesOnlyNote(Texts, balancesOnly);
        BuildFlows();
    }

    // The strip numbers, the income and spending months and the spending per category.
    private void BuildFlows()
    {
        var month = SpendingPanels.LastFullMonth(_clock);
        LeftOverLabel = string.Format(Texts.LeftOverIn, SpendingPanels.MonthName(month));
        var flows = _flows;
        DataUpToNote = flows is null ? null : SpendingPanels.PaymentsUpToNote(Texts, flows, month);
        if (flows is null || !HasPayments)
        {
            LeftOverText = "-";
            SavingsRateText = "-";
            FlowBars = [];
            FlowRows = [];
            SpendingTitle = string.Format(Texts.SpendingIn, SpendingPanels.MonthName(month));
            SpendingRows = [];
            return;
        }

        var months = BalanceSeries.MonthsUpTo(month, FlowMonthCount);
        LeftOverText = flows.Known([month]).Count == 0 ? "-" : AmountText.SignedEuros(flows.Income(month) - flows.TotalSpending(month));
        SavingsRateText = flows.SavingsRate(months) is { } rate
            ? $"{(long)Math.Round(rate * 100, MidpointRounding.AwayFromZero)}%"
            : "-";
        // Only the months the payments reach: an empty bar would read as nothing earned or spent.
        var known = flows.Known(months);
        FlowBars = known.Select(shown => new MonthBar(shown, flows.TotalSpending(shown), flows.Income(shown))).ToList();
        FlowRows = known.Reverse()
            .Select(shown => new FlowMonthRow(SpendingPanels.MonthName(shown), AmountText.Euros(flows.Income(shown)), AmountText.Euros(flows.TotalSpending(shown))))
            .ToList();
        BuildSpending(flows, month);
    }

    private void BuildSpending(MonthlyFlows flows, string month)
    {
        var filter = _filters.SelectedCategoryFilter;
        SpendingTitle = $"{string.Format(Texts.SpendingIn, SpendingPanels.MonthName(month))}: {SpendingPanels.TotalText(flows, month, filter)}";
        SpendingRows = SpendingPanels.Rows(flows, month, filter, Texts);
    }

    // A category pick only filters what is already read.
    private void OnCategoryChanged()
    {
        if (IsShown && _flows is { } flows && HasPayments)
        {
            BuildSpending(flows, SpendingPanels.LastFullMonth(_clock));
            Changed(nameof(SpendingTitle));
            Changed(nameof(SpendingRows));
            Changed(nameof(HasNoSpending));
        }
    }

    private void ChangedFlows()
    {
        Changed(nameof(HasPayments));
        Changed(nameof(LeftOverLabel));
        Changed(nameof(LeftOverText));
        Changed(nameof(SavingsRateText));
        Changed(nameof(FlowBars));
        Changed(nameof(FlowRows));
        Changed(nameof(SpendingTitle));
        Changed(nameof(SpendingRows));
        Changed(nameof(HasNoSpending));
        Changed(nameof(BalancesOnlyNote));
        Changed(nameof(HasBalancesOnlyNote));
        Changed(nameof(DataUpToNote));
        Changed(nameof(HasDataUpToNote));
    }

    /// <summary>Re-builds every text after a language switch.</summary>
    public void RefreshTexts()
    {
        Changed(nameof(Texts));
        Changed(nameof(TableButtonText));
        Changed(nameof(FlowTableButtonText));
        Refresh();
    }

    // The month balances of one account, from both sources: its payments and the saved monthly
    // balances. Per month the row with the later date wins, so a re-import at a wider level cannot
    // move a balance back. Also how far its data goes.
    private static (List<MonthBalance> Balances, DateOnly? DataUpTo) BalancesOf(VaultSession session, Account account)
    {
        var rows = session.ListBalanceRows(account.Id);
        var monthly = session.ListMonthlyBalances(account.Id);
        var byMonth = new Dictionary<string, (DateOnly Date, long Cents)>();
        foreach (var row in MonthlyBalanceRows.LastWithBalancePerMonth(rows))
        {
            byMonth[BalanceSeries.MonthOf(row.Date)] = (row.Date, row.BalanceAfterCents!.Value);
        }

        foreach (var balance in monthly)
        {
            if (!byMonth.TryGetValue(balance.Month, out var existing) || balance.BalanceDate > existing.Date)
            {
                byMonth[balance.Month] = (balance.BalanceDate, balance.BalanceCents);
            }
        }

        var balances = byMonth.OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => new MonthBalance(pair.Key, pair.Value.Cents))
            .ToList();
        var dataUpTo = rows.Select(row => (DateOnly?)row.Date)
            .Concat(monthly.Select(balance => (DateOnly?)balance.BalanceDate))
            .Max();
        return (balances, dataUpTo);
    }

    private void Changed(string property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
}
