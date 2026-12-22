using System.ComponentModel;

namespace NetWorth.App;

public sealed class NavigationItem(Screen screen) : INotifyPropertyChanged
{
    private string _title = "";

    public event PropertyChangedEventHandler? PropertyChanged;

    public Screen Screen { get; } = screen;

    public string Title
    {
        get => _title;
        set
        {
            _title = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Title)));
        }
    }

    // Screen readers name a list item after this.
    public override string ToString() => Title;
}
