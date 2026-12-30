using System.ComponentModel;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using Azure.Application;
using Azure.Browser.WebView2;
using Azure.Desktop.Dialogs;
using Azure.Desktop.ViewModels;
using Azure.Domain;
using Azure.Infrastructure;
using Microsoft.Extensions.Logging;

namespace Azure.Desktop;

public partial class App : System.Windows.Application
{
    private const string HostingVariable = "AZURE_HOSTING_MODE";
    private Mutex? _singleInstance;
    private JsonFileLoggerProvider? _logFile;
    private ILoggerFactory? _loggers;
    private ILogger? _logger;
    private WebView2BrowserRuntime? _runtime;
    private LiveInstanceManager? _instances;
    private MainViewModel? _viewModel;
    private IShellDialogs? _dialogs;
    private bool _readyToClose;
    private bool _closing;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var paths = AppPaths.Resolve();

        // Two copies of Azure on one data folder would overwrite each other's workspace.
        var folderHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(paths.Root.ToUpperInvariant())));
        _singleInstance = new Mutex(initiallyOwned: true, $"Local\\AzureWorkspace-{folderHash}", out var isFirst);
        if (!isFirst)
        {
            new MessageDialog("Azure", "Azure is already open for this workspace.", "OK").ShowDialog();
            Shutdown();
            return;
        }

        _logFile = new JsonFileLoggerProvider(paths.Logs);
        _loggers = LoggerFactory.Create(b => b.AddProvider(_logFile));
        _logger = _loggers.CreateLogger<App>();
        DispatcherUnhandledException += (_, args) => LogUnhandled(_logger, args.Exception);

        var repository = new SqliteWorkspaceRepository(paths.Database);
        Workspace workspace;
        try
        {
            workspace = await repository.LoadAsync() ?? Workspace.CreateNew();
        }
        catch (Exception error)
        {
            // Continuing with an empty workspace would overwrite the saved one.
            LogLoadFailed(_logger, error);
            var reason = error is NewerSchemaException or DomainException
                ? error.Message
                : "Azure could not read the saved workspace.";
            new MessageDialog("Azure", $"{reason}\n\nNothing was changed. The file is {paths.Database}", "Close").ShowDialog();
            Shutdown(1);
            return;
        }

        var window = new MainWindow();
        MainWindow = window;
        var mode = Enum.TryParse<HostingMode>(Environment.GetEnvironmentVariable(HostingVariable), true, out var chosen)
            ? chosen
            : HostingMode.Standard;
        _runtime = new WebView2BrowserRuntime(
            paths.BrowserData, window.BrowserSurface, mode, _loggers.CreateLogger<WebView2BrowserRuntime>());
        _instances = new LiveInstanceManager(workspace, _runtime, _loggers.CreateLogger<LiveInstanceManager>());
        _dialogs = new ShellDialogs(() => window);
        _viewModel = new MainViewModel(
            workspace, _instances, new CommandDispatcher(workspace, _instances),
            new ResourceMonitor(_runtime, new WindowsMemoryProbe()), repository,
            _dialogs, _loggers.CreateLogger<MainViewModel>());
        window.Bind(_viewModel);
        window.Closing += OnWindowClosing;
        window.Closed += (_, _) => Shutdown();
        window.Show(); // Browser controls can only start inside a shown window.
        LogStarted(_logger, mode, _runtime.EngineVersion ?? "missing", workspace.Instances.Count);
        await _viewModel.StartAsync();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _loggers?.Dispose();
        _logFile?.Dispose(); // The factory does not dispose a provider that was handed to it.
        _singleInstance?.Dispose();
        base.OnExit(e);
    }

    private async void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        if (_readyToClose)
        {
            return;
        }

        e.Cancel = true;
        if (_closing)
        {
            return;
        }

        _closing = true;
        if (!await _viewModel!.SaveNowAsync()
            && !_dialogs!.Confirm(
                "Workspace not saved",
                "Azure could not save your latest workspace changes. Choose Cancel to keep Azure open and retry by closing again, or explicitly discard those unsaved changes.",
                "Close without saving"))
        {
            _closing = false;
            return;
        }

        _viewModel.Dispose();
        await _instances!.DisposeAsync();
        await _runtime!.DisposeAsync(); // Waits until the engine has written the profiles.
        _readyToClose = true;
        ((Window)sender!).Close();
    }

    [LoggerMessage(LogLevel.Information, "Azure started with {Mode} hosting, engine {EngineVersion}, {PageCount} saved pages")]
    private static partial void LogStarted(ILogger logger, HostingMode mode, string engineVersion, int pageCount);

    [LoggerMessage(LogLevel.Critical, "Unhandled error")]
    private static partial void LogUnhandled(ILogger logger, Exception error);

    [LoggerMessage(LogLevel.Critical, "The workspace could not be loaded")]
    private static partial void LogLoadFailed(ILogger logger, Exception error);
}
