using NetWorth.App;
using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.Tests;

/// <summary>The filter bar: person, account and period, and how the account list follows the person.</summary>
public sealed class FiltersViewModelTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly FakeKeyProtector _protector = new();
    private readonly Texts _texts = Texts.For(Language.English);
    private VaultSession? _session;

    public void Dispose()
    {
        _session?.Dispose();
        _temp.Dispose();
    }

    private VaultSession Session
    {
        get
        {
            if (_session is null)
            {
                var vault = new Vault(_temp.PathTo("data"), _protector);
                vault.Create(RecoveryKey.Generate());
                _session = vault.OpenWithWindowsKey();
            }

            return _session;
        }
    }

    private FiltersViewModel NewModel() => new(() => Session, () => _texts);

    private void ImportTwoAccounts(AccountOwner first, AccountOwner second)
    {
        var path = _temp.PathTo("rabobank-two-accounts.csv");
        File.Copy(TestFiles.PathOf("rabobank-two-accounts.csv"), path);
        var choices = new Dictionary<AccountKey, NewAccountChoice>
        {
            [new AccountKey("NL00TEST0000000001", "EUR")] = new(first, AccountLevel.Everything),
            [new AccountKey("NL00TEST0000000002", "EUR")] = new(second, AccountLevel.Everything),
        };
        new RabobankImporter().ImportFile(Session, path, choices);
    }

    // One account per owner: mine, joint, and the partner's own, which a person pick must leave out.
    private void ImportThreeAccounts()
    {
        var path = _temp.PathTo("rabobank-three-accounts.csv");
        var lines = File.ReadAllLines(TestFiles.PathOf("rabobank-two-accounts.csv"));
        var third = lines.Where(line => line.StartsWith("\"NL00TEST0000000002\"", StringComparison.Ordinal))
            .Select(line => line.Replace("NL00TEST0000000002", "NL00TEST0000000003", StringComparison.Ordinal));
        File.WriteAllLines(path, [lines[0], .. lines.Skip(1), .. third]);
        var choices = new Dictionary<AccountKey, NewAccountChoice>
        {
            [new AccountKey("NL00TEST0000000001", "EUR")] = new(AccountOwner.Me, AccountLevel.Everything),
            [new AccountKey("NL00TEST0000000002", "EUR")] = new(AccountOwner.Both, AccountLevel.Everything),
            [new AccountKey("NL00TEST0000000003", "EUR")] = new(AccountOwner.Partner, AccountLevel.Everything),
        };
        new RabobankImporter().ImportFile(Session, path, choices);
    }

    [Fact]
    public void Refresh_WithAccounts_ListsThemAfterAllAccounts()
    {
        ImportTwoAccounts(AccountOwner.Me, AccountOwner.Partner);
        var model = NewModel();

        model.Refresh();

        Assert.Equal(
            new List<string> { _texts.AllAccounts, "NL00TEST0000000001", "NL00TEST0000000002" },
            model.AccountNames);
        Assert.Null(model.AccountId);
    }

    [Fact]
    public void PersonIndex_Me_OffersOnlyHisOwnAndJointAccounts()
    {
        ImportThreeAccounts();
        var model = NewModel();
        model.Refresh();

        model.PersonIndex = (int)PersonFilter.Me;

        // His own and the joint account; the partner's own account is left out.
        Assert.Equal(new List<string> { _texts.AllAccounts, "NL00TEST0000000001", "NL00TEST0000000002" }, model.AccountNames);
        Assert.True(model.HasJointNote);

        model.PersonIndex = (int)PersonFilter.Partner;

        Assert.Equal(new List<string> { _texts.AllAccounts, "NL00TEST0000000002", "NL00TEST0000000003" }, model.AccountNames);
    }

    [Fact]
    public void PersonIndex_Partner_DropsTheOtherPersonsOwnAccount()
    {
        ImportTwoAccounts(AccountOwner.Me, AccountOwner.Partner);
        var model = NewModel();
        model.Refresh();

        model.PersonIndex = (int)PersonFilter.Partner;

        Assert.Equal(new List<string> { _texts.AllAccounts, "NL00TEST0000000002" }, model.AccountNames);
    }

    [Fact]
    public void PersonIndex_Change_ResetsTheAccountPick()
    {
        ImportTwoAccounts(AccountOwner.Me, AccountOwner.Both);
        var model = NewModel();
        model.Refresh();
        model.AccountIndex = 1;
        Assert.NotNull(model.AccountId);

        model.PersonIndex = (int)PersonFilter.Me;

        Assert.Equal(0, model.AccountIndex);
        Assert.Null(model.AccountId);
    }

    [Fact]
    public void AccountIndex_Pick_KeepsTheAccountId()
    {
        ImportTwoAccounts(AccountOwner.Me, AccountOwner.Partner);
        var model = NewModel();
        model.Refresh();
        var id = Session.FindAccount("NL00TEST0000000002", "EUR")!.Id;

        model.AccountIndex = 2;

        Assert.Equal(id, model.AccountId);
    }

    [Fact]
    public void Refresh_Twice_KeepsThePickWhenTheAccountStillExists()
    {
        ImportTwoAccounts(AccountOwner.Me, AccountOwner.Partner);
        var model = NewModel();
        model.Refresh();
        model.AccountIndex = 2;
        var id = model.AccountId;

        model.Refresh();

        Assert.Equal(id, model.AccountId);
        Assert.Equal(2, model.AccountIndex);
    }

    [Fact]
    public void Changed_OnARealPick_RaisesOnceAndNotOnRefresh()
    {
        ImportTwoAccounts(AccountOwner.Me, AccountOwner.Partner);
        var model = NewModel();
        var raised = 0;
        model.Changed += () => raised++;

        model.Refresh();
        model.RefreshTexts();
        Assert.Equal(0, raised);

        model.PersonIndex = (int)PersonFilter.Me;
        Assert.Equal(1, raised);

        model.AccountIndex = 1;
        Assert.Equal(2, raised);

        model.PeriodIndex = 1;
        Assert.Equal(3, raised);

        // The same value again is not a real change.
        model.PeriodIndex = 1;
        Assert.Equal(3, raised);
    }

    [Fact]
    public void Refresh_WithADamagedDataPage_ShowsTheError()
    {
        ImportTwoAccounts(AccountOwner.Me, AccountOwner.Partner);
        var vault = new Vault(_temp.PathTo("data"), _protector);
        _session = DamagedDatabase.ReopenWithTableDamaged(vault, Session, _temp.PathTo("data/networth.db"), "Accounts");
        var model = NewModel();

        model.Refresh();

        Assert.True(model.HasError);
        Assert.NotNull(model.Error);
        Assert.StartsWith(_texts.ErrorUnexpected, model.Error);
        Assert.Equal(new List<string> { _texts.AllAccounts }, model.AccountNames);
        Assert.Null(model.AccountId);
    }

    [Fact]
    public void PeriodIndex_Pick_ChangesTheMonths()
    {
        var model = NewModel();
        Assert.Equal(24, model.PeriodMonths);

        model.PeriodIndex = 2;

        Assert.Equal(6, model.PeriodMonths);
        Assert.Equal(string.Format(_texts.LastMonths, 6), model.PeriodNames[2]);
    }

    [Fact]
    public void RefreshTexts_InDutch_RebuildsEveryName()
    {
        ImportTwoAccounts(AccountOwner.Me, AccountOwner.Partner);
        var language = Language.English;
        var model = new FiltersViewModel(() => Session, () => Texts.For(language));
        model.Refresh();
        model.PersonIndex = (int)PersonFilter.Me;

        language = Language.Dutch;
        model.RefreshTexts();

        var dutch = Texts.For(Language.Dutch);
        Assert.Equal([dutch.Household, dutch.OwnerMe, dutch.OwnerPartner], model.PersonNames);
        Assert.Equal(dutch.AllAccounts, model.AccountNames[0]);
        Assert.Equal(string.Format(dutch.LastMonths, 24), model.PeriodNames[0]);
        Assert.True(model.HasJointNote);
        Assert.Equal((int)PersonFilter.Me, model.PersonIndex);
    }

    [Fact]
    public void CategoryItems_ListsTheTreeWithItsGroupsAndTheCategoriesOutsideIt()
    {
        var model = NewModel();

        var names = model.CategoryItems.Select(item => item.Name).ToList();

        Assert.Equal(_texts.AllCategories, names[0]);
        Assert.Contains(_texts.FixedCosts, names);
        Assert.Contains(_texts.CategoryHousing, names);
        Assert.Contains(_texts.GroupReserveCosts, names);
        Assert.Contains(_texts.GroupHouseholdCosts, names);
        Assert.Contains(_texts.CategoryIncome, names);
        Assert.Contains(_texts.CategoryOwnTransfer, names);
        // Every category, the three groups and the "All categories" line.
        Assert.Equal(Enum.GetValues<Category>().Length + Enum.GetValues<CategoryGroup>().Length + 1, names.Count);
        Assert.False(model.CategoryFilterVisible);
        Assert.Equal(CategoryFilter.All, model.SelectedCategoryFilter);
    }

    [Fact]
    public void CategoryIndex_Pick_ChangesTheFilterAndRaisesOnlyCategoryChanged()
    {
        var model = NewModel();
        var (changed, categoryChanged) = (0, 0);
        model.Changed += () => changed++;
        model.CategoryChanged += () => categoryChanged++;
        var index = model.CategoryItems.ToList().FindIndex(item => item.Filter.Category == Category.Groceries);

        model.CategoryIndex = index;

        Assert.Equal(Category.Groceries, model.SelectedCategoryFilter.Category);
        Assert.Null(model.SelectedCategoryFilter.Group);
        // A category pick changes nothing that is read from the database.
        Assert.Equal((0, 1), (changed, categoryChanged));
    }

    [Fact]
    public void RefreshTexts_InDutch_KeepsTheCategoryPickAndRebuildsItsName()
    {
        var language = Language.English;
        var model = new FiltersViewModel(() => Session, () => Texts.For(language));
        model.CategoryIndex = model.CategoryItems.ToList().FindIndex(item => item.Filter.Category == Category.Groceries);

        language = Language.Dutch;
        model.RefreshTexts();

        var dutch = Texts.For(Language.Dutch);
        Assert.Equal(dutch.CategoryGroceries, model.CategoryItems[model.CategoryIndex].Name);
        Assert.Equal(Category.Groceries, model.SelectedCategoryFilter.Category);
    }
}
