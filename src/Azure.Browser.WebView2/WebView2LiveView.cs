using System.Globalization;
using System.Runtime.InteropServices;
using Azure.Browser.Abstractions;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Azure.Browser.WebView2;

internal sealed class WebView2LiveView : ILiveBrowserView
{
    // Asks the browser for the HTTP status of the document. It is 0 when there was none.
    private const string StatusScript = "performance.getEntriesByType('navigation')[0]?.responseStatus ?? 0";
    private readonly CoreWebView2 _core;
    private readonly Action _release;
    private readonly Action _onBrowserExited;
    private Load? _load;
    private bool _disposed;

    public WebView2LiveView(IWebView2 control, Action release, Action onBrowserExited)
    {
        _core = control.CoreWebView2;
        _release = release;
        _onBrowserExited = onBrowserExited;
        ProfileName = _core.Profile.ProfileName;

        // Pages get no bridge into Azure, and Azure keeps no website passwords.
        var settings = _core.Settings;
        settings.AreHostObjectsAllowed = false;
        settings.IsWebMessageEnabled = false;
        settings.IsPasswordAutosaveEnabled = false;
        settings.IsGeneralAutofillEnabled = false;

        _core.NavigationStarting += OnNavigationStarting;
        _core.ContentLoading += OnContentLoading;
        _core.DOMContentLoaded += OnDomContentLoaded;
        _core.NavigationCompleted += OnNavigationCompleted;
        _core.SourceChanged += OnSourceChanged;
        _core.HistoryChanged += OnDetailsChanged;
        _core.DocumentTitleChanged += OnDetailsChanged;
        _core.NewWindowRequested += OnNewWindowRequested;
        _core.ProcessFailed += OnProcessFailed;
    }

    public event EventHandler<PageNavigation>? NavigationStarted;
    public event EventHandler<PageNavigation>? DocumentReady;
    public event EventHandler<PageNavigationFailure>? NavigationFailed;
    public event EventHandler<BrowserFailure>? Failed;
    public event EventHandler? DetailsChanged;
    public event EventHandler<Uri>? NewPageRequested;

    public event EventHandler? Disposed;

    public string ProfileName { get; }

    public Uri? Address => Uri.TryCreate(Read(() => _core.Source, ""), UriKind.Absolute, out var uri) ? uri : null;

    public string Title => Read(() => _core.DocumentTitle, "");

    public bool CanGoBack => Read(() => _core.CanGoBack, false);

    public bool CanGoForward => Read(() => _core.CanGoForward, false);

    public bool IsMuted
    {
        get => Read(() => _core.IsMuted, false);
        set => Do(() => _core.IsMuted = value);
    }

    public void Navigate(Uri uri)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _core.Navigate(uri.AbsoluteUri);
    }

    public void GoBack() => Do(_core.GoBack);

    public void GoForward() => Do(_core.GoForward);

    public void Reload() => Do(_core.Reload);

    public void Stop() => Do(_core.Stop);

    /// <summary>Runs a script and returns its JSON result. For tests and the benchmark only.</summary>
    internal Task<string> EvaluateAsync(string script) => _core.ExecuteScriptAsync(script);

    internal CoreWebView2 Core => _core;

    public ValueTask DisposeAsync()
    {
        if (!_disposed)
        {
            _disposed = true;
            _release();
            Disposed?.Invoke(this, EventArgs.Empty);
        }

        return ValueTask.CompletedTask;
    }

    private void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        Uri.TryCreate(e.Uri, UriKind.Absolute, out var uri);
        if (_load?.Id != e.NavigationId)
        {
            _load = new Load(e.NavigationId);
        }

        _load.Uri = uri;
        NavigationStarted?.Invoke(this, new PageNavigation(e.NavigationId, uri));
    }

    private void OnContentLoading(object? sender, CoreWebView2ContentLoadingEventArgs e)
    {
        if (Current(e.NavigationId) is { } load)
        {
            load.Committed = true;
            load.IsErrorPage = e.IsErrorPage;
        }
    }

    private async void OnDomContentLoaded(object? sender, CoreWebView2DOMContentLoadedEventArgs e)
    {
        if (Current(e.NavigationId) is not { IsErrorPage: false } load)
        {
            return;
        }

        load.DocumentParsed = true;
        try
        {
            var answer = await _core.ExecuteScriptAsync(StatusScript);
            if (int.TryParse(answer, NumberStyles.Integer, CultureInfo.InvariantCulture, out var status))
            {
                Settle(load, status);
            }
        }
        catch (Exception error) when (error is COMException or InvalidOperationException)
        {
            // The page went away meanwhile. NavigationCompleted or ProcessFailed says how.
        }
    }

    private void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        if (Current(e.NavigationId) is not { } load)
        {
            return;
        }

        if (e.HttpStatusCode >= 400 || e.IsSuccess || (load.DocumentParsed && !load.IsErrorPage))
        {
            Settle(load, e.HttpStatusCode);
        }
        else if (!load.Settled)
        {
            load.Settled = true;
            NavigationFailed?.Invoke(
                this, new PageNavigationFailure(load.Id, e.WebErrorStatus.ToString(), !load.Committed));
        }
    }

    private void Settle(Load load, int httpStatus)
    {
        if (load.Settled || _disposed || !ReferenceEquals(load, _load))
        {
            return;
        }

        load.Settled = true;
        if (httpStatus >= 400)
        {
            NavigationFailed?.Invoke(this, new PageNavigationFailure(load.Id, $"HTTP {httpStatus}", !load.Committed));
        }
        else
        {
            DocumentReady?.Invoke(this, new PageNavigation(load.Id, load.Uri));
        }
    }

    private void OnSourceChanged(object? sender, CoreWebView2SourceChangedEventArgs e) =>
        DetailsChanged?.Invoke(this, EventArgs.Empty);

    private void OnDetailsChanged(object? sender, object e) => DetailsChanged?.Invoke(this, EventArgs.Empty);

    private void OnNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        if (e.WindowFeatures.HasSize || e.WindowFeatures.HasPosition)
        {
            return; // A real popup, such as a sign-in window, needs its opener. The engine shows it.
        }

        e.Handled = true;
        if (e.IsUserInitiated && Uri.TryCreate(e.Uri, UriKind.Absolute, out var uri))
        {
            NewPageRequested?.Invoke(this, uri);
        }
    }

    private void OnProcessFailed(object? sender, CoreWebView2ProcessFailedEventArgs e)
    {
        var kind = e.ProcessFailedKind switch
        {
            CoreWebView2ProcessFailedKind.BrowserProcessExited => BrowserFailureKind.BrowserExited,
            CoreWebView2ProcessFailedKind.RenderProcessExited => BrowserFailureKind.PageExited,
            CoreWebView2ProcessFailedKind.RenderProcessUnresponsive => BrowserFailureKind.PageUnresponsive,
            _ => BrowserFailureKind.HelperExited,
        };
        if (kind == BrowserFailureKind.BrowserExited)
        {
            _onBrowserExited();
        }

        Failed?.Invoke(this, new BrowserFailure(kind, $"{e.ProcessFailedKind}, {e.Reason}, exit code {e.ExitCode}"));
    }

    private Load? Current(ulong navigationId) => !_disposed && _load?.Id == navigationId ? _load : null;

    private T Read<T>(Func<T> read, T fallback)
    {
        try
        {
            return _disposed ? fallback : read();
        }
        catch (Exception error) when (error is COMException or InvalidOperationException)
        {
            return fallback; // The engine is gone. ProcessFailed reports it.
        }
    }

    private void Do(Action action)
    {
        try
        {
            if (!_disposed)
            {
                action();
            }
        }
        catch (Exception error) when (error is COMException or InvalidOperationException)
        {
            // The engine is gone. ProcessFailed reports it.
        }
    }

    private sealed class Load(ulong id)
    {
        public ulong Id { get; } = id;

        public Uri? Uri { get; set; }

        /// <summary>The previous page has been replaced.</summary>
        public bool Committed { get; set; }

        public bool IsErrorPage { get; set; }

        public bool DocumentParsed { get; set; }

        public bool Settled { get; set; }
    }
}
