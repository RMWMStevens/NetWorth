using System.ComponentModel;
using System.Globalization;
using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>
/// The Overview screen: the net worth now and against 12 months ago, the net worth per month as a
/// chart with its table, and the accounts with their balances. The filters decide which accounts
/// count and for how much; the month math is in NetWorth.Lib.
/// </summary>
public sealed class OverviewViewModel : INotifyPropertyChanged
{
    private readonly Func<VaultSession?> _session;
    private readonly Func<Texts> _texts;
    private readonly FiltersViewModel _filters;
    private readonly TimeProvider _clock;
    private bool _isTableVisible;

    public OverviewViewModel(Func<VaultSession?> session, Func<Texts> texts, FiltersViewModel filters, TimeProvider? clock = null)
    {
        _session = session;
        _texts = texts;
        _filters = filters;
        _clock = clock ?? TimeProvider.System;
        _filters.PropertyChanged += (_, _) => Refresh();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public Texts Texts => _texts();

    public bool HasAccounts { get; private set; }

    public bool HasNoAccounts => !HasAccounts;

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

    /// <summary>Reads the database and rebuilds every number and row for the current filters.</summary>
    public void Refresh()
    {
        var session = _session();
        var accounts = session?.ListAccounts() ?? [];
        HasAccounts = accounts.Count > 0;

        var currentMonth = BalanceSeries.MonthOf(DateOnly.FromDateTime(_clock.GetLocalNow().DateTime));
        var period = _filters.PeriodMonths;
        // Twelve months back always stays in reach, for the comparison of the strip.
        var firstMonth = BalanceSeries.MonthsBefore(currentMonth, Math.Max(period, 12) - 1);
        var chartFirst = BalanceSeries.MonthsBefore(currentMonth, period - 1);
        var picked = _filters.AccountId;

        var series = new List<AccountSeries>();
        var rows = new List<OverviewAccountRow>();
        foreach (var account in accounts)
        {
            var share = Shares.Of(account.Owner, _filters.Person);
            if (share == 0 || (picked is { } id && account.Id != id))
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
                OwnerNames.Of(account.Owner, Texts),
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
        Months = chart.Select(row => new MonthRow(MonthLabel(row.Month), AmountText.Euros(row.BalanceCents))).ToList();
        Accounts = rows;

        Changed(nameof(HasAccounts));
        Changed(nameof(HasNoAccounts));
        Changed(nameof(NetWorthText));
        Changed(nameof(In12MonthsText));
        Changed(nameof(Series));
        Changed(nameof(Months));
        Changed(nameof(Accounts));
    }

    /// <summary>Re-builds every text after a language switch.</summary>
    public void RefreshTexts()
    {
        Changed(nameof(Texts));
        Changed(nameof(TableButtonText));
        Refresh();
    }

    // The month balances of one account: from its payments, or from the saved monthly balances when
    // its level saves no payments. Also how far its data goes.
    private static (List<MonthBalance> Balances, DateOnly? DataUpTo) BalancesOf(VaultSession session, Account account)
    {
        if (account.Level == AccountLevel.BalancesOnly)
        {
            var monthly = session.ListMonthlyBalances(account.Id);
            return (monthly.Select(balance => new MonthBalance(balance.Month, balance.BalanceCents)).ToList(),
                monthly.MaxBy(balance => balance.BalanceDate)?.BalanceDate);
        }

        var rows = session.ListBalanceRows(account.Id);
        var balances = MonthlyBalanceRows.LastWithBalancePerMonth(rows)
            .Select(row => new MonthBalance(BalanceSeries.MonthOf(row.Date), row.BalanceAfterCents!.Value))
            .OrderBy(balance => balance.Month, StringComparer.Ordinal)
            .ToList();
        return (balances, rows.MaxBy(row => row.Date)?.Date);
    }

    private static string MonthLabel(string month) =>
        BalanceSeries.DateOf(month).ToString("MMMM yyyy", CultureInfo.CurrentCulture);

    private void Changed(string property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
}
