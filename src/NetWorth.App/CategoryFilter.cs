using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>The category filter: everything, one Nibud group, or one category.</summary>
public sealed record CategoryFilter(CategoryGroup? Group, Category? Category)
{
    public static readonly CategoryFilter All = new(null, null);

    /// <summary>Whether the filter shows a category; null is a payment without one.</summary>
    public bool Matches(Category? category)
    {
        if (Group is { } group)
        {
            return category is { } picked && Categories.GroupOf(picked) == group;
        }

        return Category is null || category == Category;
    }
}
