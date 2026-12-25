namespace NetWorth.App;

/// <summary>A file the app cannot read: the red line under the ready table, and the text behind its (i).</summary>
public sealed class RefusedLine
{
    private readonly Func<Texts> _texts;

    public RefusedLine(Func<Texts> texts, string fileName, string text, string? more)
    {
        _texts = texts;
        FileName = fileName;
        Text = text;
        More = more;
    }

    public Texts Texts => _texts();

    /// <summary>The file name, also what the (i) is about.</summary>
    public string FileName { get; }

    /// <summary>The red line under the ready table.</summary>
    public string Text { get; }

    /// <summary>The text behind the (i); null when the reason says all, so no button shows.</summary>
    public string? More { get; }
}
