using System.Windows;
using System.Windows.Controls;
using Azure.Domain;

namespace Azure.Desktop.Dialogs;

internal partial class AddWebsiteDialog : Window
{
    public AddWebsiteDialog(IReadOnlyList<SavedIdentity> identities, IdentityId? preferred)
    {
        InitializeComponent();
        Existing.ItemsSource = identities;
        UseExisting.IsEnabled = identities.Count > 0;
        Existing.SelectedItem = identities.FirstOrDefault(i => i.Id == preferred);
        Loaded += (_, _) => Address.Focus();
    }

    public NewWebsite? Answer { get; private set; }

    private void OnExistingSelected(object sender, SelectionChangedEventArgs e) => UseExisting.IsChecked = true;

    private void OnAccept(object sender, RoutedEventArgs e)
    {
        if (!WebAddress.TryParse(Address.Text, out var uri))
        {
            Problem.Text = "Enter a website address, for example example.com.";
            return;
        }

        var existing = UseExisting.IsChecked == true ? Existing.SelectedItem as SavedIdentity : null;
        if (UseExisting.IsChecked == true && existing is null)
        {
            Problem.Text = "Choose an identity.";
            return;
        }

        if (existing is null && string.IsNullOrWhiteSpace(NewName.Text))
        {
            Problem.Text = "Enter a name for the new identity.";
            return;
        }

        Answer = new NewWebsite(uri, existing?.Id, NewName.Text, Account.Text.Trim());
        DialogResult = true;
    }
}
