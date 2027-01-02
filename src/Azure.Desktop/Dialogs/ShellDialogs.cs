using System.Windows;
using Azure.Application;
using Azure.Domain;

namespace Azure.Desktop.Dialogs;

internal sealed class ShellDialogs(Func<Window> owner) : IShellDialogs
{
    public NewWebsite? AskForWebsite(IReadOnlyList<SavedIdentity> identities, IdentityId? preferred)
    {
        var dialog = new AddWebsiteDialog(identities, preferred) { Owner = owner() };
        return dialog.ShowDialog() == true ? dialog.Answer : null;
    }

    public string? AskForName(string title, string prompt)
    {
        var dialog = new MessageDialog(title, prompt, "Add", askForText: true) { Owner = owner() };
        return dialog.ShowDialog() == true ? dialog.Text : null;
    }

    public bool Confirm(string title, string message, string action) =>
        new MessageDialog(title, message, action) { Owner = owner() }.ShowDialog() == true;

    public bool ConfirmCommand(CommandPreview preview, Func<InstanceId, string> describe)
    {
        var message = $"{preview.Command} will be sent to {preview.Recipients.Count} page(s):";
        var details = preview.Recipients.Select(describe).ToList();
        if (preview.Skipped.Count > 0)
        {
            details.Add($"Not sent to {preview.Skipped.Count} page(s) that are not live.");
        }

        return new MessageDialog("Check the pages", message, preview.Command.ToString(), details: details)
        {
            Owner = owner(),
        }.ShowDialog() == true;
    }
}
