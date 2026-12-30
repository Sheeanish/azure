namespace Azure.Browser.Abstractions;

/// <summary>
/// An embedded browser engine. All members are called on, and all events are raised on, the thread
/// that owns the user interface.
/// </summary>
public interface IBrowserRuntime : IAsyncDisposable
{
    /// <summary>The installed engine version, or null when the engine is missing.</summary>
    string? EngineVersion { get; }

    /// <summary>
    /// Creates a resident page attached to a persistent profile. Views created with the same profile
    /// name share its storage. If creation fails or is cancelled, nothing is left behind.
    /// </summary>
    Task<ILiveBrowserView> CreateViewAsync(BrowserViewRequest request, CancellationToken cancellationToken);

    /// <summary>The engine's processes now. A process does not correspond to a profile or a page.</summary>
    IReadOnlyList<BrowserProcess> GetProcesses();
}

/// <param name="ViewKey">Stable key that tells the host which tile the view belongs to.</param>
/// <param name="ProfileName">The engine profile to attach to.</param>
public sealed record BrowserViewRequest(string ViewKey, string ProfileName);

public sealed record BrowserProcess(int ProcessId, string Kind);

/// <summary>The engine could not start. The message is safe to show to the user.</summary>
public sealed class BrowserStartException(string message, Exception? inner = null) : Exception(message, inner);
