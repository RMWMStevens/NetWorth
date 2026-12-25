namespace NetWorth.Lib;

/// <summary>
/// An error with a known cause, so the app can show a translated text instead of the raw message.
/// The message stays for logs and tests.
/// </summary>
public sealed class KnownErrorException(ErrorKind kind, string message, IReadOnlyList<string>? items = null) : Exception(message)
{
    public ErrorKind Kind { get; } = kind;

    /// <summary>The things the error is about, such as the names of missing columns; null for other kinds.</summary>
    public IReadOnlyList<string>? Items { get; } = items;
}
