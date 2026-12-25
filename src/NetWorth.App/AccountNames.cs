using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>How every screen names an account. The IBAN itself shows only on Household and at import.</summary>
internal static class AccountNames
{
    /// <summary>
    /// The given name, else the default one, with the currency when it is not euros: two currencies
    /// under one IBAN would otherwise read the same.
    /// </summary>
    public static string DisplayName(this Account account)
    {
        var name = account.Name ?? Default(account.Bank, account.Iban);
        return account.Currency == "EUR" ? name : $"{name} ({account.Currency})";
    }

    /// <summary>
    /// The bank and the last four characters of the IBAN. A Trade Republic account has no IBAN of
    /// its own here: the importer's "Trade Republic", "Trade Republic 2" is its name.
    /// </summary>
    public static string Default(Bank bank, string iban)
    {
        if (bank == Bank.TradeRepublic)
        {
            return iban;
        }

        var key = Ibans.KeyOf(iban);
        return $"{NameOf(bank)} ··{key[Math.Max(0, key.Length - 4)..]}";
    }

    public static string NameOf(Bank bank) => bank switch
    {
        Bank.Rabobank => "Rabobank",
        Bank.TradeRepublic => "Trade Republic",
        _ => throw new ArgumentOutOfRangeException(nameof(bank), bank, "A bank without a name."),
    };
}
