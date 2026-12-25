using System.ComponentModel;
using System.Globalization;
using NetWorth.Lib;

namespace NetWorth.App;

public sealed class MainViewModel : INotifyPropertyChanged
{
    private readonly Action<Language> _save;
    private Language _language;
    private NavigationItem _selected;

    public MainViewModel(Language language, Action<Language> save)
    {
        _save = save;
        _language = language;
        Screens = [.. Enum.GetValues<Screen>().Select(screen => new NavigationItem(screen))];
        _selected = Screens[0];
        Apply();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public IReadOnlyList<NavigationItem> Screens { get; }

    public NavigationItem Selected
    {
        get => _selected;
        set
        {
            // The list box reports no selection while it is being built or torn down.
            if (value is null)
                return;

            _selected = value;
            Changed(nameof(Selected));
        }
    }

    public Texts Texts => Texts.For(_language);

    /// <summary>Each language in its own words, in the order of <see cref="Language"/>.</summary>
    public IReadOnlyList<string> LanguageNames { get; } = ["English", "Nederlands"];

    public int LanguageIndex
    {
        get => (int)_language;
        set
        {
            if (value < 0 || value == (int)_language)
                return;

            _language = (Language)value;
            Apply();
            Changed(nameof(LanguageIndex));
            Changed(nameof(Texts));
            _save(_language);
        }
    }

    private void Apply()
    {
        var culture = _language.ToCulture();
        CultureInfo.CurrentCulture = CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.CurrentUICulture = CultureInfo.DefaultThreadCurrentUICulture = culture;
        foreach (var item in Screens)
        {
            item.Title = TitleOf(item.Screen);
            Show(item, item.Badge);
        }
    }

    /// <summary>Shows how many payments wait for a category, on the Transactions item.</summary>
    public void ShowWaiting(int count) => Show(Screens.Single(item => item.Screen == Screen.Transactions), count);

    private void Show(NavigationItem item, int badge) =>
        item.Show(badge, badge > 0 ? $"{item.Title}, {string.Format(Texts.WaitingCount, badge)}" : item.Title);

    private string TitleOf(Screen screen) => screen switch
    {
        Screen.Overview => Texts.Overview,
        Screen.Spending => Texts.Spending,
        Screen.FixedCosts => Texts.FixedCosts,
        Screen.Transactions => Texts.Transactions,
        Screen.Import => Texts.Import,
        Screen.SharedAccount => Texts.SharedAccount,
        Screen.Values => Texts.Values,
        Screen.Household => Texts.Household,
        _ => throw new ArgumentOutOfRangeException(nameof(screen), screen, "A screen without a title."),
    };

    private void Changed(string property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
}
