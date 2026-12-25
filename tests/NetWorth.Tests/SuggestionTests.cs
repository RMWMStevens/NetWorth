using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;
using NetWorth.App;
using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.Tests;

/// <summary>The classifier's suggestions on the screens: what waits, what an answer counts, and what is saved.</summary>
public sealed class SuggestionTests : IDisposable
{
    private static readonly DateOnly Day = new(2026, 11, 10);

    private readonly TempFolder _temp = new();
    private readonly VaultSession _session;
    private readonly Texts _texts = Texts.For(Language.English);
    private readonly Account _mine;

    public SuggestionTests()
    {
        _session = MemoryDatabase.Open();
        _mine = _session.AddAccount(1);
    }

    public void Dispose()
    {
        _session.Dispose();
        _temp.Dispose();
    }

    // Two categories to learn from, and two payments the rules leave open.
    private void PayWithTwoWaiting(Account? learnedOn = null)
    {
        _session.Pay(learnedOn ?? _mine, Day, -1000, Category.Groceries, "Supermarkt Voorbeeld");
        _session.Pay(learnedOn ?? _mine, Day, -900, Category.Groceries, "Supermarkt Voorbeeld");
        _session.Pay(learnedOn ?? _mine, Day, -500, Category.Transport, "Treinreizen Fictief");
        _session.Pay(_mine, Day.AddDays(2), -1200, payee: "Supermarkt Nergens");
        _session.Pay(_mine, Day.AddDays(1), -800, payee: "Supermarkt Elders");
    }

    private (TransactionsViewModel Model, FiltersViewModel Filters) NewModel()
    {
        var filters = new FiltersViewModel(() => _session, () => _texts);
        var model = new TransactionsViewModel(() => _session, () => _texts, filters, new FixedClock(2026, 12, 20));
        filters.Refresh();
        model.Refresh();
        return (model, filters);
    }

    [Fact]
    public void Refresh_PaymentsLikeEarlierOnes_WaitWithASuggestion()
    {
        PayWithTwoWaiting();

        var (model, _) = NewModel();

        Assert.Equal(["Supermarkt Nergens", "Supermarkt Elders"], model.Waiting.Select(row => row.Payee));
        Assert.All(model.Waiting, row => Assert.Equal(("Groceries", "Suggestion"), (row.Category, row.Why)));
        Assert.Equal(2, model.WaitingCount);
        Assert.Equal(_texts.SuggestionScoreEmpty, model.ScoreText);
        Assert.True(model.ShowSuggestions);
    }

    [Fact]
    public void Refresh_MoneyIn_GetsNoSuggestion()
    {
        PayWithTwoWaiting();
        _session.Pay(_mine, Day, 400, payee: "Supermarkt Retour");

        var (model, _) = NewModel();

        Assert.Equal("-", model.Rows.Single(row => row.Payee == "Supermarkt Retour").Category);
    }

    [Fact]
    public void Refresh_AccountLeftOutByTheFilter_StillTeachesTheClassifier()
    {
        var partners = _session.AddAccount(2, AccountOwner.Partner);
        PayWithTwoWaiting(learnedOn: partners);
        var (model, filters) = NewModel();

        filters.PersonIndex = (int)PersonFilter.Me;

        Assert.Equal(2, model.Waiting.Count);
    }

    [Fact]
    public void Refresh_Suggestion_SavesNothing()
    {
        PayWithTwoWaiting();

        NewModel();

        Assert.Equal(3, _session.ListTransactions(_mine.Id).Count(payment => payment.ManualCategory is not null));
        Assert.All(_session.ListTransactions(_mine.Id), payment => Assert.Null(payment.SavedCategory));
    }

    [Fact]
    public void ApplyOnlyThisOne_AcceptedSuggestion_CountsRightAndMovesOn()
    {
        PayWithTwoWaiting();
        var (model, _) = NewModel();
        model.SelectedWaiting = model.Waiting[0];

        model.ApplyOnlyThisOne();

        Assert.Equal((1, 1), _session.SuggestionScore());
        Assert.Equal("Right on 1 of 1 suggestions you answered.", model.ScoreText);
        Assert.Equal("Supermarkt Elders", model.Selected!.Payee);
        Assert.Same(model.Selected, model.SelectedWaiting);
        Assert.True(model.HasNote);
    }

    [Fact]
    public void ApplyOnlyThisOne_CorrectedSuggestion_CountsWrong()
    {
        PayWithTwoWaiting();
        var (model, _) = NewModel();
        model.Selected = model.Waiting[0];
        model.CategoryIndex = Categories.All.ToList().IndexOf(Category.Leisure);

        model.ApplyOnlyThisOne();

        Assert.Equal((0, 1), _session.SuggestionScore());
    }

    [Fact]
    public void ApplyAlways_OnASuggestion_CountsOneAnswer()
    {
        PayWithTwoWaiting();
        var (model, _) = NewModel();
        model.Selected = model.Waiting[0];

        model.ApplyAlways();

        Assert.Equal((1, 1), _session.SuggestionScore());
        Assert.Equal(["Supermarkt Elders"], model.Waiting.Select(row => row.Payee));
    }

    [Fact]
    public void ApplyOnlyThisOne_PaymentWithoutASuggestion_CountsNothing()
    {
        PayWithTwoWaiting();
        var (model, _) = NewModel();
        model.Selected = model.Rows.First(row => row.Payee == "Treinreizen Fictief");

        model.ApplyOnlyThisOne();

        Assert.Equal((0, 0), _session.SuggestionScore());
    }

    [Fact]
    public void SelectNextWaiting_AfterTheLast_StartsAtTheFirst()
    {
        PayWithTwoWaiting();
        var (model, _) = NewModel();
        // A refresh picks the first waiting payment.
        Assert.Equal("Supermarkt Nergens", model.Selected!.Payee);

        model.SelectNextWaiting();
        Assert.Equal("Supermarkt Elders", model.Selected!.Payee);
        model.SelectNextWaiting();
        Assert.Equal("Supermarkt Nergens", model.Selected!.Payee);
    }

    [Fact]
    public void SelectedWaiting_PaymentWithoutASuggestion_IsNull()
    {
        PayWithTwoWaiting();
        var (model, _) = NewModel();

        model.Selected = model.Rows.First(row => row.Payee == "Treinreizen Fictief");

        Assert.Null(model.SelectedWaiting);
        Assert.False(model.HasSuggestion);
    }

    [Fact]
    public void SuggestionNote_BelowThreeInFourSure_AsksToCheck()
    {
        PayWithTwoWaiting();
        // A word of each of the two categories.
        _session.Pay(_mine, Day, -700, payee: "Supermarkt Treinreizen");
        var (model, _) = NewModel();

        model.Selected = model.Rows.Single(row => row.Payee == "Supermarkt Nergens");
        Assert.Equal(_texts.SuggestionSure, model.SuggestionNote);

        model.Selected = model.Rows.Single(row => row.Payee == "Supermarkt Treinreizen");
        Assert.True(model.Selected.Sure < 0.75);
        Assert.Equal(_texts.SuggestionUnsure, model.SuggestionNote);
    }

    [Fact]
    public void Overview_WaitingPaymentBeforeThePeriod_IsNotCounted()
    {
        PayWithTwoWaiting();
        _session.Pay(_mine, Day.AddYears(-3), -600, payee: "Supermarkt Vroeger");
        var clock = new FixedClock(2026, 12, 20);
        var filters = new FiltersViewModel(() => _session, () => _texts, clock);
        var model = new OverviewViewModel(() => _session, () => _texts, filters, clock);
        filters.Refresh();
        // The list is All, then 3 years, then shorter: the payment is older than 3 years.
        filters.PeriodIndex = 1;

        model.Refresh();

        Assert.Equal(2, model.WaitingCount);
    }

    [Fact]
    public void Refresh_AccountInAnotherCurrency_GetsNoSuggestion()
    {
        PayWithTwoWaiting();
        var dollars = new Account { Iban = FakeData.Account(3), Currency = "USD", Owner = AccountOwner.Me, Level = AccountLevel.Everything };
        _session.AddAccount(dollars);
        _session.Pay(dollars, Day, -300, payee: "Supermarkt Ginds");

        var (model, _) = NewModel();

        Assert.Equal(2, model.WaitingCount);
    }

    [AvaloniaFact]
    public void MainWindow_WaitingPayments_ShowTheCountInTheMenuAndNextPicksOne()
    {
        PayWithTwoWaiting();
        var vault = new Vault(_temp.PathTo("data"), new FakeKeyProtector());
        var window = new MainWindow(_session, vault, Language.English, _ => { });
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var main = (MainViewModel)window.DataContext!;
            var item = main.Screens.Single(entry => entry.Screen == Screen.Transactions);
            Assert.Equal((2, "Transactions, Waiting for a category: 2"), (item.Badge, item.AutomationName));
            main.LanguageIndex = (int)Language.Dutch;
            Dispatcher.UIThread.RunJobs();
            var dutch = Texts.For(Language.Dutch);
            Assert.Equal($"{dutch.Transactions}, {string.Format(dutch.WaitingCount, 2)}", item.AutomationName);
            main.LanguageIndex = (int)Language.English;
            Dispatcher.UIThread.RunJobs();

            main.Selected = item;
            Dispatcher.UIThread.RunJobs();
            var view = window.FindControl<TransactionsView>("TransactionsView")!;
            Assert.Equal(2, view.FindControl<ListBox>("WaitingList")!.ItemCount);
            var model = (TransactionsViewModel)view.DataContext!;
            // The first waiting payment is picked when the screen opens.
            Assert.Equal("Supermarkt Nergens", model.Selected!.Payee);
            view.FindControl<Button>("NextButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("Supermarkt Elders", model.Selected!.Payee);
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    [Fact]
    public void Overview_WaitingPayments_AreTheFirstThingToLookAtAndCountInTheirCategory()
    {
        PayWithTwoWaiting();
        var filters = new FiltersViewModel(() => _session, () => _texts);
        var model = new OverviewViewModel(() => _session, () => _texts, filters, new FixedClock(2026, 12, 20));
        filters.Refresh();

        model.Refresh();

        Assert.Equal(2, model.WaitingCount);
        Assert.Equal("Waiting for a category: 2", model.Notices[0].Title);
        var (flows, _, _) = SpendingPanels.Read(_session, filters);
        Assert.Equal(3900, flows.Spending("2026-11", Category.Groceries));
    }
}
