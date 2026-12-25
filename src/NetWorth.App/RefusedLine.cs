using System.ComponentModel;

namespace NetWorth.App;

/// <summary>
/// A file the app cannot read: the red line under the ready table, and the text behind its (i).
/// The texts are read from the current language on every call, so a language switch re-reads them
/// in place and an open (i) stays open.
/// </summary>
public sealed class RefusedLine : INotifyPropertyChanged
{
    private readonly Func<Texts> _texts;
    private readonly Exception _error;

    public RefusedLine(Func<Texts> texts, string path, Exception error)
    {
        _texts = texts;
        _error = error;
        FileName = Path.GetFileName(path);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public Texts Texts => _texts();

    /// <summary>The file name, also what the (i) is about.</summary>
    public string FileName { get; }

    /// <summary>The red line under the ready table.</summary>
    public string Text => $"{FileName}: {ErrorText.For(Texts, _error)}";

    /// <summary>The text behind the (i); null when the reason says all, so no button shows.</summary>
    public string? More => ErrorText.More(Texts, _error);

    /// <summary>Re-reads the texts after a language switch; the line stays the same object.</summary>
    public void RefreshTexts()
    {
        Changed(nameof(Texts));
        Changed(nameof(Text));
        Changed(nameof(More));
    }

    private void Changed(string property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
}
