namespace NetWorth.Lib;

/// <summary>IBANs compared without their spaces and case, so the same account matches however a file writes it.</summary>
public static class Ibans
{
    public static string KeyOf(string iban) => iban.Replace(" ", "", StringComparison.Ordinal).ToUpperInvariant();
}
