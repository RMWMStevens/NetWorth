using System.ComponentModel;
using System.Globalization;
using Avalonia;
using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>
/// The filters above the screens: person, account, period and category. One instance is shared by
/// the screens that use filters, so a choice stays when the screen changes. The account list
/// follows the person: the other person's own accounts are not offered, and a joint account is
/// offered for its half.
/// </summary>
public sealed class FiltersViewModel : INotifyPropertyChanged
{
    // The periods under "All", in months; "All" itself is 0.
    private static readonly int[] Steps = [60, 36, 24, 12, 6];
    private const int All = 0;

    private readonly Func<VaultSession?> _session;
    private readonly Func<Texts> _texts;
    private readonly TimeProvider _clock;
    private int _personIndex;
    private int _accountIndex;
    private int _categoryIndex;
    private long[] _accountIds = [];
    private int _period = All;
    // The session the saved period was read from: a restore brings another one.
    private VaultSession? _periodReadFrom;
    private int[] _offered = [All];
    private Dictionary<long, (AccountOwner Owner, DateOnly? From)> _firstDates = [];
    private List<(AccountOwner Owner, DateOnly Date)> _typedDates = [];
    private DateOnly? _allStart;

    public FiltersViewModel(Func<VaultSession?> session, Func<Texts> texts, TimeProvider? clock = null)
    {
        _session = session;
        _texts = texts;
        _clock = clock ?? TimeProvider.System;
        AccountNames = [texts().AllAccounts];
        CategoryItems = BuildCategoryItems(texts());
        PeriodItems = [new PeriodItem(texts().PeriodAll, null)];
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>
    /// Raised once per real change of the person, account or period pick: the picks that change what
    /// is read from the database. <see cref="Refresh"/> and <see cref="RefreshTexts"/> never raise
    /// it: the window refreshes the screens itself after those, so a screen reads the database once
    /// per change, not once per property.
    /// </summary>
    public event Action? Changed;

    /// <summary>Raised once per real change of the category pick, which only filters rows already read.</summary>
    public event Action? CategoryChanged;

    public Texts Texts => _texts();

    public IReadOnlyList<string> PersonNames => [Texts.Household, Texts.OwnerMe, Texts.OwnerPartner];

    public int PersonIndex
    {
        get => _personIndex;
        set
        {
            // The combo box reports -1 while its list is replaced (a language switch); keep the value.
            if (value < 0 || value == _personIndex)
                return;

            _personIndex = value;
            _accountIndex = 0;
            Notify(nameof(PersonIndex));
            Notify(nameof(Person));
            NotifyJointNote();
            Refresh();
            Changed?.Invoke();
        }
    }

    /// <summary>The picked person; the index and the enum run in the same order.</summary>
    public PersonFilter Person => (PersonFilter)_personIndex;

    public IReadOnlyList<string> AccountNames { get; private set; }

    public int AccountIndex
    {
        get => _accountIndex;
        set
        {
            if (value < 0 || value == _accountIndex)
                return;

            _accountIndex = value;
            Notify(nameof(AccountIndex));
            Notify(nameof(AccountId));
            BuildPeriods();
            Changed?.Invoke();
        }
    }

    /// <summary>The picked account, or null for all accounts.</summary>
    public long? AccountId => _accountIndex > 0 && _accountIndex <= _accountIds.Length ? _accountIds[_accountIndex - 1] : null;

    /// <summary>The part of an account the person and account filters count: 0 when they leave it out.</summary>
    public double ShareOf(Account account) =>
        AccountId is { } id && account.Id != id ? 0 : Shares.Of(account.Owner, Person);

    /// <summary>"All", then the shorter periods that are shorter than all there is.</summary>
    public IReadOnlyList<PeriodItem> PeriodItems { get; private set; }

    public int PeriodIndex
    {
        get => Array.IndexOf(_offered, _period);
        set
        {
            if (value < 0 || value >= _offered.Length || _offered[value] == _period)
                return;

            _period = _offered[value];
            Notify(nameof(PeriodIndex));
            SavePeriod();
            Changed?.Invoke();
        }
    }

    /// <summary>How many months the picked period holds when it ends with the given month.</summary>
    public int PeriodMonthsUpTo(string lastMonth)
    {
        if (_period != All)
            return _period;

        if (_allStart is not { } start)
            return 1;

        var last = BalanceSeries.DateOf(lastMonth);
        return Math.Max(1, ((last.Year - start.Year) * 12) + last.Month - start.Month + 1);
    }

    /// <summary>The category filter lines: the groups with their categories, then income, own transfer and Moved.</summary>
    public IReadOnlyList<CategoryFilterItem> CategoryItems { get; private set; }

    public int CategoryIndex
    {
        get => _categoryIndex;
        set
        {
            if (value < 0 || value == _categoryIndex)
                return;

            _categoryIndex = value;
            Notify(nameof(CategoryIndex));
            Notify(nameof(SelectedCategoryFilter));
            CategoryChanged?.Invoke();
        }
    }

    /// <summary>The picked category filter; index 0 is all categories.</summary>
    public CategoryFilter SelectedCategoryFilter =>
        _categoryIndex >= 0 && _categoryIndex < CategoryItems.Count ? CategoryItems[_categoryIndex].Filter : CategoryFilter.All;

    /// <summary>Set on a screen that does not count joint accounts for half, so the note is left out there.</summary>
    public bool HidesJointNote
    {
        get;
        set
        {
            field = value;
            NotifyJointNote();
        }
    }

    public bool HasJointNote => Person != PersonFilter.Household && !HidesJointNote;

    // The note sits in the Person label: a line of its own would make the bar higher.
    public string PersonLabel => HasJointNote ? Texts.PersonJointHalf : Texts.Person;

    public string PersonHelp => HasJointNote ? Texts.JointCountsHalf : "";

    private void NotifyJointNote()
    {
        Notify(nameof(HasJointNote));
        Notify(nameof(PersonLabel));
        Notify(nameof(PersonHelp));
    }

    public string? Error { get; private set; }

    public bool HasError => Error is not null;

    /// <summary>Reads the accounts from the database, keeping the account pick when it still exists.</summary>
    public void Refresh()
    {
        Error = null;
        try
        {
            var session = _session();
            var accounts = session?.ListAccounts() ?? [];
            if (session != _periodReadFrom)
            {
                _period = session?.FindMetaValue(SettingKeys.Period) is { } saved
                    && int.TryParse(saved.Value, CultureInfo.InvariantCulture, out var months)
                    && Steps.Contains(months) ? months : All;
                _periodReadFrom = session;
            }

            _firstDates = accounts.ToDictionary(account => account.Id, account => (account.Owner, session!.FindDates(account.Id).From));
            _typedDates = (session?.ListHandValues() ?? [])
                .Where(value => HandValues.CountsInNetWorth(value.Kind))
                .Select(value => (value.Owner, value.Date))
                .ToList();
            var visible = accounts.Where(account => Shares.Of(account.Owner, Person) > 0).ToList();
            var previousId = AccountId;
            _accountIds = visible.Select(account => account.Id).ToArray();
            AccountNames = [Texts.AllAccounts, .. visible.Select(account => account.DisplayName())];
            _accountIndex = previousId is { } id && _accountIds.Contains(id) ? Array.IndexOf(_accountIds, id) + 1 : 0;
        }
        catch (Exception error)
        {
            // A damaged data page must not stop the app: the bar shows the error, and Restore on
            // Household stays reachable.
            Error = ErrorText.For(Texts, error);
            _accountIds = [];
            AccountNames = [Texts.AllAccounts];
            _accountIndex = 0;
            _firstDates = [];
            _typedDates = [];
        }

        Notify(nameof(AccountNames));
        Notify(nameof(AccountIndex));
        Notify(nameof(AccountId));
        Notify(nameof(Error));
        Notify(nameof(HasError));
        BuildPeriods();
    }

    // The list follows the person and the account picked. A picked period that the list does not
    // offer becomes "All"; the saved one stays.
    private void BuildPeriods()
    {
        _allStart = AccountId is { } id
            ? _firstDates.GetValueOrDefault(id).From
            : PeriodStart.Of(_firstDates.Values, _typedDates, Person);
        var today = DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);
        var all = _allStart is { } start
            ? ((today.Year - start.Year) * 12) + today.Month - start.Month + 1
            : 0;
        _offered = [All, .. Steps.Where(step => step < all)];
        if (!_offered.Contains(_period))
            _period = All;

        var since = _allStart is { } from ? string.Format(Texts.PeriodSince, DisplayText.Date(from, today)) : null;
        PeriodItems = _offered.Select(step => step == All ? new PeriodItem(Texts.PeriodAll, since)
            : new PeriodItem(step >= 36 ? string.Format(Texts.LastYears, step / 12) : string.Format(Texts.LastMonths, step), null)).ToList();
        Notify(nameof(PeriodItems));
        Notify(nameof(PeriodIndex));
    }

    private void SavePeriod()
    {
        try
        {
            _session()?.SetMetaValue(SettingKeys.Period, _period.ToString(CultureInfo.InvariantCulture));
        }
        catch (Exception error)
        {
            Error = ErrorText.For(Texts, error);
            Notify(nameof(Error));
            Notify(nameof(HasError));
        }
    }

    /// <summary>Re-builds every text after a language switch.</summary>
    public void RefreshTexts()
    {
        Notify(nameof(Texts));
        Notify(nameof(PersonNames));
        NotifyJointNote();
        CategoryItems = BuildCategoryItems(Texts);
        Notify(nameof(CategoryItems));
        Refresh();
        // The new name lists clear the combo boxes; push the kept indices back into them.
        Notify(nameof(PersonIndex));
        Notify(nameof(AccountIndex));
        Notify(nameof(PeriodIndex));
        Notify(nameof(CategoryIndex));
        Notify(nameof(SelectedCategoryFilter));
    }

    // The tree as filter lines: a group selects its whole group, a category sits indented under it.
    // Income, own transfer and moved sit outside the tree, at the left edge.
    private static IReadOnlyList<CategoryFilterItem> BuildCategoryItems(Texts texts)
    {
        var items = new List<CategoryFilterItem> { new(texts.AllCategories, default, CategoryFilter.All) };
        foreach (var group in Enum.GetValues<CategoryGroup>())
        {
            items.Add(new CategoryFilterItem(CategoryNames.Of(texts, group), default, new CategoryFilter(group, null)));
            foreach (var category in Categories.Of(group))
            {
                items.Add(new CategoryFilterItem(CategoryNames.Of(texts, category), new Thickness(24, 0, 0, 0), new CategoryFilter(null, category)));
            }
        }

        items.Add(new CategoryFilterItem(texts.CategoryIncome, default, new CategoryFilter(null, Category.Income)));
        items.Add(new CategoryFilterItem(texts.CategoryOwnTransfer, default, new CategoryFilter(null, Category.OwnTransfer)));
        items.Add(new CategoryFilterItem(texts.CategoryMoved, default, new CategoryFilter(null, Category.Moved)));
        return items;
    }

    private void Notify(string property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
}
