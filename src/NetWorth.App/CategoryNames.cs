using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>The words for the categories, the groups and the why of a row. The fixed-costs group reuses the screen's own name.</summary>
public static class CategoryNames
{
    public static string Of(Texts texts, Category category) => category switch
    {
        Category.Housing => texts.CategoryHousing,
        Category.Energy => texts.CategoryEnergy,
        Category.Insurance => texts.CategoryInsurance,
        Category.Phone => texts.CategoryPhone,
        Category.Tax => texts.CategoryTax,
        Category.Holiday => texts.CategoryHoliday,
        Category.Personal => texts.CategoryPersonal,
        Category.Gifts => texts.CategoryGifts,
        Category.Groceries => texts.CategoryGroceries,
        Category.Leisure => texts.CategoryLeisure,
        Category.Transport => texts.CategoryTransport,
        Category.Income => texts.CategoryIncome,
        Category.OwnTransfer => texts.CategoryOwnTransfer,
        Category.Moved => texts.CategoryMoved,
        _ => throw new ArgumentOutOfRangeException(nameof(category), category, "A category without a name."),
    };

    public static string Of(Texts texts, CategoryGroup group) => group switch
    {
        CategoryGroup.FixedCosts => texts.FixedCosts,
        CategoryGroup.ReserveCosts => texts.GroupReserveCosts,
        CategoryGroup.HouseholdCosts => texts.GroupHouseholdCosts,
        _ => throw new ArgumentOutOfRangeException(nameof(group), group, "A group without a name."),
    };

    public static string WhyOf(Texts texts, CategoryWhy why) => why switch
    {
        CategoryWhy.OwnTransfer => texts.CategoryOwnTransfer,
        CategoryWhy.Manual => texts.WhyManual,
        CategoryWhy.Saved => texts.WhySaved,
        CategoryWhy.RuleCreditorId => texts.WhyRuleCreditorId,
        CategoryWhy.RuleIban => texts.WhyRuleIban,
        CategoryWhy.RuleName => texts.WhyRuleName,
        CategoryWhy.RuleKeyword => texts.WhyRuleKeyword,
        CategoryWhy.Suggested => texts.WhySuggested,
        _ => throw new ArgumentOutOfRangeException(nameof(why), why, "A why without a name."),
    };
}
