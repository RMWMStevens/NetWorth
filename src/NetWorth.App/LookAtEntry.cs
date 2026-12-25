using System.ComponentModel;

namespace NetWorth.App;

/// <summary>
/// One entry of "To look at" after an import: what needs you, and what to do about it. The texts
/// are read from the current language on every call, so a language switch re-reads them in place
/// and an open (i) stays open.
/// </summary>
public sealed class LookAtEntry : INotifyPropertyChanged
{
    private readonly Func<Texts> _texts;
    private readonly Func<Texts, Content> _content;

    public LookAtEntry(Func<Texts> texts, Func<Texts, Content> content, long? accountId = null)
    {
        _texts = texts;
        _content = content;
        AccountId = accountId;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public Texts Texts => _texts();

    private Content Current => _content(_texts());

    public string Title => Current.Title;

    public string Detail => Current.Detail;

    /// <summary>The text behind the (i) of the detail, when the reason has more to say.</summary>
    public string? More => Current.More;

    /// <summary>What the (i) is about, for its name.</summary>
    public string? MoreAbout => Current.MoreAbout;

    /// <summary>The button that does what the entry asks, null when there is nothing to press.</summary>
    public string? ActionText => Current.ActionText;

    public bool HasAction => ActionText is not null;

    /// <summary>The account the action opens under Household, when the action is about one.</summary>
    public long? AccountId { get; }

    /// <summary>Re-reads every text after a language switch; the entry stays the same object.</summary>
    public void RefreshTexts()
    {
        Changed(nameof(Texts));
        Changed(nameof(Title));
        Changed(nameof(Detail));
        Changed(nameof(More));
        Changed(nameof(MoreAbout));
        Changed(nameof(ActionText));
        Changed(nameof(HasAction));
    }

    private void Changed(string property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));

    /// <summary>The texts of one entry, in one language.</summary>
    public sealed record Content(string Title, string Detail, string? More = null, string? MoreAbout = null, string? ActionText = null);
}
