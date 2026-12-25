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

    /// <summary>The number in the badge next to the title; 0 shows no badge.</summary>
    public int Badge { get; private set; }

    public bool HasBadge => Badge > 0;

    /// <summary>The name a screen reader gives the item: the title, with what the badge counts.</summary>
    public string AutomationName { get; private set; } = "";

    public void Show(int badge, string automationName)
    {
        Badge = badge;
        AutomationName = automationName;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Badge)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasBadge)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(AutomationName)));
    }

    public override string ToString() => Title;
}
