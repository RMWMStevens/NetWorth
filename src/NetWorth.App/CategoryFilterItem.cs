using Avalonia;
using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>One line of the category filter: a group, a category under its group, or a category outside the tree.</summary>
public sealed record CategoryFilterItem(string Name, Thickness Indent, CategoryFilter Filter);
