namespace NetWorth.DAL;

/// <summary>The recovery key does not fit this data: a wrong key, or a damaged file.</summary>
public sealed class WrongRecoveryKeyException(string message) : Exception(message);
