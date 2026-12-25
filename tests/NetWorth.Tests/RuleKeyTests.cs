using NetWorth.Lib;

namespace NetWorth.Tests;

/// <summary>The key a correction "always for this payee" saves: the most specific field, and never a processor's IBAN.</summary>
public sealed class RuleKeyTests
{
    [Fact]
    public void For_WithEveryField_KeysOnTheCreditorIdWithThePayeeName()
    {
        var key = RuleKey.For(new PaymentFields("NL00TEST0000000005", "Winkel Voorbeeld", "NL00ZZZ012345670000", "Boodschappen"));

        Assert.Equal(new RuleKeyMatch(RuleKind.CreditorId, "NL00ZZZ012345670000", "Winkel Voorbeeld"), key);
    }

    [Fact]
    public void For_WithoutACreditorId_KeysOnTheIbanWithThePayeeName()
    {
        var key = RuleKey.For(new PaymentFields("NL00TEST0000000005", "Winkel Voorbeeld", null, "Boodschappen"));

        Assert.Equal(new RuleKeyMatch(RuleKind.Iban, "NL00TEST0000000005", "Winkel Voorbeeld"), key);
    }

    [Fact]
    public void For_WithoutAPayeeName_KeysOnTheIbanWithAnEmptyName()
    {
        var key = RuleKey.For(new PaymentFields("NL00TEST0000000005", null, null, "Boodschappen"));

        Assert.Equal(new RuleKeyMatch(RuleKind.Iban, "NL00TEST0000000005", ""), key);
    }

    [Fact]
    public void For_WithoutAnIban_KeysOnTheName()
    {
        var key = RuleKey.For(new PaymentFields(null, "Winkel Voorbeeld", null, "Boodschappen"));

        Assert.Equal(new RuleKeyMatch(RuleKind.Name, "Winkel Voorbeeld"), key);
    }

    [Fact]
    public void For_WithOnlyADescription_KeysOnTheDescriptionAsAKeyword()
    {
        var key = RuleKey.For(new PaymentFields(null, null, null, "Boodschappen bij de winkel"));

        Assert.Equal(new RuleKeyMatch(RuleKind.Keyword, "Boodschappen bij de winkel"), key);
    }

    [Fact]
    public void For_WithNothing_HasNoKey()
    {
        Assert.Null(RuleKey.For(new PaymentFields(null, null, null, null)));
    }

    [Fact]
    public void For_OnAProcessorPayment_KeysOnTheShopNameNotTheIban()
    {
        // The description names the processor; the counterparty name is the shop.
        var fields = new PaymentFields("NL00TEST0000000009", "Webwinkel Alles", null, "iDEAL via Mollie, order 123");

        Assert.True(RuleKey.IsProcessorPayment(fields));
        Assert.Equal(new RuleKeyMatch(RuleKind.Name, "Webwinkel Alles"), RuleKey.For(fields));
    }

    [Fact]
    public void For_OnAProcessorPaymentWithACreditorId_KeysOnTheShopNameNotTheCreditorId()
    {
        // A direct debit collected under the processor's own creditor ID would put all its shops in
        // one category.
        var fields = new PaymentFields("NL00TEST0000000009", "Webwinkel Alles", "NL00ZZZ012345670000", "iDEAL via Mollie, order 123");

        Assert.Equal(new RuleKeyMatch(RuleKind.Name, "Webwinkel Alles"), RuleKey.For(fields));
    }

    [Fact]
    public void For_OnAPaymentNamedShopViaAService_KeysOnTheShop()
    {
        var via = new PaymentFields("NL00TEST0000000009", "Webwinkel Alles via Mollie", null, "order 123");
        var by = new PaymentFields("NL00TEST0000000009", "Webwinkel Alles by Buckaroo", null, "order 456");

        Assert.Equal(new RuleKeyMatch(RuleKind.Name, "Webwinkel Alles"), RuleKey.For(via));
        Assert.Equal(new RuleKeyMatch(RuleKind.Name, "Webwinkel Alles"), RuleKey.For(by));
    }

    [Fact]
    public void For_OnAProcessorPaymentWhoseNameIsTheProcessor_KeysOnTheDescription()
    {
        var fields = new PaymentFields("NL00TEST0000000009", "Mollie", null, "iDEAL via Mollie, order 123");

        Assert.Equal(new RuleKeyMatch(RuleKind.Keyword, "iDEAL via Mollie, order 123"), RuleKey.For(fields));
    }

    [Fact]
    public void For_OnAProcessorPaymentWithoutANameOrDescription_HasNoKey()
    {
        var fields = new PaymentFields("NL00TEST0000000009", "Adyen", null, null);

        Assert.Null(RuleKey.For(fields));
    }

    [Fact]
    public void IsProcessorPayment_WithAnOrdinaryPayee_IsFalse()
    {
        Assert.False(RuleKey.IsProcessorPayment(new PaymentFields("NL00TEST0000000005", "Winkel Voorbeeld", null, "Boodschappen")));
    }

    [Fact]
    public void ContainsProcessor_MatchesAWholeWordOnly()
    {
        Assert.True(RuleKey.ContainsProcessor("Stichting Mollie Payments"));
        Assert.True(RuleKey.ContainsProcessor("Stichting PAY.nl"));
        Assert.True(RuleKey.ContainsProcessor("AAB INZ TIKKIE"));
        Assert.True(RuleKey.ContainsProcessor("Betaald via Online Payment Platform"));
        Assert.False(RuleKey.ContainsProcessor("Stripes"));
        Assert.False(RuleKey.ContainsProcessor("Winkel Voorbeeld"));
    }

    [Fact]
    public void KeywordDefault_TakesTheLongestRunWithoutDigitsOrAServiceName()
    {
        Assert.Equal("Cryptobeurs Voorbeeld storting", RuleKey.KeywordDefault("84120077 Cryptobeurs Voorbeeld storting 9F2C"));
        Assert.Equal("iDEAL via", RuleKey.KeywordDefault("iDEAL via Mollie, order 123"));
        // A service's name of several words is left out too.
        Assert.Equal("Winkel Voorbeeld", RuleKey.KeywordDefault("Online  Payment Platform 8412 Winkel Voorbeeld"));
        Assert.Equal("Winkel Voorbeeld", RuleKey.KeywordDefault("Online Payment Platform Winkel Voorbeeld"));
        Assert.Equal("", RuleKey.KeywordDefault("123 456"));
        Assert.Equal("", RuleKey.KeywordDefault(null));
    }

    [Fact]
    public void KeywordIsUsable_NeedsThreeLettersOrDigitsAndAPlaceInTheDescription()
    {
        Assert.True(RuleKey.KeywordIsUsable("Cryptobeurs Voorbeeld", "84120077 Cryptobeurs Voorbeeld storting 9F2C"));
        Assert.False(RuleKey.KeywordIsUsable("ab", "84120077 ab storting"));
        Assert.False(RuleKey.KeywordIsUsable("Cryptobeurs", "84120077 andere winkel storting"));
        Assert.False(RuleKey.KeywordIsUsable(null, "84120077 Cryptobeurs storting"));
        Assert.False(RuleKey.KeywordIsUsable("Cryptobeurs", null));
    }

    [Fact]
    public void IsSame_WithAnAccentedName_IgnoresTheCase()
    {
        Assert.True(RuleKey.IsSame(RuleKind.Name, "Café Voorbeeld", "CAFÉ VOORBEELD"));
        Assert.False(RuleKey.IsSame(RuleKind.Name, "Café Voorbeeld", "Café Andere"));
    }

    [Fact]
    public void IsSame_WithAnIban_IgnoresSpacesAndCase()
    {
        Assert.True(RuleKey.IsSame(RuleKind.Iban, "NL00 TEST 0000 0000 05", "nl00test0000000005"));
        Assert.False(RuleKey.IsSame(RuleKind.Iban, "NL00TEST0000000005", "NL00TEST0000000009"));
    }

    [Fact]
    public void IsSamePayee_DistinguishesNullFromAnEmptyName()
    {
        Assert.True(RuleKey.IsSamePayee(null, null));
        Assert.True(RuleKey.IsSamePayee("Winkel Voorbeeld", "WINKEL VOORBEELD"));
        Assert.False(RuleKey.IsSamePayee(null, ""));
        Assert.False(RuleKey.IsSamePayee("", null));
        Assert.False(RuleKey.IsSamePayee("Winkel Voorbeeld", "Winkel Andere"));
    }
}
