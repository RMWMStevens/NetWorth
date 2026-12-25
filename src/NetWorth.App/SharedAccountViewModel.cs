using System.ComponentModel;
using System.Globalization;
using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>
/// The Shared account screen: who paid into the joint accounts, what they paid for, and each
/// person's fair share, half each and by income side by side. It counts the full months of the
/// period filter; the account filter picks one joint account and the category filter narrows the
/// costs. The person filter changes nothing, the two are compared.
/// </summary>
public sealed class SharedAccountViewModel : INotifyPropertyChanged
{
    private readonly Func<VaultSession?> _session;
    private readonly Func<Texts> _texts;
    private readonly FiltersViewModel _filters;
    private readonly TimeProvider _clock;
    private SharedSplit? _split;

    public SharedAccountViewModel(Func<VaultSession?> session, Func<Texts> texts, FiltersViewModel filters, TimeProvider? clock = null)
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

    public bool HasSplit => _split is not null;

    /// <summary>Why there is nothing to split: no joint account, another account picked, or no payments.</summary>
    public string? EmptyText { get; private set; }

    public bool HasEmptyText => EmptyText is not null;

    public string? Error { get; private set; }

    public bool HasError => Error is not null;

    /// <summary>What makes the numbers incomplete, one line each.</summary>
    public IReadOnlyList<string> Notes { get; private set; } = [];

    public string Title { get; private set; } = "";

    public string CostsText { get; private set; } = "";

    public bool HasBar { get; private set; }

    public double MinePart { get; private set; }

    public string MineBarLabel { get; private set; } = "";

    public string PartnerBarLabel { get; private set; } = "";

    public string BarName => $"{Texts.WhoPaidIn}: {MineBarLabel}, {PartnerBarLabel}";

    public IReadOnlyList<SharedRow> Rows { get; private set; } = [];

    public string FromOthersText { get; private set; } = "";

    public bool HasFromOthers => FromOthersText.Length > 0;

    public IReadOnlyList<SharedCostRow> Costs { get; private set; } = [];

    public bool HasNoCosts => Costs.Count == 0;

    /// <summary>Reads the database and rebuilds every number and row for the current filters.</summary>
    public void Refresh()
    {
        Error = null;
        _split = null;
        EmptyText = null;
        Notes = [];
        Rows = [];
        HasBar = false;
        FromOthersText = "";
        try
        {
            if (_session() is { } session)
            {
                Read(session);
            }
        }
        catch (Exception error)
        {
            // A damaged data page must not stop the app: the screen shows the error and the Data
            // menu with Restore stays reachable.
            _split = null;
            Error = ErrorText.For(Texts, error);
        }

        BuildCosts();
        // Every property can have changed, so say so once.
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
    }

    /// <summary>Re-builds every text after a language switch.</summary>
    public void RefreshTexts() => Refresh();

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
            BuildCosts();
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
        }
    }

    private void Read(VaultSession session)
    {
        var accounts = session.ListAccounts().Where(account => account.Currency == "EUR").ToList();
        var joint = accounts.Where(account => account.Owner == AccountOwner.Both).ToList();
        if (joint.Count == 0)
        {
            EmptyText = Texts.NoJointAccount;
            return;
        }

        if (_filters.AccountId is { } picked)
        {
            joint = joint.Where(account => account.Id == picked).ToList();
            if (joint.Count == 0)
            {
                EmptyText = Texts.NotAJointAccount;
                return;
            }
        }

        var month = SpendingPanels.LastFullMonth(_clock);
        var months = BalanceSeries.MonthsUpTo(month, _filters.PeriodMonths);
        var shown = months.ToHashSet(StringComparer.Ordinal);
        var jointIds = joint.Select(account => account.Id).ToHashSet();
        var payments = CategorizedPayments.Of(session, account => account.Currency == "EUR" ? 1.0 : 0.0).ToList();
        var onJoint = payments
            .Where(payment => jointIds.Contains(payment.Account.Id) && shown.Contains(BalanceSeries.MonthOf(payment.Transaction.BookingDate)))
            .ToList();

        var notes = new List<string>();
        var balancesOnly = accounts.Count(account => account.Level == AccountLevel.BalancesOnly);
        if (SpendingPanels.BalancesOnlyNote(Texts, balancesOnly) is { } note)
        {
            notes.Add(note);
        }

        var noPayee = joint.Count(account => account.Level == AccountLevel.AmountsAndCategories);
        if (noPayee > 0)
        {
            notes.Add(string.Format(Texts.JointWithoutPayee, noPayee));
        }

        Notes = notes;
        if (onJoint.Count == 0)
        {
            EmptyText = Texts.NoTransactions;
            return;
        }

        var owners = OwnersByIban(session);
        var unsaid = new HashSet<string>(StringComparer.Ordinal);
        var split = new SharedSplit(onJoint.Select(payment =>
        {
            AccountOwner? payer = null;
            if (payment.Fields.CounterpartyIban is { } iban && owners.TryGetValue(Ibans.KeyOf(iban), out var owner))
            {
                payer = owner;
                if (owner is null)
                {
                    unsaid.Add(Ibans.KeyOf(iban));
                }
            }

            return new JointPayment(payer, payment.Categorization.Category, payment.AmountCents);
        }));
        _split = split;
        if (unsaid.Count > 0)
        {
            notes.Add(string.Format(Texts.OwnerNotSaid, unsaid.Count));
        }

        var onJointFlows = SpendingPanels.FlowsOf(payments.Where(payment => jointIds.Contains(payment.Account.Id)));
        var mine = SpendingPanels.FlowsOf(payments.Where(payment => payment.Account.Owner == AccountOwner.Me));
        var partner = SpendingPanels.FlowsOf(payments.Where(payment => payment.Account.Owner == AccountOwner.Partner));
        // The one whose payments stop first is the one that leaves the numbers short.
        var stopsFirst = new[] { onJointFlows, mine, partner }.Where(flows => flows.LastDate is not null).MinBy(flows => flows.LastDate);
        if (stopsFirst is not null && SpendingPanels.PaymentsUpToNote(Texts, stopsFirst, month) is { } upTo)
        {
            notes.Add(upTo);
        }

        Title = string.Format(Texts.JointTitle, _filters.PeriodMonths);
        CostsText = string.Format(Texts.CostsTotal, AmountText.Euros(split.CostCents));
        // Without any account that saves the payee nobody is known to have paid in: a 0 would be wrong.
        SplitParts? paid = joint.Any(account => account.Level == AccountLevel.Everything) ? split.PaidIn : null;
        if (paid is { } known)
        {
            FromOthersText = split.FromOthersCents == 0 ? "" : string.Format(Texts.FromOthers, AmountText.Euros(split.FromOthersCents));
            BuildBar(known);
        }

        Rows = RowsOf(split, paid, months, mine, partner, notes);
    }

    // Whose each of the household's IBANs is. An account with a bank file says so itself and comes
    // after the typed list, so it wins.
    private static Dictionary<string, AccountOwner?> OwnersByIban(VaultSession session)
    {
        var owners = session.ListOwnIbans().ToDictionary(own => own.Iban, own => own.Owner, StringComparer.Ordinal);
        foreach (var account in session.ListAccounts())
        {
            foreach (var key in CategorizationInputs.IbanKeysOf(account))
            {
                owners[key] = account.Owner;
            }
        }

        return owners;
    }

    // Money that went back to a person can make their part negative; the bar then gives them none.
    private void BuildBar(SplitParts paid)
    {
        var (mine, partner) = (Math.Max(0, paid.Mine), Math.Max(0, paid.Partner));
        HasBar = mine + partner > 0;
        if (!HasBar)
        {
            return;
        }

        MinePart = SharedSplit.ShareOf(mine, partner);
        var (minePercent, partnerPercent) = PercentsOf(MinePart);
        MineBarLabel = $"{Texts.OwnerMe} {minePercent}";
        PartnerBarLabel = $"{Texts.OwnerPartner} {partnerPercent}";
    }

    private IReadOnlyList<SharedRow> RowsOf(SharedSplit split, SplitParts? paid, IReadOnlyList<string> months, MonthlyFlows mine, MonthlyFlows partner, List<string> notes)
    {
        var rows = new List<SharedRow>
        {
            paid is { } known
                ? new(Texts.PaidIn, AmountText.Euros(known.Mine), AmountText.Euros(known.Partner))
                : new(Texts.PaidIn, "-", "-"),
        };
        AddSplit(rows, Texts.HalfEach, PercentsOf(0.5), split.Half(), paid);

        var (knownMine, knownPartner) = (mine.Known(months), partner.Known(months));
        var both = knownMine.Intersect(knownPartner, StringComparer.Ordinal).ToList();
        var (myIncome, partnerIncome) = (both.Sum(mine.Income), both.Sum(partner.Income));
        var byIncome = split.ByIncome(myIncome, partnerIncome);
        AddSplit(rows, Texts.ByIncome, byIncome is null ? ("-", "-") : PercentsOf(SharedSplit.ShareOf(myIncome, partnerIncome)), byIncome, paid);

        if (byIncome is null)
        {
            notes.Add(knownMine.Count == 0 ? string.Format(Texts.NoPaymentsForIncome, Texts.OwnerMe)
                : knownPartner.Count == 0 ? string.Format(Texts.NoPaymentsForIncome, Texts.OwnerPartner)
                : both.Count == 0 ? Texts.NoSharedMonthForIncome
                : string.Format(Texts.NoIncomeForIncome, myIncome <= 0 ? Texts.OwnerMe : Texts.OwnerPartner));
        }
        else if (both.Count < months.Count)
        {
            notes.Add(string.Format(Texts.IncomeMonths, SpendingPanels.MonthName(both[0]), SpendingPanels.MonthName(both[^1])));
        }

        return rows;
    }

    private void AddSplit(List<SharedRow> rows, string name, (string Mine, string Partner) percents, SplitParts? fair, SplitParts? paid)
    {
        rows.Add(new SharedRow(name, percents.Mine, percents.Partner, IsHeading: true));
        rows.Add(fair is { } share
            ? new SharedRow(Texts.FairShare, AmountText.Euros(share.Mine), AmountText.Euros(share.Partner))
            : new SharedRow(Texts.FairShare, "-", "-"));
        rows.Add(fair is { } due && paid is { } done
            ? new SharedRow(Texts.PaidAbove, AmountText.SignedEuros(done.Mine - due.Mine), AmountText.SignedEuros(done.Partner - due.Partner))
            : new SharedRow(Texts.PaidAbove, "-", "-"));
    }

    // Rounded once, so the two always add up to 100.
    private static (string Mine, string Partner) PercentsOf(double mine)
    {
        var percent = (int)Math.Round(mine * 100, MidpointRounding.AwayFromZero);
        return (string.Create(CultureInfo.InvariantCulture, $"{percent}%"), string.Create(CultureInfo.InvariantCulture, $"{100 - percent}%"));
    }

    private void BuildCosts()
    {
        var filter = _filters.SelectedCategoryFilter;
        Costs = _split is not { } split
            ? []
            : split.Costs
                .Where(cost => filter.Matches(cost.Category))
                .Select(cost => new SharedCostRow(
                    SpendingPanels.NameOf(Texts, cost.Category),
                    split.CostCents > 0 ? Math.Clamp(cost.Cents / (double)split.CostCents, 0, 1) : 0,
                    AmountText.Euros(cost.Cents)))
                .ToList();
    }
}
