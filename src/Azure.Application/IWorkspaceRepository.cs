using Azure.Domain;

namespace Azure.Application;

/// <summary>Stores workspace metadata. It never sees cookies, tokens or browser profile files.</summary>
public interface IWorkspaceRepository
{
    /// <summary>Returns null when nothing was saved yet.</summary>
    Task<Workspace?> LoadAsync(CancellationToken cancellationToken = default);

    Task SaveAsync(Workspace workspace, CancellationToken cancellationToken = default);
}
