using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>How every screen names an account. The IBAN itself shows only on Household and at import.</summary>
internal static class AccountNames
{
    /// <summary>The given name, else the bank and the last four characters of the IBAN.</summary>
    public static string DisplayName(this Account account) =>
        account.Name ?? Default(account.Bank, account.Iban);

    public static string Default(Bank bank, string iban)
    {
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
