namespace NetWorth.Lib;

/// <summary>The category tree after Nibud: three groups with their categories, in the order the screens show them.</summary>
public static class Categories
{
    /// <summary>Every category, in the order of the tree.</summary>
    public static readonly IReadOnlyList<Category> All = Enum.GetValues<Category>();

    public static IReadOnlyList<Category> Of(CategoryGroup group) => group switch
    {
        CategoryGroup.FixedCosts => [Category.Housing, Category.Energy, Category.Insurance, Category.Phone, Category.Tax],
        CategoryGroup.ReserveCosts => [Category.Holiday, Category.Personal, Category.Gifts],
        CategoryGroup.HouseholdCosts => [Category.Groceries, Category.Leisure, Category.Transport],
        _ => throw new ArgumentOutOfRangeException(nameof(group), group, "A group without categories."),
    };

    /// <summary>The group of a category, or null for income and own transfer, which sit outside the tree.</summary>
    public static CategoryGroup? GroupOf(Category category) => category switch
    {
        Category.Housing or Category.Energy or Category.Insurance or Category.Phone or Category.Tax => CategoryGroup.FixedCosts,
        Category.Holiday or Category.Personal or Category.Gifts => CategoryGroup.ReserveCosts,
        Category.Groceries or Category.Leisure or Category.Transport => CategoryGroup.HouseholdCosts,
        _ => null,
    };
}
