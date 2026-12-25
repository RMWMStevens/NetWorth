using NetWorth.App;
using NetWorth.Lib;

namespace NetWorth.Tests;

/// <summary>R18 for the categories: every category, group and why has a name in both languages, and the tree covers every category once.</summary>
public sealed class CategoryNamesTests
{
    [Fact]
    public void Of_EveryCategory_HasANameInBothLanguages()
    {
        foreach (var language in Enum.GetValues<Language>())
        {
            var texts = Texts.For(language);
            foreach (var category in Enum.GetValues<Category>())
            {
                Assert.False(string.IsNullOrWhiteSpace(CategoryNames.Of(texts, category)), $"{category} in {language}");
            }
        }
    }

    [Fact]
    public void Of_EveryGroupAndWhy_HasANameInBothLanguages()
    {
        foreach (var language in Enum.GetValues<Language>())
        {
            var texts = Texts.For(language);
            foreach (var group in Enum.GetValues<CategoryGroup>())
            {
                Assert.False(string.IsNullOrWhiteSpace(CategoryNames.Of(texts, group)), $"{group} in {language}");
            }

            foreach (var why in Enum.GetValues<CategoryWhy>())
            {
                Assert.False(string.IsNullOrWhiteSpace(CategoryNames.WhyOf(texts, why)), $"{why} in {language}");
            }
        }
    }

    [Fact]
    public void Tree_EveryCategory_SitsInExactlyOneGroupOrOutsideTheTree()
    {
        var grouped = Enum.GetValues<CategoryGroup>().SelectMany(Categories.Of).ToList();

        Assert.Equal(Enum.GetValues<Category>().Length, grouped.Count + 3);
        Assert.Equal(grouped.Count, grouped.Distinct().Count());
        foreach (var category in grouped)
        {
            Assert.NotNull(Categories.GroupOf(category));
        }

        Assert.Null(Categories.GroupOf(Category.Income));
        Assert.Null(Categories.GroupOf(Category.OwnTransfer));
        Assert.Null(Categories.GroupOf(Category.Moved));
    }
}
