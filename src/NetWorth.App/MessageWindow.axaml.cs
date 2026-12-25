using Avalonia.Controls;
using Avalonia.Interactivity;

namespace NetWorth.App;

/// <summary>A short message with an OK button, for what a click has done or what went wrong.</summary>
public partial class MessageWindow : Window
{
    // For the XAML loader. The app always passes the text.
    public MessageWindow() => InitializeComponent();

    public MessageWindow(Texts texts, string message, bool isError = false) : this()
    {
        MessageText.Text = message;
        if (isError)
        {
            MessageText.Classes.Add("bad");
        }

        OkButton.Content = texts.OK;
    }

    private void OkClick(object? sender, RoutedEventArgs e) => Close();
}
