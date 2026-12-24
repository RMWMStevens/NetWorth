using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>The category filter: everything, one Nibud group, or one category.</summary>
public sealed record CategoryFilter(CategoryGroup? Group, Category? Category)
{
    public static readonly CategoryFilter All = new(null, null);
}
