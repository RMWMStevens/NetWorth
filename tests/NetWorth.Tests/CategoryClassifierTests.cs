using NetWorth.Lib;

namespace NetWorth.Tests;

public class CategoryClassifierTests
{
    private static PaymentFields Paid(string? payee, string? description = null) => new(null, payee, null, description);

    private static CategoryClassifier Learned() => CategoryClassifier.Learn(
    [
        (Paid("Supermarkt Voorbeeld", "Betaalautomaat pas Teststad"), Category.Groceries),
        (Paid("Supermarkt Voorbeeld", "Betaalautomaat pas Teststad"), Category.Groceries),
        (Paid("Buurtsuper De Hoek", "Betaalautomaat pas Teststad"), Category.Groceries),
        (Paid("Treinreizen Fictief", "Betaalautomaat pas Teststad"), Category.Transport),
        (Paid("Pizzeria Proef", "Betaalautomaat pas Teststad"), Category.Leisure),
    ]);

    [Fact]
    public void Guess_NewShopWithAKnownWord_GivesTheCategoryOfThatWord()
    {
        var guess = Learned().Guess(Paid("Supermarkt Nergens"));

        Assert.Equal(Category.Groceries, guess!.Category);
        Assert.InRange(guess.Sure, 0.5, 1);
    }

    [Fact]
    public void Guess_WordsInTheDescriptionOnly_Counts()
    {
        var guess = Learned().Guess(Paid(null, "PIZZERIA 12-03 4411"));

        Assert.Equal(Category.Leisure, guess!.Category);
    }

    [Fact]
    public void Guess_OnlyWordsThatMostCategoriesShare_GivesNothing() =>
        Assert.Null(Learned().Guess(Paid("Fietsenmaker Fantasie", "Betaalautomaat pas Teststad")));

    [Fact]
    public void Guess_NoKnownWord_GivesNothing() =>
        Assert.Null(Learned().Guess(Paid("Tuincentrum Nepblad")));

    [Fact]
    public void Guess_OneCategoryLearned_GivesNothing()
    {
        var classifier = CategoryClassifier.Learn([(Paid("Supermarkt Voorbeeld"), Category.Groceries)]);

        Assert.Null(classifier.Guess(Paid("Supermarkt Voorbeeld")));
    }

    [Fact]
    public void Guess_PaymentProcessorName_SaysNothing()
    {
        var classifier = CategoryClassifier.Learn(
        [
            (Paid("Mollie", "Boekhandel Fictie"), Category.Personal),
            (Paid("Treinreizen Fictief"), Category.Transport),
        ]);

        Assert.Null(classifier.Guess(Paid("Mollie", "Onbekende winkel")));
    }

    [Fact]
    public void Guess_OtherWordsOfAProcessorsPayeeName_SayNothing()
    {
        var classifier = CategoryClassifier.Learn(
        [
            (Paid("Stichting Mollie Payments", "Boekhandel Fictie"), Category.Personal),
            (Paid("Treinreizen Fictief"), Category.Transport),
        ]);

        Assert.Null(classifier.Guess(Paid("Stichting Mollie Payments", "Onbekende winkel")));
    }

    [Fact]
    public void Guess_ShopWordsOfAViaPayeeName_Count()
    {
        // A payee named "{shop} via {service}" teaches the shop's words, not the service's.
        var classifier = CategoryClassifier.Learn(
        [
            (Paid("Boekhandel Fictie via Mollie"), Category.Personal),
            (Paid("Boekhandel Fictie via Mollie"), Category.Personal),
            (Paid("Treinreizen Fictief"), Category.Transport),
        ]);

        var guess = classifier.Guess(Paid("Boekhandel Fictie via Mollie"));

        Assert.Equal(Category.Personal, guess!.Category);
    }
}
