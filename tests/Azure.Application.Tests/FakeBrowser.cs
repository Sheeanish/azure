using Azure.Browser.Abstractions;

namespace Azure.Application.Tests;

internal sealed class FakeBrowserRuntime : IBrowserRuntime
{
    public List<FakeView> Created { get; } = [];

    public IEnumerable<FakeView> Resident => Created.Where(v => !v.IsDisposed);

    /// <summary>Pages load by themselves unless a test wants to drive them.</summary>
    public bool AutoLoad { get; set; } = true;

    public Func<CancellationToken, Task>? BeforeCreate { get; set; }

    public string? ForcedProfile { get; set; }

    public int CreatingNow { get; private set; }

    public int MostCreatingAtOnce { get; private set; }

    public string? EngineVersion => "fake";

    public async Task<ILiveBrowserView> CreateViewAsync(BrowserViewRequest request, CancellationToken cancellationToken)
    {
        MostCreatingAtOnce = Math.Max(MostCreatingAtOnce, ++CreatingNow);
        try
        {
            await Task.Yield();
            if (BeforeCreate is { } before)
            {
                await before(cancellationToken);
            }
        }
        finally
        {
            CreatingNow--;
        }

        var view = new FakeView(ForcedProfile ?? request.ProfileName, AutoLoad);
        Created.Add(view);
        return view;
    }

    public IReadOnlyList<BrowserProcess> GetProcesses() => [];

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

internal sealed class FakeView(string profileName, bool autoLoad) : ILiveBrowserView
{
    public List<string> Calls { get; } = [];

    public bool IsDisposed { get; private set; }

    public ulong LastNavigation { get; private set; }

    public string ProfileName => profileName;

    public Uri? Address { get; set; }

    public string Title => "Fake";

    public bool CanGoBack => false;

    public bool CanGoForward => false;

    public bool IsMuted { get; set; }

    public event EventHandler<PageNavigation>? NavigationStarted;
    public event EventHandler<PageNavigation>? DocumentReady;
    public event EventHandler<PageNavigationFailure>? NavigationFailed;
    public event EventHandler<BrowserFailure>? Failed;
    public event EventHandler? DetailsChanged;
    public event EventHandler<Uri>? NewPageRequested;

    public void Navigate(Uri uri)
    {
        Calls.Add($"navigate {uri}");
        if (autoLoad)
        {
            Begin(uri);
            Ready();
        }
    }

    public void GoBack() => Calls.Add("back");

    public void GoForward() => Calls.Add("forward");

    public void Reload()
    {
        Calls.Add("reload");
        if (autoLoad)
        {
            Begin(Address!);
            Ready();
        }
    }

    public void Stop() => Calls.Add("stop");

    public ulong Begin(Uri uri)
    {
        LastNavigation++;
        NavigationStarted?.Invoke(this, new PageNavigation(LastNavigation, uri));
        _pending = uri;
        return LastNavigation;
    }

    public void Ready(ulong? navigation = null)
    {
        Address = _pending;
        DocumentReady?.Invoke(this, new PageNavigation(navigation ?? LastNavigation, _pending));
    }

    public void FailNavigation(string reason, bool previousRemains = false) =>
        NavigationFailed?.Invoke(this, new PageNavigationFailure(LastNavigation, reason, previousRemains));

    public void Crash(BrowserFailureKind kind) => Failed?.Invoke(this, new BrowserFailure(kind, "test"));

    public void ChangeDetails() => DetailsChanged?.Invoke(this, EventArgs.Empty);

    public void RequestNewPage(Uri uri) => NewPageRequested?.Invoke(this, uri);

    public ValueTask DisposeAsync()
    {
        IsDisposed = true;
        return ValueTask.CompletedTask;
    }

    private Uri? _pending;
}
