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
    public void Of_WithAKeywordRule_IgnoresTheNumberOfSpaces()
    {
        var rules = new List<CategoryRule> { new(1, 1, RuleKind.Keyword, "Cryptobeurs Voorbeeld storting", Category.Moved) };

        var result = Categorizer.Of(Fields(description: "Cryptobeurs  Voorbeeld storting"), Household, rules, null, null);

        Assert.Equal(Category.Moved, result.Category);
    }

    [Fact]
    public void Of_WithANameRuleThatHoldsTheService_MatchesItsOwnPayee()
    {
        var rules = new List<CategoryRule> { new(1, 1, RuleKind.Name, "Winkel Voorbeeld via Klarna", Category.Leisure) };

        var result = Categorizer.Of(Fields(name: "Winkel Voorbeeld via Klarna"), Household, rules, null, null);

        Assert.Equal(Category.Leisure, result.Category);
    }

    [Theory]
    [InlineData(RuleKind.Name, "Winkel Voorbeeld via Klarna", "Winkel Voorbeeld")]
    [InlineData(RuleKind.Keyword, "Winkel  Voorbeeld 12345", "Winkel Voorbeeld")]
    public void Of_WithTwoRulesThatMatch_TheOneSavedLastWins(RuleKind kind, string older, string newer)
    {
        var rules = new List<CategoryRule> { new(1, 1, kind, older, Category.Leisure), new(2, 1, kind, newer, Category.Groceries) };

        var result = Categorizer.Of(Fields(name: "Winkel Voorbeeld via Klarna", description: "Winkel Voorbeeld 12345"), Household, rules, null, null);

        Assert.Equal(Category.Groceries, result.Category);
    }

    [Fact]
    public void Of_WithAnOldNameRuleOnAService_ANewerKeywordRuleWins()
    {
        // The name rule is older than PayPal's place on the list; a correction now makes a keyword rule.
        var old = new CategoryRule(1, 1, RuleKind.Name, "PayPal *Winkel Voorbeeld", Category.Leisure);
        var newer = new CategoryRule(2, 1, RuleKind.Keyword, "Abonnement Voorbeeld", Category.Groceries);
        var fields = Fields(name: "PayPal *Winkel Voorbeeld", description: "Abonnement Voorbeeld");

        Assert.Equal(Category.Leisure, Categorizer.Of(fields, Household, [old], null, null).Category);
        Assert.Equal(Category.Groceries, Categorizer.Of(fields, Household, [old, newer], null, null).Category);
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

    [Fact]
    public void Of_WithTwoShopsOnOneUnknownServicesIban_EachKeepsItsOwnCategory()
    {
        // The service is not one the app knows, so the IBAN keys the rule; the payee name keeps
        // the two shops apart.
        var rules = new List<CategoryRule>
        {
            new(1, 1, RuleKind.Iban, "NL00TEST0000000009", Category.Groceries, "Winkel Voorbeeld"),
            new(2, 1, RuleKind.Iban, "NL00TEST0000000009", Category.Leisure, "Kantoor Voorbeeld"),
        };

        var first = Categorizer.Of(Fields(iban: "NL00TEST0000000009", name: "Winkel Voorbeeld"), Household, rules, null, null);
        var second = Categorizer.Of(Fields(iban: "NL00TEST0000000009", name: "Kantoor Voorbeeld"), Household, rules, null, null);
        var third = Categorizer.Of(Fields(iban: "NL00TEST0000000009", name: "Derde Voorbeeld"), Household, rules, null, null);

        Assert.Equal(Category.Groceries, first.Category);
        Assert.Equal(Category.Leisure, second.Category);
        Assert.Null(third.Category);
    }

    [Fact]
    public void Of_WithARuleLearnedWithoutAName_ItMatchesOnlyPaymentsWithoutOne()
    {
        var rules = new List<CategoryRule> { new(1, 1, RuleKind.Iban, "NL00TEST0000000009", Category.Groceries, "") };

        var without = Categorizer.Of(Fields(iban: "NL00TEST0000000009"), Household, rules, null, null);
        var with = Categorizer.Of(Fields(iban: "NL00TEST0000000009", name: "Winkel Voorbeeld"), Household, rules, null, null);

        Assert.Equal(Category.Groceries, without.Category);
        Assert.Null(with.Category);
    }

    [Fact]
    public void Of_WithAnOldIbanRule_ItMatchesAsBefore()
    {
        // A rule from before the payee name existed has no name saved and catches every payment on
        // the IBAN, with or without a payee name.
        var rules = new List<CategoryRule> { new(1, 1, RuleKind.Iban, "NL00TEST0000000009", Category.Groceries) };

        var with = Categorizer.Of(Fields(iban: "NL00TEST0000000009", name: "Winkel Voorbeeld"), Household, rules, null, null);
        var without = Categorizer.Of(Fields(iban: "NL00TEST0000000009"), Household, rules, null, null);

        Assert.Equal(Category.Groceries, with.Category);
        Assert.Equal(Category.Groceries, without.Category);
    }

    [Fact]
    public void Of_WithANamedAndAnOldRuleOnTheSameIban_TheNamedRuleWins()
    {
        var rules = new List<CategoryRule>
        {
            new(1, 1, RuleKind.Iban, "NL00TEST0000000009", Category.Transport),
            new(2, 1, RuleKind.Iban, "NL00TEST0000000009", Category.Groceries, "Winkel Voorbeeld"),
        };

        var named = Categorizer.Of(Fields(iban: "NL00TEST0000000009", name: "Winkel Voorbeeld"), Household, rules, null, null);
        var other = Categorizer.Of(Fields(iban: "NL00TEST0000000009", name: "Kantoor Voorbeeld"), Household, rules, null, null);

        Assert.Equal(Category.Groceries, named.Category);
        Assert.Equal(Category.Transport, other.Category);
    }

    [Fact]
    public void Of_WithANameRuleOnTheShop_MatchesThePayeeWithAServiceSuffix()
    {
        // The rule keys on "Winkel Voorbeeld"; the next payment names the shop "via" the service,
        // with another order number in the description.
        var rules = new List<CategoryRule> { new(1, 1, RuleKind.Name, "Winkel Voorbeeld", Category.Groceries) };

        var via = Categorizer.Of(Fields(name: "Winkel Voorbeeld via Mollie", description: "order 123"), Household, rules, null, null);
        var by = Categorizer.Of(Fields(name: "Winkel Voorbeeld by Buckaroo", description: "order 456"), Household, rules, null, null);
        var plain = Categorizer.Of(Fields(name: "Winkel Voorbeeld"), Household, rules, null, null);
        var other = Categorizer.Of(Fields(name: "Kantoor Voorbeeld via Mollie", description: "order 789"), Household, rules, null, null);

        Assert.Equal(Category.Groceries, via.Category);
        Assert.Equal(Category.Groceries, by.Category);
        Assert.Equal(Category.Groceries, plain.Category);
        Assert.Null(other.Category);
    }
}
