using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>The name of an account owner in the words of the current language.</summary>
public static class OwnerName
{
    /// <summary>Returns the owner's name in the words of the given texts. An extension method, so a
    /// row with its own OwnerName property does not shadow the type name.</summary>
    public static string NameIn(this AccountOwner owner, Texts texts) => owner switch
    {
        AccountOwner.Me => texts.OwnerMe,
        AccountOwner.Partner => texts.OwnerPartner,
        AccountOwner.Both => texts.OwnerBoth,
        _ => throw new ArgumentOutOfRangeException(nameof(owner), owner, "An owner without a name."),
    };
}
