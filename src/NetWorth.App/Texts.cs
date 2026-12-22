using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>
/// Every text the window shows. The constructor takes them all, so a text cannot be added in one
/// language only.
/// </summary>
public sealed record Texts(
    string Overview,
    string Spending,
    string FixedCosts,
    string Transactions,
    string Import,
    string SharedAccount,
    string Values,
    string Household,
    string Screens,
    string Language,
    string NotBuiltYet,
    string Stopped)
{
    private static readonly Texts English = new(
        Overview: "Overview",
        Spending: "Spending",
        FixedCosts: "Fixed costs",
        Transactions: "Transactions",
        Import: "Import",
        SharedAccount: "Shared account",
        Values: "Values, 1 January",
        Household: "Household",
        Screens: "Screens",
        Language: "Language",
        NotBuiltYet: "This screen comes in a later version.",
        Stopped: "NetWorth cannot go on. Fix what the line below says, then start it again.");

    private static readonly Texts Dutch = new(
        Overview: "Overzicht",
        Spending: "Uitgaven",
        FixedCosts: "Vaste lasten",
        Transactions: "Transacties",
        Import: "Importeren",
        SharedAccount: "Gezamenlijk",
        Values: "Waarden, 1 januari",
        Household: "Huishouden",
        Screens: "Schermen",
        Language: "Taal",
        NotBuiltYet: "Dit scherm komt in een latere versie.",
        Stopped: "NetWorth kan niet verder. Los op wat hieronder staat en start de app opnieuw.");

    public static Texts For(Language language) => language == Lib.Language.Dutch ? Dutch : English;
}
