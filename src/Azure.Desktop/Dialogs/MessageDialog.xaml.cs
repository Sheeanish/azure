using System.Windows;

namespace Azure.Desktop.Dialogs;

internal partial class MessageDialog : Window
{
    public MessageDialog(
        string title, string message, string action, bool askForText = false, IReadOnlyList<string>? details = null)
    {
        InitializeComponent();
        Title = title;
        Message.Text = message;
        Accept.Content = action;
        Input.Visibility = askForText ? Visibility.Visible : Visibility.Collapsed;
        Details.Visibility = details is null ? Visibility.Collapsed : Visibility.Visible;
        Details.ItemsSource = details;
        Loaded += (_, _) => (askForText ? (UIElement)Input : Accept).Focus();
    }

    public string Text => Input.Text;

    private void OnAccept(object sender, RoutedEventArgs e) => DialogResult = true;
}
