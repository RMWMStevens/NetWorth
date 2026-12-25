namespace NetWorth.App;

/// <summary>One line of the split table: what it says, and the value per person. A heading line starts one way to split.</summary>
public sealed record SharedRow(string Label, string Mine, string Partner, bool IsHeading = false);
