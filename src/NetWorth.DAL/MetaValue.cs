namespace NetWorth.DAL;

/// <summary>A small fact about the database itself, such as its schema version.</summary>
public sealed class MetaValue
{
    public required string Key { get; set; }

    public required string Value { get; set; }
}
