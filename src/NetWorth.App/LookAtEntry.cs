namespace NetWorth.App;

/// <summary>One entry of "To look at" after an import: what needs you, and what to do about it.</summary>
public sealed class LookAtEntry
{
    private readonly Func<Texts> _texts;

    public LookAtEntry(Func<Texts> texts) => _texts = texts;

    public Texts Texts => _texts();

    public required string Title { get; init; }

    public required string Detail { get; init; }

    /// <summary>The button that does what the entry asks, null when there is nothing to press.</summary>
    public string? ActionText { get; init; }

    /// <summary>The account the action opens under Household, when the action is about one.</summary>
    public long? AccountId { get; init; }

    public bool HasAction => ActionText is not null;

    /// <summary>The text behind the (i) of the detail, when the reason has more to say.</summary>
    public string? More { get; init; }

    /// <summary>What the (i) is about, for its name.</summary>
    public string? MoreAbout { get; init; }
}
