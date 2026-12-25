using NetWorth.App;
using NetWorth.Lib;

namespace NetWorth.Tests;

/// <summary>R1: a text in sight is at most 80 characters; only the text behind an (i) may run longer.</summary>
public sealed class TextsTests
{
    [Theory]
    [InlineData(Language.English)]
    [InlineData(Language.Dutch)]
    public void Texts_InSight_AreAtMost80Characters(Language language)
    {
        var texts = Texts.For(language);
        foreach (var property in typeof(Texts).GetProperties())
        {
            if (property.PropertyType != typeof(string) || property.Name.EndsWith("More", StringComparison.Ordinal))
            {
                continue;
            }

            var text = (string?)property.GetValue(texts);
            Assert.True(text is null || text.Length <= 80, $"{language}.{property.Name} has {text?.Length} characters: {text}");
        }
    }
}
