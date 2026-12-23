namespace NetWorth.Lib;

/// <summary>A row with the key that detects it again and the hash of the content it saves.</summary>
public sealed record KeyedRow(RabobankRow Row, string DedupKey, string ContentHash);
