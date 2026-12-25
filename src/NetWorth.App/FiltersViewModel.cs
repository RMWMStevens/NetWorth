using System.ComponentModel;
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
    private static readonly int[] Periods = [24, 12, 6];

    private readonly Func<VaultSession?> _session;
    private readonly Func<Texts> _texts;
    private int _personIndex;
    private int _accountIndex;
    private int _periodIndex;
    private int _categoryIndex;
    private long[] _accountIds = [];
    public FiltersViewModel(Func<VaultSession?> session, Func<Texts> texts)
    {
        _session = session;
        _texts = texts;
        AccountNames = [texts().AllAccounts];
        CategoryItems = BuildCategoryItems(texts());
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
            Notify(nameof(HasJointNote));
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
            Changed?.Invoke();
        }
    }

    /// <summary>The picked account, or null for all accounts.</summary>
    public long? AccountId => _accountIndex > 0 && _accountIndex <= _accountIds.Length ? _accountIds[_accountIndex - 1] : null;

    /// <summary>The part of an account the person and account filters count: 0 when they leave it out.</summary>
    public double ShareOf(Account account) =>
        AccountId is { } id && account.Id != id ? 0 : Shares.Of(account.Owner, Person);

    public IReadOnlyList<string> PeriodNames => Periods.Select(months => string.Format(Texts.LastMonths, months)).ToList();

    public int PeriodIndex
    {
        get => _periodIndex;
        set
        {
            if (value < 0 || value == _periodIndex)
                return;

            _periodIndex = value;
            Notify(nameof(PeriodIndex));
            Notify(nameof(PeriodMonths));
            Changed?.Invoke();
        }
    }

    public int PeriodMonths => Periods[_periodIndex];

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
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasJointNote)));
        }
    }

    public bool HasJointNote => Person != PersonFilter.Household && !HidesJointNote;

    public string? Error { get; private set; }

    public bool HasError => Error is not null;

    /// <summary>Reads the accounts from the database, keeping the account pick when it still exists.</summary>
    public void Refresh()
    {
        Error = null;
        try
        {
            var accounts = _session()?.ListAccounts() ?? [];
            var visible = accounts.Where(account => Shares.Of(account.Owner, Person) > 0).ToList();
            var previousId = AccountId;
            _accountIds = visible.Select(account => account.Id).ToArray();
            AccountNames = [Texts.AllAccounts, .. visible.Select(account => account.DisplayName())];
            _accountIndex = previousId is { } id && _accountIds.Contains(id) ? Array.IndexOf(_accountIds, id) + 1 : 0;
        }
        catch (Exception error)
        {
            // A damaged data page must not stop the app: the bar shows the error and Restore on Household
            // with Restore stays reachable.
            Error = ErrorText.For(Texts, error);
            _accountIds = [];
            AccountNames = [Texts.AllAccounts];
            _accountIndex = 0;
        }

        Notify(nameof(AccountNames));
        Notify(nameof(AccountIndex));
        Notify(nameof(AccountId));
        Notify(nameof(Error));
        Notify(nameof(HasError));
    }

    /// <summary>Re-builds every text after a language switch.</summary>
    public void RefreshTexts()
    {
        Notify(nameof(Texts));
        Notify(nameof(PersonNames));
        Notify(nameof(PeriodNames));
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
