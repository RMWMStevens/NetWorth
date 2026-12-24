using NetWorth.Lib;

namespace NetWorth.Tests;

/// <summary>The order of R11: own transfer, the manual choice, then the learned rules from the most specific key to the least.</summary>
public sealed class CategorizerTests
{
    private static readonly HashSet<string> Household = [Ibans.KeyOf("NL00TEST0000000001"), Ibans.KeyOf("NL00TEST0000000002")];

    private static PaymentFields Fields(string? iban = null, string? name = null, string? creditorId = null, string? description = null) =>
        new(iban, name, creditorId, description);

    [Fact]
    public void Of_WithACounterpartyIbanOfTheHousehold_IsAnOwnTransfer()
    {
        var rules = new List<CategoryRule> { new(1, 1, RuleKind.Name, "Werkgever Voorbeeld BV", Category.Income) };

        var result = Categorizer.Of(Fields(iban: "NL00 TEST 0000 0000 02", name: "Werkgever Voorbeeld BV"), Household, rules, Category.Groceries, null);

        Assert.Equal(Category.OwnTransfer, result.Category);
        Assert.Equal(CategoryWhy.OwnTransfer, result.Why);
    }

    [Fact]
    public void Of_WithAManualChoice_TheChoiceWinsOverTheRules()
    {
        var rules = new List<CategoryRule> { new(1, 1, RuleKind.Name, "Winkel Voorbeeld", Category.Groceries) };

        var result = Categorizer.Of(Fields(name: "Winkel Voorbeeld"), Household, rules, Category.Transport, null);

        Assert.Equal(Category.Transport, result.Category);
        Assert.Equal(CategoryWhy.Manual, result.Why);
    }

    [Fact]
    public void Of_WithSeveralMatchingRules_TheMostSpecificKeyWins()
    {
        var rules = new List<CategoryRule>
        {
            new(1, 1, RuleKind.Keyword, "boodschappen", Category.Groceries),
            new(2, 1, RuleKind.Name, "Winkel Voorbeeld", Category.Leisure),
            new(3, 1, RuleKind.Iban, "NL00TEST0000000005", Category.Transport),
            new(4, 1, RuleKind.CreditorId, "NL00ZZZ012345670000", Category.Insurance),
        };
        var fields = Fields(iban: "NL00TEST0000000005", name: "Winkel Voorbeeld", creditorId: "NL00ZZZ012345670000", description: "Boodschappen bij de winkel");

        var result = Categorizer.Of(fields, Household, rules, null, null);

        Assert.Equal(Category.Insurance, result.Category);
        Assert.Equal(CategoryWhy.RuleCreditorId, result.Why);
    }

    [Fact]
    public void Of_WithoutACreditorId_TheIbanRuleWinsOverTheNameRule()
    {
        var rules = new List<CategoryRule>
        {
            new(1, 1, RuleKind.Name, "Winkel Voorbeeld", Category.Leisure),
            new(2, 1, RuleKind.Iban, "NL00TEST0000000005", Category.Transport),
        };

        var result = Categorizer.Of(Fields(iban: "nl00test0000000005", name: "Winkel Voorbeeld"), Household, rules, null, null);

        Assert.Equal(Category.Transport, result.Category);
        Assert.Equal(CategoryWhy.RuleIban, result.Why);
    }

    [Fact]
    public void Of_WithAKeywordRule_MatchesTheDescriptionWithoutRegardToCase()
    {
        var rules = new List<CategoryRule> { new(1, 1, RuleKind.Keyword, "BOODSCHAPPEN", Category.Groceries) };

        var result = Categorizer.Of(Fields(description: "Boodschappen bij de winkel"), Household, rules, null, null);

        Assert.Equal(Category.Groceries, result.Category);
        Assert.Equal(CategoryWhy.RuleKeyword, result.Why);
    }

    [Fact]
    public void Of_WithAnIbanRule_AProcessorPaymentSkipsIt()
    {
        // The IBAN rule was made from a payment whose texts do not name the processor; it may not
        // catch every shop the processor serves.
        var rules = new List<CategoryRule>
        {
            new(1, 1, RuleKind.Iban, "NL00TEST0000000009", Category.Transport),
            new(2, 1, RuleKind.Name, "Webwinkel Alles", Category.Groceries),
        };
        var fields = Fields(iban: "NL00TEST0000000009", name: "Webwinkel Alles", description: "iDEAL via Mollie, order 123");

        var result = Categorizer.Of(fields, Household, rules, null, null);

        Assert.Equal(Category.Groceries, result.Category);
        Assert.Equal(CategoryWhy.RuleName, result.Why);
    }

    [Fact]
    public void Of_WithACreditorIdRule_AProcessorPaymentSkipsIt()
    {
        var rules = new List<CategoryRule>
        {
            new(1, 1, RuleKind.CreditorId, "NL00ZZZ012345670000", Category.Insurance),
            new(2, 1, RuleKind.Name, "Webwinkel Alles", Category.Groceries),
        };
        var fields = Fields(name: "Webwinkel Alles", creditorId: "NL00ZZZ012345670000", description: "Incasso via Mollie");

        var result = Categorizer.Of(fields, Household, rules, null, null);

        Assert.Equal(Category.Groceries, result.Category);
        Assert.Equal(CategoryWhy.RuleName, result.Why);
    }

    [Fact]
    public void Of_WithASavedCategory_UsesItWhenNothingElseMatches()
    {
        var result = Categorizer.Of(Fields(name: "Winkel Voorbeeld"), Household, [], null, Category.Groceries);

        Assert.Equal(Category.Groceries, result.Category);
        Assert.Equal(CategoryWhy.Saved, result.Why);
    }

    [Fact]
    public void Of_WithAManualChoice_TheChoiceWinsOverTheSavedCategory()
    {
        var result = Categorizer.Of(Fields(name: "Winkel Voorbeeld"), Household, [], Category.Transport, Category.Groceries);

        Assert.Equal(Category.Transport, result.Category);
        Assert.Equal(CategoryWhy.Manual, result.Why);
    }

    [Fact]
    public void Of_WithASavedCategory_ItWinsOverAMatchingRule()
    {
        // At the level that hides the texts a new rule may not re-categorize the row.
        var rules = new List<CategoryRule> { new(1, 1, RuleKind.Name, "Winkel Voorbeeld", Category.Leisure) };

        var result = Categorizer.Of(Fields(name: "Winkel Voorbeeld"), Household, rules, null, Category.Groceries);

        Assert.Equal(Category.Groceries, result.Category);
        Assert.Equal(CategoryWhy.Saved, result.Why);
    }

    [Fact]
    public void Of_WithAnOwnTransferOnRead_ItWinsOverTheSavedCategory()
    {
        var result = Categorizer.Of(Fields(iban: "NL00TEST0000000002"), Household, [], null, Category.Groceries);

        Assert.Equal(Category.OwnTransfer, result.Category);
        Assert.Equal(CategoryWhy.OwnTransfer, result.Why);
    }

    [Fact]
    public void Of_WithNothingMatching_HasNoCategory()
    {
        var result = Categorizer.Of(Fields(name: "Iemand Voorbeeld"), Household, [], null, null);

        Assert.Null(result.Category);
        Assert.Null(result.Why);
    }
}
