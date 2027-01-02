using Azure.Application;
using Azure.Domain;

namespace Azure.Desktop;

/// <param name="Identity">The chosen identity, or null to create one from the new name.</param>
public sealed record NewWebsite(Uri Address, IdentityId? Identity, string NewIdentityName, string AccountLabel);

public interface IShellDialogs
{
    NewWebsite? AskForWebsite(IReadOnlyList<SavedIdentity> identities, IdentityId? preferred);

    string? AskForName(string title, string prompt);

    bool Confirm(string title, string message, string action);

    /// <summary>Shows exactly which pages the command will reach.</summary>
    bool ConfirmCommand(CommandPreview preview, Func<InstanceId, string> describe);
}
