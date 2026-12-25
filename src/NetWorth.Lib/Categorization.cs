namespace NetWorth.Lib;

/// <summary>
/// The category of a payment and the step that gave it; both null when nothing matches yet.
/// <paramref name="Sure"/> is set for a suggestion only, from 0 to 1. <paramref name="MatchedRuleKey"/>
/// is the key of the learned rule that gave the category, so a screen can name what the rule words
/// say; null for every other step.
/// </summary>
public sealed record Categorization(Category? Category, CategoryWhy? Why, double? Sure = null, string? MatchedRuleKey = null);
