namespace NetWorth.Lib;

/// <summary>A category the classifier guessed, and how sure it is, from 0 to 1.</summary>
public sealed record CategoryGuess(Category Category, double Sure);
