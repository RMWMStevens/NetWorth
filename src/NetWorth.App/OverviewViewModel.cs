using System.ComponentModel;
using System.Globalization;
using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>
/// The Overview screen: the net worth now and against 12 months ago, the net worth per month as a
/// chart with its table, the accounts and typed values with their balances, what was left over in
/// the last full month, the savings rate, the fixed costs per month, income against spending, that
/// month's spending per category, what to look at (payments that wait for a category, price rises,
/// categories far above usual and accounts whose data stops behind) and the expected balance until
/// the next salary.
/// The filters decide what counts and for how much; the month math is in NetWorth.Lib.
/// </summary>
public sealed class OverviewViewModel : INotifyPropertyChanged
{
    // Income against spending covers this many full months; so does the savings rate.
    private const int FlowMonthCount = 12;

    // The panel of things to look at lists at most this many price rises, and as many categories.
    private const int ListedNotices = 2;

    private readonly Func<VaultSession?> _session;
    private readonly Func<Texts> _texts;
    private readonly FiltersViewModel _filters;
    private readonly TimeProvider _clock;
    private bool _isTableVisible;
    private bool _isFlowTableVisible;
    private bool _isForecastTableVisible;
    private MonthlyFlows? _flows;
    private IReadOnlyList<(FixedCost Cost, CategorizedPayment Latest)> _fixedCosts = [];
    private List<NoticeRow> _accountsStop = [];

    // The bands of the chart, bottom to top: house, savings, current, investments. The month table
    // holds one column per band, so its column count follows this enum.
    private enum NetWorthGroup
    {
        House,
        Savings,
        Current,
        Investments,
    }

    private static readonly int BandColumns = Enum.GetValues<NetWorthGroup>().Length;

    // The band headings before the first read and after an error: one empty cell per band.
    private static IReadOnlyList<string> EmptyBandHeaders() => Enumerable.Range(0, BandColumns).Select(_ => "").ToList();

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

    /// <summary>The stacked bands of the chart: house, savings, current, investments, bottom to top.</summary>
    public IReadOnlyList<NetWorthBand> Bands { get; private set; } = [];

    public IReadOnlyList<OverviewMonthRow> Months { get; private set; } = [];

    /// <summary>The names of the chart's bands as table headings, one cell per band; an absent band is empty.</summary>
    public IReadOnlyList<string> BandHeaders { get; private set; } = EmptyBandHeaders();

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

    public string FixedCostsText { get; private set; } = "-";

    /// <summary>The expected balance until the next salary, or why there is none.</summary>
    public ForecastPanel Forecast { get; private set; } = ForecastPanel.Empty;

    public bool HasForecast => Forecast.Days.Count > 0;

    public bool IsForecastTableVisible
    {
        get => _isForecastTableVisible;
        private set
        {
            _isForecastTableVisible = value;
            Changed(nameof(IsForecastTableVisible));
            Changed(nameof(ForecastTableButtonText));
        }
    }

    public string ForecastTableButtonText => IsForecastTableVisible ? Texts.HideTable : Texts.ShowAsTable;

    /// <summary>Shows or hides the table next to the forecast chart.</summary>
    public void ToggleForecastTable() => IsForecastTableVisible = !IsForecastTableVisible;

    /// <summary>What to look at: payments that wait for a category, price rises in fixed costs, categories far above their average, then accounts whose data stops behind the newest.</summary>
    public IReadOnlyList<NoticeRow> Notices { get; private set; } = [];

    public bool HasNotices => Notices.Count > 0;

    /// <summary>How many more there are than the panel lists, or null when it lists them all.</summary>
    public string? MoreNoticesText { get; private set; }

    public bool HasMoreNotices => MoreNoticesText is not null;

    public string LeftOverLabel { get; private set; } = "";

    public string LeftOverText { get; private set; } = "-";

    /// <summary>What went out to investment platforms in the last full month; hidden without such a payment.</summary>
    public string MovedLabel { get; private set; } = "";

    public string MovedText { get; private set; } = "-";

    public bool HasMoved { get; private set; }

    public string SavingsRateText { get; private set; } = "-";

    /// <summary>Income and spending of the last full months, for the chart and its table.</summary>
    public IReadOnlyList<MonthBar> FlowBars { get; private set; } = [];

    public IReadOnlyList<FlowMonthRow> FlowRows { get; private set; } = [];

    public string SpendingTitle { get; private set; } = "";

    /// <summary>The month of the spending list, as the heading of its amount column.</summary>
    public string MonthHeader { get; private set; } = "";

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

    /// <summary>How many payments of the period wait with a suggested category.</summary>
    public int WaitingCount { get; private set; }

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
            // A damaged data page must not stop the app: the screen shows the error, and Restore on
            // Household stays reachable.
            Error = ErrorText.For(Texts, error);
            HasAccounts = false;
            NetWorthText = "-";
            In12MonthsText = "-";
            Series = [];
            Bands = [];
            BandHeaders = EmptyBandHeaders();
            Months = [];
            Accounts = [];
            _flows = null;
            _fixedCosts = [];
            _accountsStop = [];
            Forecast = ForecastPanel.Empty;
            WaitingCount = 0;
            HasPayments = false;
            BalancesOnlyNote = null;
            HasMoved = false;
            BuildFlows();
        }

        ChangedFlows();
        Changed(nameof(HasAccounts));
        Changed(nameof(HasNoAccounts));
        Changed(nameof(NetWorthText));
        Changed(nameof(In12MonthsText));
        Changed(nameof(Series));
        Changed(nameof(Bands));
        Changed(nameof(BandHeaders));
        Changed(nameof(Months));
        Changed(nameof(Accounts));
        Changed(nameof(Error));
        Changed(nameof(HasError));
        Changed(nameof(WaitingCount));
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
        _accountsStop = [];

        var today = DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);
        var currentMonth = BalanceSeries.MonthOf(today);
        var period = _filters.PeriodMonthsUpTo(currentMonth);
        // Twelve months back always stays in reach, for the comparison of the strip.
        var firstMonth = BalanceSeries.MonthsBefore(currentMonth, Math.Max(period - 1, 12));
        var chartFirst = BalanceSeries.MonthsBefore(currentMonth, period - 1);

        var series = new List<AccountSeries>();
        var rows = new List<OverviewAccountRow>();
        var balancesNow = new List<ForecastAccount>();
        // The accounts and typed values grouped by what they are for, for the bands of the chart.
        var groups = new Dictionary<NetWorthGroup, List<AccountSeries>>();
        var rowData = new List<(string Name, string OwnerName, DateOnly? UpTo, string Balance, bool IsEuro)>();
        var accountDates = new List<(string Name, DateOnly UpTo)>();
        foreach (var account in accounts)
        {
            var share = _filters.ShareOf(account);
            if (share == 0)
            {
                continue;
            }

            var (balances, dataUpTo) = AccountBalances.Of(session!, account);
            var carried = BalanceSeries.CarryForward(balances, firstMonth, currentMonth);
            // Only euros count in the total; another currency would add apples and pears. The
            // account stays in the list, with its own currency on its balance.
            if (account.Currency == "EUR")
            {
                var accountSeries = new AccountSeries(carried, share);
                series.Add(accountSeries);
                AddToGroup(groups, GroupOf(account), accountSeries);
                if (balances.Count > 0 && dataUpTo is { } upTo)
                {
                    var ibanKeys = CategorizationInputs.IbanKeysOf(account).ToList();
                    balancesNow.Add(new ForecastAccount(account.Id, share, balances[^1].BalanceCents, upTo, ibanKeys));
                }

                if (dataUpTo is { } dated)
                {
                    accountDates.Add((account.DisplayName(), dated));
                }
            }

            var balance = carried.Count > 0
                ? AmountText.InCurrency(account.Currency, (long)Math.Round(share * carried[^1].BalanceCents, MidpointRounding.AwayFromZero), withCents: true)
                : "-";
            rowData.Add((account.DisplayName(), account.Owner.NameIn(Texts), dataUpTo, balance, account.Currency == "EUR"));
        }

        // A euro account whose data stops more than StaleDays before the newest euro account shows
        // its date amber, and gets a line to look at. Only euro accounts count, as in the forecast.
        // The forecast also needs payments, so an account that saves only balances can set the pace
        // here while the forecast leaves it out.
        var newest = accountDates.Count == 0 ? (DateOnly?)null : accountDates.Max(dated => dated.UpTo);
        bool Behind(DateOnly? upTo) => upTo is { } date && newest is { } fresh && date < fresh.AddDays(-SalaryForecast.StaleDays);
        foreach (var (name, ownerName, upTo, balance, isEuro) in rowData)
        {
            rows.Add(new OverviewAccountRow(
                name,
                ownerName,
                upTo is { } last ? DisplayText.Date(last, today) : "-",
                balance,
                IsBehind: isEuro && Behind(upTo)));
        }

        _accountsStop = BuildAccountsStop(accountDates.Where(dated => Behind(dated.UpTo)).ToList(), today);

        // Values typed by hand belong to no account, so a picked account leaves them out. A pension
        // is an amount per year and never counts.
        var typed = session is null || _filters.AccountId is not null
            ? []
            : session.ListHandValues().Where(value => HandValues.CountsInNetWorth(value.Kind)).ToList();
        // A house and the mortgage of the same owner share one row.
        var typedRows = typed
            .GroupBy(value => (Kind: value.Kind == HandValueKind.Mortgage ? HandValueKind.House : value.Kind, value.Owner))
            .OrderBy(row => row.Key.Kind).ThenBy(row => row.Key.Owner);
        foreach (var row in typedRows)
        {
            var share = Shares.Of(row.Key.Owner, _filters.Person);
            if (share == 0)
            {
                continue;
            }

            var last = 0L;
            var items = row.GroupBy(value => value.Kind).ToList();
            foreach (var item in items)
            {
                var carried = BalanceSeries.CarryForward(HandValues.PerMonth(item), firstMonth, currentMonth);
                var typedSeries = new AccountSeries(carried, share);
                series.Add(typedSeries);
                AddToGroup(groups, GroupOf(item.Key), typedSeries);
                last += carried[^1].BalanceCents;
            }

            rows.Add(new OverviewAccountRow(
                items.Count > 1 ? Texts.HouseMinusMortgage : HandValueNames.Of(Texts, items[0].Key),
                row.Key.Owner.NameIn(Texts),
                DisplayText.Date(row.Max(value => value.Date), today),
                AmountText.Euros((long)Math.Round(share * last, MidpointRounding.AwayFromZero), withCents: true)));
            HasAccounts = true;
        }

        // One total over the whole reach; the chart and its table take the tail the period asks for.
        var totals = NetWorthSeries.TotalPerMonth(series, firstMonth, currentMonth);
        var now = totals.LastOrDefault(row => row.Month == currentMonth);
        var before = totals.FirstOrDefault(row => row.Month == BalanceSeries.MonthsBefore(currentMonth, 12));
        NetWorthText = now is null ? "-" : AmountText.Euros(now.BalanceCents);
        In12MonthsText = now is null || before is null ? "-" : AmountText.SignedEuros(now.BalanceCents - before.BalanceCents);

        var chart = totals.Where(row => string.CompareOrdinal(row.Month, chartFirst) >= 0).ToList();
        Series = chart;
        Bands = BuildBands(groups, chart, firstMonth, currentMonth);
        BandHeaders = Enumerable.Range(0, BandColumns).Select(index => index < Bands.Count ? Bands[index].Name : "").ToList();
        Months = chart.Select((row, index) => new OverviewMonthRow(
            SpendingPanels.MonthName(row.Month),
            Enumerable.Range(0, BandColumns).Select(band => band < Bands.Count ? AmountText.Euros(Bands[band].Points[index].BalanceCents) : "").ToList(),
            AmountText.Euros(row.BalanceCents))).ToList();
        Accounts = rows;

        var (flows, payments, balancesOnly) = session is null ? (null, [], 0) : SpendingPanels.Read(session, _filters);
        _flows = flows;
        // What went out to investment platforms in the last full month, only when such a payment exists.
        var movedMonth = SpendingPanels.LastFullMonth(_clock);
        var moved = payments.Where(payment => payment.Categorization.Category == Category.Moved).ToList();
        HasMoved = MovedPanels.HasInMonth(moved, movedMonth);
        MovedLabel = string.Format(Texts.MovedIn, SpendingPanels.MonthName(movedMonth));
        MovedText = AmountText.Euros(MovedPanels.OutInMonth(moved, movedMonth));
        WaitingCount = payments.Count(payment => payment.Categorization.Why == CategoryWhy.Suggested
            && string.CompareOrdinal(BalanceSeries.MonthOf(payment.Transaction.BookingDate), chartFirst) >= 0);
        _fixedCosts = FixedCostPanels.Find(payments);
        var noPayee = FixedCostPanels.AccountsWithoutPayee(accounts, _filters);
        Forecast = ForecastPanel.Of(Texts, balancesNow, payments, noPayee, DateOnly.FromDateTime(_clock.GetLocalNow().DateTime));
        HasPayments = flows?.FirstMonth is not null;
        BalancesOnlyNote = SpendingPanels.BalancesOnlyNote(Texts, balancesOnly);
        BuildFlows();
    }

    // What an account is for, as a band of the chart: a Trade Republic account is investments.
    private static NetWorthGroup GroupOf(Account account) =>
        account.Bank == Bank.TradeRepublic ? NetWorthGroup.Investments
        : account.Kind == AccountKind.Savings ? NetWorthGroup.Savings
        : NetWorthGroup.Current;

    // What a value typed by hand is for, as a band of the chart; a mortgage belongs to its house.
    private static NetWorthGroup GroupOf(HandValueKind kind) =>
        kind is HandValueKind.House or HandValueKind.Mortgage ? NetWorthGroup.House
        : kind == HandValueKind.Investments ? NetWorthGroup.Investments
        : NetWorthGroup.Savings;

    private static void AddToGroup(Dictionary<NetWorthGroup, List<AccountSeries>> groups, NetWorthGroup group, AccountSeries series)
    {
        if (!groups.TryGetValue(group, out var list))
        {
            list = [];
            groups[group] = list;
        }

        list.Add(series);
    }

    // The bands of the chart, bottom to top: house, savings, current, investments. A group without
    // accounts or values gives no band. Every band's points sit on the chart's months; a month
    // before the group's first balance counts as zero, the group was not there yet.
    private List<NetWorthBand> BuildBands(Dictionary<NetWorthGroup, List<AccountSeries>> groups, List<MonthBalance> chart, string firstMonth, string currentMonth)
    {
        var bands = new List<NetWorthBand>();
        if (chart.Count == 0)
        {
            return bands;
        }

        foreach (var (group, name, colorKey) in new[]
        {
            (NetWorthGroup.House, Texts.ValueHouse, "Warn"),
            (NetWorthGroup.Savings, Texts.KindSavings, "Good"),
            (NetWorthGroup.Current, Texts.KindCurrent, "Accent"),
            (NetWorthGroup.Investments, Texts.KindInvestments, "Violet"),
        })
        {
            if (!groups.TryGetValue(group, out var groupSeries) || groupSeries.Count == 0)
            {
                continue;
            }

            var byMonth = NetWorthSeries.TotalPerMonth(groupSeries, firstMonth, currentMonth)
                .ToDictionary(row => row.Month, row => row.BalanceCents);
            var points = chart
                .Select(row => new MonthBalance(row.Month, byMonth.TryGetValue(row.Month, out var cents) ? cents : 0))
                .ToList();
            bands.Add(new NetWorthBand(name, AmountText.Euros(points[^1].BalanceCents), colorKey, points));
        }

        return bands;
    }

    // One line to look at per account whose data stops behind the newest. The month to import from
    // is the month of the day after its stop: that day is already missing, and later months are too.
    private List<NoticeRow> BuildAccountsStop(List<(string Name, DateOnly UpTo)> behind, DateOnly today) =>
        behind.Select(dated => new NoticeRow(
            string.Format(Texts.AccountStopsAt, dated.Name, DisplayText.Date(dated.UpTo, today)),
            string.Format(Texts.AccountStopsDetail, dated.UpTo.AddDays(1).ToString("MMMM", CultureInfo.CurrentCulture)))).ToList();

    // The strip numbers, the income and spending months and the spending per category.
    private void BuildFlows()
    {
        var month = SpendingPanels.LastFullMonth(_clock);
        // The heading of the amount column is the month alone; the title above the list has the year.
        MonthHeader = BalanceSeries.DateOf(month).ToString("MMMM", CultureInfo.CurrentCulture);
        LeftOverLabel = string.Format(Texts.LeftOverIn, SpendingPanels.MonthName(month));
        var flows = _flows;
        DataUpToNote = flows is null ? null : SpendingPanels.PaymentsUpToNote(Texts, flows, month, _clock);
        if (flows is null || !HasPayments)
        {
            LeftOverText = "-";
            SavingsRateText = "-";
            FlowBars = [];
            FlowRows = [];
            SpendingTitle = string.Format(Texts.SpendingIn, SpendingPanels.MonthName(month));
            SpendingRows = [];
            FixedCostsText = "-";
            Notices = _accountsStop;
            MoreNoticesText = null;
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
        BuildNotices(flows, month);
    }

    // The fixed costs per month and what to look at. The category filter changes neither.
    private void BuildNotices(MonthlyFlows flows, string month)
    {
        FixedCostsText = AmountText.Euros(_fixedCosts.Sum(found => found.Cost.PerMonthCents));
        var rises = _fixedCosts
            .Where(found => found.Cost.RiseCents is not null)
            .OrderByDescending(found => found.Cost.RiseCents)
            .ToList();
        var spikes = SpendingPanels.Spikes(flows, month);
        // The line of waiting payments takes a category's place, so the overview still fits its screen.
        var listedSpikes = WaitingCount > 0 ? ListedNotices - 1 : ListedNotices;

        Notices =
        [
            .. WaitingCount > 0
                ? [new NoticeRow(string.Format(Texts.WaitingCount, WaitingCount), Texts.WaitingDetail)]
                : Array.Empty<NoticeRow>(),
            .. rises.Take(ListedNotices).Select(found => new NoticeRow(
                string.Format(Texts.WentUp, FixedCostPanels.PayeeOf(found.Latest)),
                string.Format(
                    Texts.WentUpDetail,
                    AmountText.Euros(found.Cost.YearAgoCents!.Value, withCents: true),
                    AmountText.Euros(found.Cost.AmountCents, withCents: true),
                    SpendingPanels.MonthName(BalanceSeries.MonthOf(found.Cost.AmountSince))))),
            .. spikes.Take(listedSpikes).Select(spike => new NoticeRow(
                string.Format(Texts.HigherThanUsual, CategoryNames.Of(Texts, spike.Category)),
                string.Format(Texts.HigherThanUsualDetail, AmountText.Euros(spike.MoreCents), SpendingPanels.MonthName(month)))),
            .. _accountsStop,
        ];

        List<string> more = [];
        if (rises.Count > ListedNotices)
        {
            more.Add(string.Format(Texts.MorePriceRises, rises.Count - ListedNotices));
        }

        if (spikes.Count > listedSpikes)
        {
            more.Add(string.Format(Texts.MoreHigherCategories, spikes.Count - listedSpikes));
        }

        MoreNoticesText = more.Count > 0 ? string.Join('\n', more) : null;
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
        Changed(nameof(MovedLabel));
        Changed(nameof(MovedText));
        Changed(nameof(HasMoved));
        Changed(nameof(SavingsRateText));
        Changed(nameof(FixedCostsText));
        Changed(nameof(Forecast));
        Changed(nameof(HasForecast));
        Changed(nameof(Notices));
        Changed(nameof(HasNotices));
        Changed(nameof(MoreNoticesText));
        Changed(nameof(HasMoreNotices));
        Changed(nameof(FlowBars));
        Changed(nameof(FlowRows));
        Changed(nameof(SpendingTitle));
        Changed(nameof(MonthHeader));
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
        Changed(nameof(ForecastTableButtonText));
        Refresh();
    }

    private void Changed(string property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
}
