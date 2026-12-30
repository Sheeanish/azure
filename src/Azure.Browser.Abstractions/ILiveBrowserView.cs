namespace Azure.Browser.Abstractions;

/// <summary>One resident page. Disposing it releases the controller but keeps the profile's data.</summary>
public interface ILiveBrowserView : IAsyncDisposable
{
    string ProfileName { get; }

    Uri? Address { get; }

    string Title { get; }

    bool CanGoBack { get; }

    bool CanGoForward { get; }

    bool IsMuted { get; set; }

    void Navigate(Uri uri);

    void GoBack();

    void GoForward();

    void Reload();

    void Stop();

    /// <summary>The main page began loading an address, whoever asked for it.</summary>
    event EventHandler<PageNavigation>? NavigationStarted;

    /// <summary>
    /// The readiness signal: the main document was parsed (DOMContentLoaded), is not the engine's own
    /// error page, and did not arrive with an HTTP error status.
    /// </summary>
    event EventHandler<PageNavigation>? DocumentReady;

    event EventHandler<PageNavigationFailure>? NavigationFailed;

    event EventHandler<BrowserFailure>? Failed;

    /// <summary>The address, title or back/forward state changed without a new page load.</summary>
    event EventHandler? DetailsChanged;

    /// <summary>The page asked to open a link in a new page of the same profile.</summary>
    event EventHandler<Uri>? NewPageRequested;
}

public sealed record PageNavigation(ulong NavigationId, Uri? Uri);

/// <param name="Reason">Engine error name or HTTP status. Never contains the address.</param>
/// <param name="PreviousPageRemains">
/// The navigation ended before it replaced the page, for example because it became a download.
/// </param>
public sealed record PageNavigationFailure(ulong NavigationId, string Reason, bool PreviousPageRemains);

public enum BrowserFailureKind
{
    /// <summary>The whole engine is gone. The view cannot be used again.</summary>
    BrowserExited,

    /// <summary>This page's process is gone. The view can load again.</summary>
    PageExited,

    /// <summary>The page is not responding. It may still recover by itself.</summary>
    PageUnresponsive,

    /// <summary>A helper process ended and the engine restarts it by itself.</summary>
    HelperExited,
}

public sealed record BrowserFailure(BrowserFailureKind Kind, string Detail);
