using System.ComponentModel;
using System.Globalization;
using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>
/// The Values screen: the values typed by hand (house, mortgage, investments, pension, savings) with
/// a form for a new one, and the balances on 1 January for the tax return.
/// </summary>
public sealed class ValuesViewModel : INotifyPropertyChanged
{
    private const string TypedDateFormat = "d-M-yyyy";

    private readonly Func<VaultSession?> _session;
    private readonly Func<Texts> _texts;
    private readonly FiltersViewModel _filters;
    private readonly TimeProvider _clock;
    private HandValueRow? _selected;
    private int _kindIndex;
    private int _ownerIndex;
    private int _yearIndex;
    private int[] _years = [];
    private string _dateInput;
    private string _valueInput = "";
    // The form's message as a way to say it, so a language switch can say it again.
    private Func<Texts, string>? _message;
    private bool _messageIsError;

    public ValuesViewModel(Func<VaultSession?> session, Func<Texts> texts, FiltersViewModel filters, TimeProvider? clock = null)
    {
        _session = session;
        _texts = texts;
        _filters = filters;
        _clock = clock ?? TimeProvider.System;
        _dateInput = Today.ToString(TypedDateFormat, CultureInfo.InvariantCulture);
        _filters.Changed += () =>
        {
            if (IsShown)
            {
                Refresh();
            }
        };
    }

    /// <summary>Whether the window shows this screen; a hidden screen reads nothing on a filter pick.</summary>
    public bool IsShown { get; set; } = true;

    public event PropertyChangedEventHandler? PropertyChanged;

    public Texts Texts => _texts();

    public string? Error { get; private set; }

    public bool HasError => Error is not null;

    public IReadOnlyList<HandValueRow> Rows { get; private set; } = [];

    public bool HasNoRows => Rows.Count == 0 && !HasError;

    public HandValueRow? Selected
    {
        get => _selected;
        set
        {
            _selected = value;
            Changed(nameof(Selected));
            Changed(nameof(HasSelection));
        }
    }

    public bool HasSelection => Selected is not null;

    public IReadOnlyList<string> KindNames => Enum.GetValues<HandValueKind>().Select(kind => HandValueNames.Of(Texts, kind)).ToList();

    public IReadOnlyList<string> OwnerNames => [Texts.OwnerMe, Texts.OwnerPartner, Texts.OwnerBoth];

    public int KindIndex
    {
        get => _kindIndex;
        set => SetIndex(ref _kindIndex, value, nameof(KindIndex));
    }

    public int OwnerIndex
    {
        get => _ownerIndex;
        set => SetIndex(ref _ownerIndex, value, nameof(OwnerIndex));
    }

    public string DateInput
    {
        get => _dateInput;
        set
        {
            _dateInput = value ?? "";
            Changed(nameof(DateInput));
        }
    }

    public string ValueInput
    {
        get => _valueInput;
        set
        {
            _valueInput = value ?? "";
            Changed(nameof(ValueInput));
        }
    }

    public string? Message => _message?.Invoke(Texts);

    public bool HasMessage => _message is not null;

    /// <summary>Whether the message is an error (class bad); "Saved." stays muted.</summary>
    public bool MessageIsError => _messageIsError;

    // Replaced only when the years change: a new list while the box handles a pick drops the pick.
    public IReadOnlyList<string> YearNames { get; private set; } = [];

    public int YearIndex
    {
        get => _yearIndex;
        set
        {
            // The combo box reports -1 while its list is replaced; keep the value.
            if (value < 0 || value == _yearIndex)
                return;

            _yearIndex = value;
            Refresh();
        }
    }

    public string JanuaryTitle { get; private set; } = "";

    public IReadOnlyList<JanuaryRow> JanuaryRows { get; private set; } = [];

    public string JanuaryTotal { get; private set; } = "-";

    public bool HasUnknownBalance { get; private set; }

    private DateOnly Today => DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);

    /// <summary>Saves the value of the form, when its date and amount can be read.</summary>
    public void Save()
    {
        var session = _session();
        if (session is null)
        {
            return;
        }

        if (!DateOnly.TryParseExact(DateInput.Trim(), TypedDateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            || date > Today || date.Year < 1900)
        {
            Say(texts => texts.BadDate, isError: true);
            return;
        }

        if (!AmountInput.TryParse(ValueInput, out var cents))
        {
            Say(texts => texts.BadAmount, isError: true);
            return;
        }

        try
        {
            session.SetHandValue(new HandValue((HandValueKind)KindIndex, (AccountOwner)OwnerIndex, date, cents));
            ValueInput = "";
            Say(texts => texts.SavedNote);
        }
        catch (Exception error)
        {
            Say(texts => ErrorText.For(texts, error), isError: true);
        }

        Refresh();
    }

    /// <summary>Deletes the newest value of the selected item, so the one before it counts again.</summary>
    public void Remove()
    {
        var session = _session();
        if (session is null || Selected is not { } row)
        {
            return;
        }

        try
        {
            session.DeleteHandValue(row.Stored);
            Say(null);
        }
        catch (Exception error)
        {
            Say(texts => ErrorText.For(texts, error), isError: true);
        }

        Refresh();
    }

    /// <summary>Reads the database and rebuilds both tables for the current filters.</summary>
    public void Refresh()
    {
        Error = null;
        try
        {
            Read();
        }
        catch (Exception error)
        {
            // A damaged data page must not stop the app: the screen shows the error.
            Error = ErrorText.For(Texts, error);
            Rows = [];
            Selected = null;
            JanuaryRows = [];
            JanuaryTotal = "-";
            HasUnknownBalance = false;
        }

        Changed(nameof(Rows));
        Changed(nameof(HasNoRows));
        Changed(nameof(Error));
        Changed(nameof(HasError));
        Changed(nameof(YearIndex));
        Changed(nameof(JanuaryTitle));
        Changed(nameof(JanuaryRows));
        Changed(nameof(JanuaryTotal));
        Changed(nameof(HasUnknownBalance));
    }

    /// <summary>Re-builds every text after a language switch.</summary>
    public void RefreshTexts()
    {
        Changed(nameof(Texts));
        Changed(nameof(KindNames));
        Changed(nameof(OwnerNames));
        // The new name lists clear the combo boxes; push the kept indices back into them.
        Changed(nameof(KindIndex));
        Changed(nameof(OwnerIndex));
        Changed(nameof(Message));
        Refresh();
    }

    private void Read()
    {
        var session = _session();
        var values = session?.ListHandValues() ?? [];
        var previous = Selected?.Stored;
        Rows = HandValues.LatestPerItem(values)
            .Where(value => Shares.Of(value.Owner, _filters.Person) > 0)
            .Select(value => new HandValueRow(
                value,
                HandValueNames.Of(Texts, value.Kind),
                value.Owner.NameIn(Texts),
                DisplayText.Date(value.Date, Today),
                HandValues.CountsInNetWorth(value.Kind) ? Texts.Yes : Texts.No,
                AmountText.Euros(Share(value.Owner, HandValues.SignedCents(value)), withCents: true)))
            .ToList();
        // A new list instance drops the list box's selection; give the same item back to it.
        Changed(nameof(Rows));
        Selected = Rows.FirstOrDefault(row => previous is not null && row.Stored.Kind == previous.Kind && row.Stored.Owner == previous.Owner);
        ReadJanuary(session, values);
    }

    private void ReadJanuary(VaultSession? session, IReadOnlyList<HandValue> values)
    {
        var accounts = (session?.ListAccounts() ?? [])
            .Select(account => (Account: account, Data: AccountBalances.Of(session!, account)))
            .ToList();
        // Typed investments and savings belong to box 3; the own house and its mortgage do not.
        var box3 = values.Where(value => value.Kind is HandValueKind.Investments or HandValueKind.Savings).ToList();

        // The years with something on 1 January: from the year after the oldest balance or value,
        // and the value's own year when it is dated on that day.
        var oldest = accounts.Where(account => account.Data.Balances.Count > 0)
            .Select(account => BalanceSeries.DateOf(account.Data.Balances[0].Month).Year + 1)
            .Concat(box3.Select(value => value.Date is { Month: 1, Day: 1 } ? value.Date.Year : value.Date.Year + 1))
            .DefaultIfEmpty(Today.Year)
            .Min();
        var picked = _yearIndex >= 0 && _yearIndex < _years.Length ? _years[_yearIndex] : Today.Year;
        var first = Math.Min(oldest, Today.Year);
        var years = Enumerable.Range(first, Today.Year - first + 1).Reverse().ToArray();
        var changed = !years.SequenceEqual(_years);
        _years = years;
        _yearIndex = Math.Max(0, Array.IndexOf(_years, picked));
        if (changed)
        {
            YearNames = _years.Select(item => item.ToString(CultureInfo.InvariantCulture)).ToList();
            Changed(nameof(YearNames));
        }

        var year = _years[_yearIndex];
        var day = new DateOnly(year, 1, 1);
        var december = BalanceSeries.MonthOf(day.AddDays(-1));
        JanuaryTitle = string.Format(Texts.BalancesOnJanuary, year);

        var rows = new List<JanuaryRow>();
        var total = 0.0;
        var any = false;
        var unknown = false;
        foreach (var (account, (balances, dataUpTo)) in accounts)
        {
            var share = _filters.ShareOf(account);
            if (share == 0)
            {
                continue;
            }

            var balance = balances.LastOrDefault(month => string.CompareOrdinal(month.Month, december) <= 0);
            var stale = balance is not null && dataUpTo < day.AddDays(-1) ? DisplayText.Date(dataUpTo!.Value, Today) : null;
            rows.Add(new JanuaryRow(
                account.DisplayName(),
                account.Owner.NameIn(Texts),
                stale ?? "",
                balance is null ? "-" : AmountText.InCurrency(account.Currency, (long)Math.Round(share * balance.BalanceCents, MidpointRounding.AwayFromZero), withCents: true)));
            unknown |= balance is null;
            if (balance is not null && account.Currency == "EUR")
            {
                total += share * balance.BalanceCents;
                any = true;
            }
        }

        // Typed values are no account, so a picked account leaves them out.
        if (_filters.AccountId is null)
        {
            foreach (var value in HandValues.LatestPerItem(box3, day))
            {
                var share = Shares.Of(value.Owner, _filters.Person);
                if (share == 0)
                {
                    continue;
                }

                rows.Add(new JanuaryRow(
                    HandValueNames.Of(Texts, value.Kind),
                    value.Owner.NameIn(Texts),
                    value.Date < day.AddDays(-1) ? DisplayText.Date(value.Date, Today) : "",
                    AmountText.Euros(Share(value.Owner, value.Cents), withCents: true)));
                total += share * value.Cents;
                any = true;
            }
        }

        JanuaryRows = rows;
        JanuaryTotal = any ? AmountText.Euros((long)Math.Round(total, MidpointRounding.AwayFromZero), withCents: true) : "-";
        HasUnknownBalance = unknown;
    }

    private long Share(AccountOwner owner, long cents) =>
        (long)Math.Round(Shares.Of(owner, _filters.Person) * cents, MidpointRounding.AwayFromZero);

    private void Say(Func<Texts, string>? message, bool isError = false)
    {
        _message = message;
        _messageIsError = isError;
        Changed(nameof(Message));
        Changed(nameof(HasMessage));
        Changed(nameof(MessageIsError));
    }

    private void SetIndex(ref int field, int value, string property)
    {
        // The combo box reports -1 while its list is replaced (a language switch); keep the value.
        if (value < 0)
            return;

        field = value;
        Changed(property);
    }

    private void Changed(string property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
}
