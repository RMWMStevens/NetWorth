using System.ComponentModel;
using System.Globalization;
using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>
/// The Fixed costs screen: the costs the app finds coming back, their share of the income and what
/// is still expected this month. The person, account and category filters count; the period does
/// not, a fixed cost is read from all payments.
/// </summary>
public sealed class FixedCostsViewModel : INotifyPropertyChanged
{
    private const int IncomeMonths = 12;

    private readonly Func<VaultSession?> _session;
    private readonly Func<Texts> _texts;
    private readonly FiltersViewModel _filters;
    private readonly TimeProvider _clock;
    private IReadOnlyList<(FixedCost Cost, CategorizedPayment Latest)> _found = [];
    private MonthlyFlows? _flows;

    public FixedCostsViewModel(Func<VaultSession?> session, Func<Texts> texts, FiltersViewModel filters, TimeProvider? clock = null)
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

    public string? DataUpToNote { get; private set; }

    public bool HasDataUpToNote => DataUpToNote is not null;

    public string? NoPayeeNote { get; private set; }

    public bool HasNoPayeeNote => NoPayeeNote is not null;

    /// <summary>Whether a note stands under the title, so the short line under it shows.</summary>
    public bool HasNote => HasDataUpToNote || HasNoPayeeNote;

    public string TotalText { get; private set; } = "-";

    public IReadOnlyList<FixedCostRow> Rows { get; private set; } = [];

    public bool HasRows => Rows.Count > 0;

    public bool HasNoRows => !HasRows;

    public string ShareText { get; private set; } = "-";

    public IReadOnlyList<UpcomingCostRow> Upcoming { get; private set; } = [];

    public bool HasUpcoming => Upcoming.Count > 0;

    public bool HasNoUpcoming => !HasUpcoming;

    /// <summary>Reads the database and rebuilds every number and row for the current filters.</summary>
    public void Refresh()
    {
        Error = null;
        _found = [];
        _flows = null;
        NoPayeeNote = null;
        try
        {
            if (_session() is { } session)
            {
                var (flows, payments, _) = SpendingPanels.Read(session, _filters);
                _flows = flows;
                _found = FixedCostPanels.Find(payments);
                var noPayee = FixedCostPanels.AccountsWithoutPayee(session.ListAccounts(), _filters);
                NoPayeeNote = noPayee > 0 ? string.Format(Texts.NoPayeeNote, noPayee) : null;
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
        Changed(nameof(NoPayeeNote));
        Changed(nameof(HasNoPayeeNote));
        Changed(nameof(HasNote));
        Build();
    }

    /// <summary>Re-builds every text after a language switch.</summary>
    public void RefreshTexts()
    {
        Changed(nameof(Texts));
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
            Build();
        }
    }

    private void Build()
    {
        var filter = _filters.SelectedCategoryFilter;
        var shown = _found.Where(found => filter.Matches(found.Latest.Categorization.Category)).ToList();
        var perMonth = shown.Sum(found => found.Cost.PerMonthCents);
        var month = SpendingPanels.LastFullMonth(_clock);
        var today = DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);

        DataUpToNote = _flows is null ? null : SpendingPanels.PaymentsUpToNote(Texts, _flows, month, _clock);
        TotalText = HasPayments ? string.Format(Texts.CategoryPerMonth, AmountText.Euros(perMonth, withCents: true)) : "-";
        Rows = shown.Select(found => RowOf(found.Cost, found.Latest, today)).ToList();
        ShareText = ShareOfIncome(perMonth, month);
        Upcoming = shown
            .Select(found => (found.Cost, found.Latest, Next: found.Cost.NextDateFrom(today)))
            .Where(found => found.Next.Year == today.Year && found.Next.Month == today.Month)
            .OrderBy(found => found.Next)
            .Select(found => new UpcomingCostRow(
                found.Next.Day.ToString(CultureInfo.InvariantCulture),
                FixedCostPanels.PayeeOf(found.Latest),
                AmountText.Euros(-found.Cost.AmountCents, withCents: true)))
            .ToList();

        Changed(nameof(DataUpToNote));
        Changed(nameof(HasDataUpToNote));
        Changed(nameof(HasNote));
        Changed(nameof(TotalText));
        Changed(nameof(Rows));
        Changed(nameof(HasRows));
        Changed(nameof(HasNoRows));
        Changed(nameof(ShareText));
        Changed(nameof(Upcoming));
        Changed(nameof(HasUpcoming));
        Changed(nameof(HasNoUpcoming));
    }

    // Held against the average income of the last full months the payments reach.
    private string ShareOfIncome(long perMonth, string month)
    {
        var months = _flows?.Known(BalanceSeries.MonthsUpTo(month, IncomeMonths)) ?? [];
        var income = months.Sum(shown => _flows!.Income(shown));
        return income > 0
            ? string.Format(
                Texts.ShareOfIncomeText,
                $"{(long)Math.Round(perMonth * 100.0 * months.Count / income, MidpointRounding.AwayFromZero)}%")
            : "-";
    }

    private FixedCostRow RowOf(FixedCost cost, CategorizedPayment latest, DateOnly today)
    {
        var next = DisplayText.Date(cost.NextDateFrom(today), today);
        var day = cost.Interval switch
        {
            FixedCostInterval.Monthly => cost.LastDate.Day.ToString(CultureInfo.InvariantCulture),
            FixedCostInterval.FourWeekly => string.Format(Texts.EveryFourWeeks, next),
            FixedCostInterval.Quarterly => string.Format(Texts.EveryQuarter, next),
            FixedCostInterval.HalfYearly => string.Format(Texts.EveryHalfYear, next),
            _ => string.Format(Texts.EveryYear, next),
        };
        var difference = cost.AmountCents - cost.YearAgoCents;
        var change = difference switch
        {
            null => "-",
            > 0 => string.Format(Texts.MoreThanUsual, AmountText.Euros(difference.Value, withCents: true)),
            < 0 => string.Format(Texts.LessThanUsual, AmountText.Euros(-difference.Value, withCents: true)),
            _ => Texts.SameAsAYearAgo,
        };
        return new FixedCostRow(
            FixedCostPanels.PayeeOf(latest),
            SpendingPanels.NameOf(Texts, latest.Categorization.Category),
            latest.Account.DisplayName(),
            day,
            change,
            difference > 0,
            difference < 0,
            AmountText.Euros(cost.PerMonthCents, withCents: true),
            AmountText.Euros(cost.PerYearCents));
    }

    private void Changed(string property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
}
