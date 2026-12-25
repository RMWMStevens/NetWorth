using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>
/// The text an error gets: translated for the cases the app knows, otherwise the raw message under
/// a translated first line.
/// </summary>
internal static class ErrorText
{
    public static string For(Texts texts, Exception error) => error switch
    {
        KnownErrorException known => ForKind(texts, known),
        WrongRecoveryKeyException => texts.WrongKey,
        _ => Fallback(texts, error),
    };

    private static string ForKind(Texts texts, KnownErrorException known) => known.Kind switch
    {
        ErrorKind.NotABackup => texts.NotABackup,
        ErrorKind.DatabaseExists => texts.DatabaseExists,
        ErrorKind.DatabaseNewerThanApp => texts.DatabaseNewerThanApp,
        ErrorKind.InsideGitFolder => texts.InsideGitFolder,
        ErrorKind.InsideStackFolder => texts.InsideStackFolder,
        ErrorKind.NotARabobankCsv => texts.NotARabobankCsv,
        ErrorKind.NotATradeRepublicCsv => texts.NotATradeRepublicCsv,
        // The line says how many columns are missing; the (i) on the Import screen names them.
        // Items is optional on the exception, so a throw site that forgets it counts as zero.
        ErrorKind.MissingColumns => string.Format(texts.MissingColumns, known.Items?.Count ?? 0),
        _ => Fallback(texts, known),
    };

    /// <summary>The text behind the (i) of an error line, when the error names missing columns.</summary>
    public static string? More(Texts texts, Exception? error) =>
        error is KnownErrorException { Kind: ErrorKind.MissingColumns, Items: { } items }
            ? string.Format(texts.MissingColumnsMore, string.Join(", ", items))
            : null;

    private static string Fallback(Texts texts, Exception error) => $"{texts.ErrorUnexpected}\n{error.Message}";
}
