using System.Globalization;
using System.Text.RegularExpressions;

namespace NetWorth.Lib;

/// <summary>
/// An amount as a person types it, in the Dutch notation: 412000, 412.000 or 412.000,50, with or
/// without a euro sign. A dot that does not group thousands is refused, so 1234.50 is not read as
/// 123450.
/// </summary>
public static partial class AmountInput
{
    public static bool TryParse(string? text, out long cents)
    {
        cents = 0;
        var match = Amount().Match((text ?? "").Replace("€", "", StringComparison.Ordinal).Trim());
        if (!match.Success)
        {
            return false;
        }

        var euros = long.Parse(match.Groups["euros"].Value.Replace(".", "", StringComparison.Ordinal), CultureInfo.InvariantCulture);
        var rest = match.Groups["cents"].Value;
        cents = (euros * 100) + (rest.Length == 0 ? 0 : long.Parse(rest.PadRight(2, '0'), CultureInfo.InvariantCulture));
        return true;
    }

    // At most 12 digits of euros, so the cents cannot overflow.
    [GeneratedRegex(@"^(?<euros>[0-9]{1,12}|[0-9]{1,3}(\.[0-9]{3}){1,3})(,(?<cents>[0-9]{1,2}))?$")]
    private static partial Regex Amount();
}
