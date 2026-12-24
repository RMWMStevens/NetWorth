using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>The name of an account owner in the words of the current language.</summary>
public static class OwnerNames
{
    public static string Of(AccountOwner owner, Texts texts) => owner switch
    {
        AccountOwner.Me => texts.OwnerMe,
        AccountOwner.Partner => texts.OwnerPartner,
        AccountOwner.Both => texts.OwnerBoth,
        _ => throw new ArgumentOutOfRangeException(nameof(owner), owner, "An owner without a name."),
    };
}
