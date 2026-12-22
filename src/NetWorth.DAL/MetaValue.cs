namespace NetWorth.DAL;

/// <summary>A small fact about the database itself. The tests also use the table as a canary row.</summary>
public sealed class MetaValue
{
    public required string Key { get; set; }

    public required string Value { get; set; }
}
