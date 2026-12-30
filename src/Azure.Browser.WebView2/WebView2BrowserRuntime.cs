using System.Runtime.InteropServices;
using System.Windows;
using Azure.Browser.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using StandardControl = Microsoft.Web.WebView2.Wpf.WebView2;

namespace Azure.Browser.WebView2;

/// <summary>
/// One user-data folder, one environment, one named profile per login context and one control per page.
/// </summary>
public sealed partial class WebView2BrowserRuntime(
    string userDataFolder,
    IBrowserSurfaceHost host,
    HostingMode mode,
    ILogger<WebView2BrowserRuntime> logger) : IBrowserRuntime
{
    private readonly HashSet<WebView2LiveView> _views = [];
    private readonly HashSet<Task> _pendingReleases = [];
    private Task<CoreWebView2Environment>? _environment;
    private TaskCompletionSource? _browserExited;

    public HostingMode Mode => mode;

    /// <summary>How long closing waits for unfinished pages, and then for the engine to exit.</summary>
    internal TimeSpan ExitTimeout { get; init; } = TimeSpan.FromSeconds(15);

    public string? EngineVersion
    {
        get
        {
            try
            {
                return CoreWebView2Environment.GetAvailableBrowserVersionString();
            }
            catch (WebView2RuntimeNotFoundException)
            {
                return null;
            }
        }
    }

    public async Task<ILiveBrowserView> CreateViewAsync(
        BrowserViewRequest request, CancellationToken cancellationToken)
    {
        var environment = await GetEnvironmentAsync().WaitAsync(cancellationToken);
        IWebView2 control = mode == HostingMode.Standard ? new StandardControl() : new WebView2CompositionControl();
        var surface = (FrameworkElement)control;
        Task? initialization = null;
        try
        {
            host.Attach(request.ViewKey, surface);
            var options = environment.CreateCoreWebView2ControllerOptions();
            options.ProfileName = request.ProfileName;
            options.IsInPrivateModeEnabled = false;
            initialization = control.EnsureCoreWebView2Async(environment, options);
            await initialization.WaitAsync(cancellationToken);
            var view = new WebView2LiveView(control, () => Release(request.ViewKey, surface), OnBrowserExited);
            _views.Add(view);
            view.Disposed += (_, _) => _views.Remove(view);
            _browserExited ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            LogViewCreated(request.ViewKey, mode, _views.Count);
            return view;
        }
        catch (Exception error)
        {
            // WaitAsync cancels only this wait; WebView2 initialization itself has no cancellation token.
            // Keep the control attached and alive until that operation settles, then release it.
            if (initialization is { IsCompleted: false })
            {
                ReleaseAfterInitialization(initialization, request.ViewKey, surface);
            }
            else
            {
                if (initialization?.IsCompletedSuccessfully == true)
                {
                    _browserExited ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                }

                Release(request.ViewKey, surface);
            }

            if (error is COMException or InvalidOperationException or ArgumentException)
            {
                throw new BrowserStartException(
                    $"The browser engine could not create this page (0x{error.HResult:X8}).", error);
            }

            throw;
        }
    }

    public IReadOnlyList<BrowserProcess> GetProcesses()
    {
        if (_environment is not { IsCompletedSuccessfully: true } ready)
        {
            return [];
        }

        try
        {
            return [.. ready.Result.GetProcessInfos().Select(p => new BrowserProcess(p.ProcessId, p.Kind.ToString()))];
        }
        catch (Exception error) when (error is COMException or InvalidOperationException)
        {
            return []; // The engine is exiting.
        }
    }

    /// <summary>
    /// Releases every page and waits for the engine to exit, because that is when it finishes writing
    /// profile data to disk.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        foreach (var view in _views.ToList())
        {
            await view.DisposeAsync();
        }

        try
        {
            await PendingReleasesAsync().WaitAsync(ExitTimeout);
        }
        catch (TimeoutException)
        {
            // WebView2 may never answer. The engine cannot exit while it holds these pages, and it has
            // already had the whole limit to write the profiles of the others, so do not wait again.
            LogStartStuck(_pendingReleases.Count);
            _environment = null;
            return;
        }

        if (_browserExited is { } exited)
        {
            try
            {
                await exited.Task.WaitAsync(ExitTimeout);
            }
            catch (TimeoutException)
            {
                LogExitTimedOut();
            }
        }

        _environment = null;

        async Task PendingReleasesAsync()
        {
            while (_pendingReleases.Count > 0)
            {
                await Task.WhenAll(_pendingReleases.ToArray());
            }
        }
    }

    private async Task<CoreWebView2Environment> GetEnvironmentAsync()
    {
        var creating = _environment ??= CreateEnvironmentAsync();
        try
        {
            return await creating;
        }
        catch
        {
            if (ReferenceEquals(_environment, creating))
            {
                _environment = null; // Lets a retry succeed, for example after the runtime is installed.
            }

            throw;
        }
    }

    private async Task<CoreWebView2Environment> CreateEnvironmentAsync()
    {
        try
        {
            // The engine refuses a second environment on the same folder with other options, so they are
            // fixed here and nowhere else.
            var environment = await CoreWebView2Environment.CreateAsync(
                browserExecutableFolder: null, userDataFolder, new CoreWebView2EnvironmentOptions());
            environment.BrowserProcessExited += (_, e) =>
            {
                LogBrowserExited(e.BrowserProcessExitKind);
                OnBrowserExited();
            };
            LogEnvironmentCreated(environment.BrowserVersionString);
            return environment;
        }
        catch (WebView2RuntimeNotFoundException error)
        {
            throw new BrowserStartException(
                "The Microsoft Edge WebView2 Runtime is not installed. Install it, then try again.", error);
        }
        catch (Exception error) when (error is COMException or UnauthorizedAccessException or System.IO.IOException)
        {
            throw new BrowserStartException(
                $"The browser engine could not start (0x{error.HResult:X8}).", error);
        }
    }

    private void OnBrowserExited()
    {
        _environment = null;
        _browserExited?.TrySetResult();
        _browserExited = null;
    }

    internal void ReleaseAfterInitialization(Task initialization, string viewKey, FrameworkElement surface)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _pendingReleases.Add(completion.Task);
        _ = FinishAsync();

        async Task FinishAsync()
        {
            try
            {
                try
                {
                    await initialization;
                    _browserExited ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                }
                catch
                {
                    // The initialization failure is already being returned to the caller.
                }

                Release(viewKey, surface);
                completion.TrySetResult();
            }
            catch (Exception error)
            {
                completion.TrySetException(error);
            }
            finally
            {
                _pendingReleases.Remove(completion.Task);
            }
        }
    }

    private void Release(string viewKey, FrameworkElement surface)
    {
        try
        {
            ((IDisposable)surface).Dispose();
        }
        finally
        {
            host.Detach(viewKey, surface);
        }
    }

    [LoggerMessage(LogLevel.Information, "Browser environment created, engine {EngineVersion}")]
    private partial void LogEnvironmentCreated(string engineVersion);

    [LoggerMessage(LogLevel.Information, "View {ViewKey} created with {Mode} hosting, {Count} resident")]
    private partial void LogViewCreated(string viewKey, HostingMode mode, int count);

    [LoggerMessage(LogLevel.Information, "Browser process exited: {ExitKind}")]
    private partial void LogBrowserExited(CoreWebView2BrowserProcessExitKind exitKind);

    [LoggerMessage(LogLevel.Warning, "Closing without waiting any longer for {Count} pages that were still starting")]
    private partial void LogStartStuck(int count);

    [LoggerMessage(LogLevel.Warning, "The browser process was still running after the shutdown timeout")]
    private partial void LogExitTimedOut();
}
