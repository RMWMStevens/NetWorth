using System.Globalization;
using NetWorth.App;
using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.Tests;

/// <summary>The Shared account screen against an example worked out by hand.</summary>
public sealed class SharedAccountViewModelTests : IDisposable
{
    private const string PartnerSavings = "NL00TEST0000000009";
    private const string NoOneSaid = "NL00TEST0000000008";

    private readonly FixedClock _clock = new(2026, 12, 25);
    private readonly Texts _texts = Texts.For(Language.English);
    private VaultSession? _session;

    private VaultSession Session => _session ??= MemoryDatabase.Open();

    // Dates follow the culture of the language, like MainViewModel sets it.
    public SharedAccountViewModelTests() => CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-GB");

    public void Dispose() => _session?.Dispose();

    // October and November 2026. Income: me 3.000 and partner 2.000 a month, so 60% and 40%.
    // Paid in: me 1.000 + 1.000 - 200 back = 1.800; partner 800 + 400 = 1.200.
    // Costs: groceries 700 + 500 - 50 back = 1.150, phone 100, together 1.250.
    // From others: a gift of 25 and 10 from an account nobody said whose it is.
    private (Account Mine, Account Joint) AddHousehold()
    {
        var mine = Session.AddAccount(1);
        var partner = Session.AddAccount(2, AccountOwner.Partner);
        var joint = Session.AddAccount(3, AccountOwner.Both);
        Session.AddOwnIban(new OwnIban(PartnerSavings, "Spaarrekening", AccountOwner.Partner));
        Session.AddOwnIban(new OwnIban(NoOneSaid, "Oude rekening"));
        foreach (var month in new[] { 10, 11 })
        {
            var date = new DateOnly(2026, month, 3);
            Session.Pay(mine, date, 300_000, Category.Income, "Werkgever Voorbeeld");
            Session.Pay(partner, date, 200_000, Category.Income, "Werkgever Voorbeeld");
            Session.Pay(mine, date, -100_000, otherIban: joint.Iban);
            Session.Pay(joint, date, 100_000, otherIban: mine.Iban);
        }

        var october = new DateOnly(2026, 10, 5);
        var november = new DateOnly(2026, 11, 5);
        Session.Pay(joint, october, 80_000, otherIban: partner.Iban);
        Session.Pay(joint, october, -70_000, Category.Groceries);
        Session.Pay(joint, october, -10_000, Category.Phone);
        Session.Pay(joint, november, 40_000, otherIban: PartnerSavings);
        Session.Pay(joint, november, -20_000, otherIban: mine.Iban);
        Session.Pay(joint, november, -50_000, Category.Groceries);
        Session.Pay(joint, november, 5_000, Category.Groceries);
        Session.Pay(joint, november, 2_500, payee: "Tante Voorbeeld");
        Session.Pay(joint, november, 1_000, otherIban: NoOneSaid);
        // December is not a full month yet, so it is left out.
        Session.Pay(joint, new DateOnly(2026, 12, 2), -99_900, Category.Groceries);
        return (mine, joint);
    }

    private (SharedAccountViewModel Model, FiltersViewModel Filters) NewModel()
    {
        var filters = new FiltersViewModel(() => Session, () => _texts, _clock);
        var model = new SharedAccountViewModel(() => Session, () => _texts, filters, _clock);
        filters.Refresh();
        model.Refresh();
        return (model, filters);
    }

    private static string[] Lines(SharedAccountViewModel model) =>
        model.Rows.Select(row => $"{row.Label} | {row.Mine} | {row.Partner}").ToArray();

    [Fact]
    public void Refresh_WithAFullHousehold_ShowsBothSplitsAsWorkedOutByHand()
    {
        AddHousehold();

        var (model, _) = NewModel();

        Assert.Null(model.Error);
        Assert.Null(model.EmptyText);
        Assert.Equal("Joint accounts, 2 months", model.Title);
        Assert.Equal("Costs € 1.250", model.CostsText);
        Assert.Equal(["Me 60%", "Partner 40%"], new[] { model.MineBarLabel, model.PartnerBarLabel });
        Assert.Equal(
            [
                "Paid in | € 1.800 | € 1.200",
                "Half each | 50% | 50%",
                "Fair share | € 625 | € 625",
                "Paid in above it | +€ 1.175 | +€ 575",
                "By income | 60% | 40%",
                "Fair share | € 750 | € 500",
                "Paid in above it | +€ 1.050 | +€ 700",
            ],
            Lines(model));
        Assert.Equal("From others: € 35", model.FromOthersText);
        Assert.Equal(["Groceries € 1.150", "Phone, internet, subscriptions € 100"], model.Costs.Select(cost => $"{cost.Name} {cost.Amount}"));
        Assert.Equal(0.92, model.Costs[0].Part, 3);
        Assert.Contains(string.Format(_texts.OwnerNotSaid, 1), model.Notes);
    }

    [Fact]
    public void Refresh_WhenOnlySomeMonthsHaveBothPeople_SaysWhichOnesCount()
    {
        var joint = Session.AddAccount(3, AccountOwner.Both);
        var mine = Session.AddAccount(1);
        var partner = Session.AddAccount(2, AccountOwner.Partner);
        foreach (var month in new[] { 9, 10, 11 })
        {
            Session.Pay(mine, new DateOnly(2026, month, 3), 300_000, Category.Income);
        }

        // The partner's payments stop in October.
        Session.Pay(partner, new DateOnly(2026, 9, 3), 200_000, Category.Income);
        Session.Pay(partner, new DateOnly(2026, 10, 3), 200_000, Category.Income);
        Session.Pay(joint, new DateOnly(2026, 11, 5), -10_000, Category.Groceries);

        var (model, _) = NewModel();

        Assert.Contains(string.Format(_texts.IncomeMonths, SpendingPanels.MonthName("2026-09"), SpendingPanels.MonthName("2026-10")), model.Notes);
    }

    [Fact]
    public void Refresh_WhenOnePersonHasNoPayments_ShowsADashAndSaysWhy()
    {
        var joint = Session.AddAccount(3, AccountOwner.Both);
        var mine = Session.AddAccount(1);
        Session.Pay(mine, new DateOnly(2026, 11, 3), 300_000, Category.Income);
        Session.Pay(joint, new DateOnly(2026, 11, 5), -10_000, Category.Groceries);

        var (model, _) = NewModel();

        Assert.Equal(["By income | - | -", "Fair share | - | -", "Paid in above it | - | -"], Lines(model)[4..]);
        Assert.Equal("Fair share | € 50 | € 50", Lines(model)[2]);
        Assert.Contains(string.Format(_texts.NoPaymentsForIncome, "Partner"), model.Notes);
        Assert.False(model.HasBar);
    }

    [Fact]
    public void Filters_PickTheAccountAndCategory_AndThePersonChangesNothing()
    {
        var (mine, joint) = AddHousehold();
        var (model, filters) = NewModel();
        var rows = Lines(model);

        filters.PersonIndex = (int)PersonFilter.Partner;
        Assert.Equal(rows, Lines(model));

        filters.PersonIndex = (int)PersonFilter.Household;
        // All there is, from October to the last full month.
        Assert.Equal("Joint accounts, 2 months", model.Title);
        Assert.Equal(rows, Lines(model));

        filters.CategoryIndex = filters.CategoryItems.ToList().FindIndex(item => item.Name == "Groceries");
        Assert.Equal("Groceries", Assert.Single(model.Costs).Name);
        Assert.Equal(rows, Lines(model));

        filters.AccountIndex = filters.AccountNames.ToList().IndexOf(joint.DisplayName());
        Assert.Equal(rows, Lines(model));

        filters.AccountIndex = filters.AccountNames.ToList().IndexOf(mine.DisplayName());
        Assert.Equal(_texts.NotAJointAccount, model.EmptyText);
        Assert.False(model.HasSplit);
        Assert.Empty(model.Costs);
    }

    [Fact]
    public void Refresh_WhenNoJointAccountSavesThePayee_ShowsADashForWhatWasPaidIn()
    {
        var joint = Session.AddAccount(3, AccountOwner.Both, AccountLevel.AmountsAndCategories);
        Session.Pay(joint, new DateOnly(2026, 11, 3), 100_000);
        Session.Pay(joint, new DateOnly(2026, 11, 5), -10_000, Category.Groceries);

        var (model, _) = NewModel();

        Assert.Equal("Paid in | - | -", Lines(model)[0]);
        Assert.Equal("Fair share | € 50 | € 50", Lines(model)[2]);
        Assert.Equal("Paid in above it | - | -", Lines(model)[3]);
        Assert.False(model.HasBar);
        Assert.False(model.HasFromOthers);
        Assert.Contains(string.Format(_texts.JointWithoutPayee, 1), model.Notes);
    }

    [Fact]
    public void Refresh_WithIncompleteData_SaysWhatIsMissing()
    {
        var joint = Session.AddAccount(3, AccountOwner.Both);
        Session.AddAccount(4, AccountOwner.Both, AccountLevel.BalancesOnly);
        var mine = Session.AddAccount(1);
        var partner = Session.AddAccount(2, AccountOwner.Partner);
        Session.Pay(joint, new DateOnly(2026, 10, 5), -10_000, Category.Groceries);
        Session.Pay(mine, new DateOnly(2026, 10, 3), 300_000, Category.Income);
        Session.Pay(partner, new DateOnly(2026, 10, 3), -500, Category.Groceries);

        var (model, _) = NewModel();

        Assert.Contains(string.Format(_texts.NoIncomeForIncome, "Partner"), model.Notes);
        Assert.Contains(SpendingPanels.BalancesOnlyNote(_texts, 1)!, model.Notes);
        // The payments stop in October and November is the month shown to.
        Assert.Contains(model.Notes, note => note.Contains("3 Oct", StringComparison.Ordinal));
    }

    [Fact]
    public void Refresh_WhenNoMonthHasBothPeople_SaysSo()
    {
        var joint = Session.AddAccount(3, AccountOwner.Both);
        var mine = Session.AddAccount(1);
        var partner = Session.AddAccount(2, AccountOwner.Partner);
        Session.Pay(mine, new DateOnly(2026, 9, 3), 300_000, Category.Income);
        Session.Pay(partner, new DateOnly(2026, 11, 3), 200_000, Category.Income);
        Session.Pay(joint, new DateOnly(2026, 11, 5), -10_000, Category.Groceries);
        var (model, filters) = NewModel();

        // For "Me", "All" starts at my first payment, before the partner's.
        filters.PersonIndex = (int)PersonFilter.Me;

        Assert.Equal("By income | - | -", Lines(model)[4]);
        Assert.Contains(_texts.NoSharedMonthForIncome, model.Notes);
    }

    [Fact]
    public void Refresh_WithAJointAccountInAnotherCurrency_LeavesItOut()
    {
        var dollars = new Account { Iban = FakeData.Account(5), Currency = "USD", Owner = AccountOwner.Both, Level = AccountLevel.Everything };
        Session.AddAccount(dollars);

        var (model, _) = NewModel();

        Assert.Equal(_texts.NoJointAccount, model.EmptyText);
    }

    // The typed list can hold an IBAN whose file was imported later; the account then says whose it is.
    [Fact]
    public void Refresh_WhenAnImportedAccountIsAlsoOnTheTypedList_TakesTheAccountsOwner()
    {
        var joint = Session.AddAccount(3, AccountOwner.Both);
        var partner = Session.AddAccount(2, AccountOwner.Partner);
        Session.AddOwnIban(new OwnIban(partner.Iban, "Oud", AccountOwner.Me));
        Session.Pay(joint, new DateOnly(2026, 11, 3), 10_000, otherIban: partner.Iban);

        var (model, _) = NewModel();

        Assert.Equal("Paid in | € 0 | € 100", Lines(model)[0]);
    }

    [Fact]
    public void Refresh_WithADamagedDataPage_ShowsTheErrorAndNoNumbers()
    {
        AddHousehold();
        _session = MemoryDatabase.DamageTable(Session, "Transactions");

        var (model, _) = NewModel();

        Assert.StartsWith(_texts.ErrorUnexpected, model.Error);
        Assert.False(model.HasSplit);
        Assert.Empty(model.Rows);
        Assert.Empty(model.Costs);
    }

    [Fact]
    public void Refresh_WithoutAJointAccount_SaysWhereToSetOne()
    {
        Session.AddAccount(1);

        var (model, _) = NewModel();

        Assert.Equal(_texts.NoJointAccount, model.EmptyText);
        Assert.False(model.HasSplit);
    }
}
