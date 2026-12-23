namespace NetWorth.Lib;

/// <summary>
/// Decodes Windows-1252 without a package: the bytes 0x00-0x7F and 0xA0-0xFF are Latin-1, and the
/// 32 bytes in between have their own table. The five positions Windows leaves undefined keep
/// their control code, like Latin-1.
/// </summary>
internal static class Windows1252
{
    private static readonly char[] High =
    [
        '\u20AC', '\u0081', '\u201A', '\u0192', '\u201E', '\u2026', '\u2020', '\u2021',
        '\u02C6', '\u2030', '\u0160', '\u2039', '\u0152', '\u008D', '\u017D', '\u008F',
        '\u0090', '\u2018', '\u2019', '\u201C', '\u201D', '\u2022', '\u2013', '\u2014',
        '\u02DC', '\u2122', '\u0161', '\u203A', '\u0153', '\u009D', '\u017E', '\u0178',
    ];

    public static string GetString(byte[] bytes)
    {
        var chars = new char[bytes.Length];
        for (var index = 0; index < bytes.Length; index++)
        {
            var b = bytes[index];
            chars[index] = b < 0x80 || b >= 0xA0 ? (char)b : High[b - 0x80];
        }

        return new string(chars);
    }
}
