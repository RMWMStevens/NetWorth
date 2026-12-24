using NetWorth.Lib;

namespace NetWorth.Tests;

/// <summary>The key a correction "always for this payee" saves: the most specific field, and never a processor's IBAN.</summary>
public sealed class RuleKeyTests
{
    [Fact]
    public void For_WithEveryField_KeysOnTheCreditorId()
    {
        var key = RuleKey.For(new PaymentFields("NL00TEST0000000005", "Winkel Voorbeeld", "NL00ZZZ012345670000", "Boodschappen"));

        Assert.Equal(new RuleKeyMatch(RuleKind.CreditorId, "NL00ZZZ012345670000"), key);
    }

    [Fact]
    public void For_WithoutACreditorId_KeysOnTheIban()
    {
        var key = RuleKey.For(new PaymentFields("NL00TEST0000000005", "Winkel Voorbeeld", null, "Boodschappen"));

        Assert.Equal(new RuleKeyMatch(RuleKind.Iban, "NL00TEST0000000005"), key);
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
}
