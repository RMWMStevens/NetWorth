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
        KnownErrorException known => ForKind(texts, known.Kind, error),
        WrongRecoveryKeyException => texts.WrongKey,
        _ => Fallback(texts, error),
    };

    private static string ForKind(Texts texts, ErrorKind kind, Exception error) => kind switch
    {
        ErrorKind.NotABackup => texts.NotABackup,
        ErrorKind.DatabaseExists => texts.DatabaseExists,
        ErrorKind.DatabaseNewerThanApp => texts.DatabaseNewerThanApp,
        ErrorKind.InsideGitFolder => texts.InsideGitFolder,
        ErrorKind.InsideStackFolder => texts.InsideStackFolder,
        ErrorKind.NotARabobankCsv => texts.NotARabobankCsv,
        _ => Fallback(texts, error),
    };

    private static string Fallback(Texts texts, Exception error) => $"{texts.ErrorUnexpected}\n{error.Message}";
}
