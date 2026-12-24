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
        ImportTwoAccounts(AccountOwner.Me, AccountOwner.Both);
        var model = NewModel();
        model.Refresh();

        model.PersonIndex = (int)PersonFilter.Me;

        Assert.Equal(new List<string> { _texts.AllAccounts, "NL00TEST0000000001", "NL00TEST0000000002" }, model.AccountNames);
        Assert.True(model.HasJointNote);

        model.PersonIndex = (int)PersonFilter.Partner;

        Assert.Equal(new List<string> { _texts.AllAccounts, "NL00TEST0000000002" }, model.AccountNames);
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
    public void Refresh_AfterARestore_KeepsThePickWhenTheAccountStillExists()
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
        var dutch = Texts.For(Language.Dutch);
        var model = new FiltersViewModel(() => Session, () => dutch);
        model.Refresh();
        model.PersonIndex = (int)PersonFilter.Me;

        model.RefreshTexts();

        Assert.Equal([dutch.Household, dutch.OwnerMe, dutch.OwnerPartner], model.PersonNames);
        Assert.Equal(dutch.AllAccounts, model.AccountNames[0]);
        Assert.Equal(string.Format(dutch.LastMonths, 24), model.PeriodNames[0]);
        Assert.True(model.HasJointNote);
        Assert.Equal((int)PersonFilter.Me, model.PersonIndex);
    }
}
