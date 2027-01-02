using System.IO;
using System.Windows;
using System.Windows.Threading;
using Azure.Application;
using Azure.Browser.WebView2;
using Azure.Desktop.Controls;
using Azure.Domain;
using Azure.TestSite;
using Microsoft.Extensions.Logging.Abstractions;

namespace Azure.Testing;

/// <summary>A thread with a WPF message loop, which browser controls need.</summary>
internal sealed class WpfThread : IDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly Thread _thread;

    public WpfThread()
    {
        var ready = new TaskCompletionSource<Dispatcher>();
        _thread = new Thread(() =>
        {
            SynchronizationContext.SetSynchronizationContext(
                new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
            ready.SetResult(Dispatcher.CurrentDispatcher);
            Dispatcher.Run();
        })
        {
            IsBackground = true,
        };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        _dispatcher = ready.Task.Result;
    }

    public async Task RunAsync(Func<Task> action) => await await _dispatcher.InvokeAsync(action);

    public void Dispose()
    {
        _dispatcher.InvokeShutdown();
        _thread.Join(TimeSpan.FromSeconds(10));
    }
}

/// <summary>
/// The real surface panel, live-instance manager and WebView2 adapter in a shown window, with disposable
/// profiles in a temporary folder.
/// </summary>
internal sealed class BrowserHarness : IAsyncDisposable
{
    private readonly bool _ownsFolder;

    public BrowserHarness(HostingMode mode, string? folder = null, LiveInstanceOptions? options = null, Size? size = null)
    {
        _ownsFolder = folder is null;
        Folder = folder ?? NewFolder();
        Window = new Window
        {
            Width = size?.Width ?? 1200,
            Height = size?.Height ?? 800,
            Left = 0,
            Top = 0,
            Title = "Azure test",
            Content = Panel,
            ShowActivated = true,
        };
        Window.Show();
        Runtime = new WebView2BrowserRuntime(Folder, Panel, mode, NullLogger<WebView2BrowserRuntime>.Instance);
        Manager = new LiveInstanceManager(Workspace, Runtime, NullLogger<LiveInstanceManager>.Instance, options);
    }

    public string Folder { get; }

    public LiveSurfacePanel Panel { get; } = new();

    public Window Window { get; }

    public Workspace Workspace { get; } = Workspace.CreateNew();

    public WebView2BrowserRuntime Runtime { get; }

    public LiveInstanceManager Manager { get; }

    public static string NewFolder() => Directory.CreateTempSubdirectory("azure-browser-").FullName;

    public static string Key(InstanceId id) => id.Value.ToString("N");

    public SavedIdentity AddIdentity(string name) => Workspace.AddIdentity(name, DateTimeOffset.UtcNow);

    public LiveWebsiteInstance AddPage(SavedIdentity identity, Uri uri)
    {
        var page = Workspace.AddInstance(identity.Id, uri, DateTimeOffset.UtcNow);
        ApplyLayout();
        return page;
    }

    /// <summary>Exactly what the shell does after a layout change.</summary>
    public void ApplyLayout()
    {
        var visible = Workspace.VisibleInstances();
        Panel.Show([.. visible.Select(Key)]);
        Manager.SetVisible(visible);
    }

    public WebView2LiveView View(LiveWebsiteInstance page) => (WebView2LiveView)Manager.GetView(page.Id)!;

    public Task<string> EvalAsync(LiveWebsiteInstance page, string script) => View(page).EvaluateAsync(script);

    /// <summary>Waits until a script gives something other than null, false or undefined.</summary>
    public async Task<string> EvalUntilAsync(LiveWebsiteInstance page, string script, int seconds = 20)
    {
        for (var i = 0; i < seconds * 20; i++)
        {
            var answer = await EvalAsync(page, script);
            if (answer is not ("null" or "false" or "undefined" or ""))
            {
                return answer;
            }

            await Task.Delay(50);
        }

        throw new TimeoutException($"The page never answered: {script}");
    }

    public static async Task WaitUntilAsync(Func<bool> condition, string what, int seconds = 30)
    {
        for (var i = 0; i < seconds * 20 && !condition(); i++)
        {
            await Task.Delay(50);
        }

        if (!condition())
        {
            throw new TimeoutException($"Waited {seconds} s for: {what}");
        }
    }

    public async ValueTask DisposeAsync()
    {
        await Manager.DisposeAsync();
        await Runtime.DisposeAsync();
        Window.Close();
        if (_ownsFolder)
        {
            await DeleteAsync(Folder);
        }
    }

    public static async Task DeleteAsync(string folder)
    {
        for (var attempt = 0; attempt < 20; attempt++)
        {
            try
            {
                Directory.Delete(folder, recursive: true);
                return;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                await Task.Delay(250); // Crash handlers can hold files for a moment.
            }
        }
    }
}
