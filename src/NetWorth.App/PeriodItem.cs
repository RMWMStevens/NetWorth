namespace NetWorth.App;

/// <summary>A line of the period list: "All" also says since when.</summary>
public sealed record PeriodItem(string Name, string? Since)
{
    /// <summary>What a screen reader says for the line.</summary>
    public override string ToString() => Since is null ? Name : $"{Name}, {Since}";
}
