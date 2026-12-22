namespace NetWorth.Lib;

/// <summary>
/// An error with a known cause, so the app can show a translated text instead of the raw message.
/// The message stays for logs and tests.
/// </summary>
public sealed class KnownErrorException(ErrorKind kind, string message) : Exception(message)
{
    public ErrorKind Kind { get; } = kind;
}
