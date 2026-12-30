using System.IO;
using System.Windows;
using System.Windows.Controls;
using Azure.Application;
using Azure.Browser.Abstractions;
using Azure.Browser.WebView2;
using Azure.Desktop;
using Azure.Desktop.Controls;
using Azure.Desktop.ViewModels;
using Azure.Domain;
using Azure.Testing;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Azure.Browser.Tests;

[Collection(BrowserCollection.Name)]
public sealed class LifecycleHardeningTests(BrowserFixture fixture)
{
    [Fact]
    public Task Cancelled_initialization_is_released_after_webview2_finishes() => fixture.RunAsync(async () =>
    {
        var folder = BrowserHarness.NewFolder();
        using var cancellation = new CancellationTokenSource();
        var host = new CancellingSurfaceHost(cancellation);
        try
        {
            await using (var runtime = new WebView2BrowserRuntime(
                folder, host, HostingMode.Standard, NullLogger<WebView2BrowserRuntime>.Instance))
            {
                await Assert.ThrowsAnyAsync<OperationCanceledException>(
                    () => runtime.CreateViewAsync(new BrowserViewRequest("cancelled-view", "cancelled-profile"), cancellation.Token));

                // The wait is cancelled immediately, but the underlying WebView2 initialization is not.
                // The surface must eventually detach only after that initialization has settled.
                await host.Detached.Task.WaitAsync(TimeSpan.FromSeconds(30));
            }
        }
        finally
        {
            host.Close();
            await BrowserHarness.DeleteAsync(folder);
        }
    });

    [Fact]
    public Task A_page_that_never_finishes_starting_cannot_stop_the_app_from_closing() => fixture.RunAsync(async () =>
    {
        var neverEnds = new TaskCompletionSource();
        var logger = new WarningLogger();
        var tile = new TestTile();
        var panel = new LiveSurfacePanel { TileFactory = _ => tile };
        IBrowserSurfaceHost host = panel;
        var surface = new Microsoft.Web.WebView2.Wpf.WebView2();
        host.Attach("stuck", surface);
        var runtime = new WebView2BrowserRuntime("never-started", host, HostingMode.Standard, logger)
        {
            ExitTimeout = TimeSpan.FromMilliseconds(200),
        };
        runtime.ReleaseAfterInitialization(neverEnds.Task, "stuck", surface);

        await runtime.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Contains(logger.Warnings, text => text.Contains("still starting", StringComparison.Ordinal));
        Assert.Same(surface, tile.Surface); // Disposing it while the engine still uses it is not safe.

        // If the engine does answer later, the page is still released.
        neverEnds.SetResult();
        for (var i = 0; i < 100 && tile.Surface is not null; i++)
        {
            await Task.Delay(20);
        }

        Assert.Null(tile.Surface);
    });

    [Fact]
    public Task Late_detach_cannot_clear_a_replacement_surface() => fixture.RunAsync(() =>
    {
        var panel = new LiveSurfacePanel();
        var tile = new TestTile();
        panel.TileFactory = _ => tile;
        IBrowserSurfaceHost host = panel;
        var oldSurface = new Border();
        var replacement = new Border();

        host.Attach("same-key", oldSurface);
        host.Attach("same-key", replacement);
        host.Detach("same-key", oldSurface);

        Assert.Same(replacement, tile.Surface);
        host.Detach("same-key", replacement);
        Assert.Null(tile.Surface);
        return Task.CompletedTask;
    });

    [Fact]
    public Task SaveNow_reports_failure_instead_of_silently_accepting_it() => fixture.RunAsync(async () =>
    {
        await using var browser = new BrowserHarness(HostingMode.Standard);
        using var viewModel = CreateViewModel(browser, new TestRepository(fail: true));

        Assert.False(await viewModel.SaveNowAsync());
        Assert.Contains("could not save", viewModel.StatusMessage, StringComparison.OrdinalIgnoreCase);
    });

    [Fact]
    public Task SaveNow_reports_success_when_persistence_completes() => fixture.RunAsync(async () =>
    {
        await using var browser = new BrowserHarness(HostingMode.Standard);
        using var viewModel = CreateViewModel(browser, new TestRepository(fail: false));

        Assert.True(await viewModel.SaveNowAsync());
    });

    private static MainViewModel CreateViewModel(BrowserHarness browser, IWorkspaceRepository repository) =>
        new(
            browser.Workspace,
            browser.Manager,
            new CommandDispatcher(browser.Workspace, browser.Manager),
            new ResourceMonitor(browser.Runtime, new NoMemoryProbe()),
            repository,
            new NoDialogs(),
            NullLogger<MainViewModel>.Instance);

    private sealed class CancellingSurfaceHost(CancellationTokenSource cancellation) : IBrowserSurfaceHost
    {
        private readonly Window _window = new() { Width = 400, Height = 300, ShowInTaskbar = false };

        public TaskCompletionSource Detached { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Attach(string viewKey, FrameworkElement surface)
        {
            _window.Content = surface;
            _window.Show();
            cancellation.Cancel();
        }

        public void Detach(string viewKey, FrameworkElement surface)
        {
            if (ReferenceEquals(_window.Content, surface))
            {
                _window.Content = null;
            }

            Detached.TrySetResult();
        }

        public void Close() => _window.Close();
    }

    private sealed class WarningLogger : ILogger<WebView2BrowserRuntime>
    {
        public List<string> Warnings { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Warning)
            {
                Warnings.Add(formatter(state, exception));
            }
        }
    }

    private sealed class TestTile : ISurfaceTile
    {
        private readonly ContentControl _root = new();

        public FrameworkElement Root => _root;

        public FrameworkElement? Surface => _root.Content as FrameworkElement;

        public void SetSurface(FrameworkElement? surface) => _root.Content = surface;
    }

    private sealed class TestRepository(bool fail) : IWorkspaceRepository
    {
        public Task<Workspace?> LoadAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<Workspace?>(null);

        public Task SaveAsync(Workspace workspace, CancellationToken cancellationToken = default) =>
            fail ? Task.FromException(new IOException("Simulated persistence failure.")) : Task.CompletedTask;
    }

    private sealed class NoMemoryProbe : ISystemMemoryProbe
    {
        public int? GetLoadPercent() => null;
    }

    private sealed class NoDialogs : IShellDialogs
    {
        public NewWebsite? AskForWebsite(IReadOnlyList<SavedIdentity> identities, IdentityId? preferred) => null;

        public string? AskForName(string title, string prompt) => null;

        public bool Confirm(string title, string message, string action) => false;

        public bool ConfirmCommand(CommandPreview preview, Func<InstanceId, string> describe) => false;
    }
}
