namespace NetWorth.Lib;

/// <summary>The errors the app can explain in the user's own language. The App maps each kind to a text.</summary>
public enum ErrorKind
{
    NotABackup,
    DatabaseExists,
    DatabaseNewerThanApp,
    InsideGitFolder,
    InsideStackFolder,
    NotARabobankCsv,
    MissingColumns,
    NotATradeRepublicCsv,
}
