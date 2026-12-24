namespace NetWorth.Lib;

/// <summary>The category of a payment and the step that gave it; both null when nothing matches yet.</summary>
public sealed record Categorization(Category? Category, CategoryWhy? Why);
