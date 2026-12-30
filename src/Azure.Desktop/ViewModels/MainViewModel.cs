using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Threading;
using Azure.Application;
using Azure.Domain;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace Azure.Desktop.ViewModels;

// Screen readers read ToString of a list entry, so each entry returns what is on screen.

public sealed record CollectionItem(CollectionId? Id, string Name, int Count)
{
    public string Display => $"{Name} ({Count})";

    public override string ToString() => Display;
}

public sealed record IdentityItem(IdentityId Id, string Name, int LiveCount, string Accounts)
{
    public string Display => LiveCount == 0 ? Name : $"{Name} ({LiveCount} live)";

    public override string ToString() => Display;
}

public sealed record ScopeItem(string Name, Func<MainViewModel, CommandTarget?> GetTarget)
{
    public override string ToString() => Name;
}

public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly IWorkspaceRepository _repository;
    private readonly CommandDispatcher _dispatcher;
    private readonly ResourceMonitor _resources;
    private readonly IShellDialogs _dialogs;
    private readonly TimeProvider _time;
    private readonly ILogger _logger;
    private readonly DispatcherTimer _saveTimer;
    private readonly DispatcherTimer _resourceTimer;
    private readonly SemaphoreSlim _saveLock = new(1, 1);
    private string _shownAddress = "";
    private bool _refreshing;
    private bool _minimized;
    private bool _pressureLogged;

    public MainViewModel(
        Workspace workspace,
        LiveInstanceManager instances,
        CommandDispatcher dispatcher,
        ResourceMonitor resources,
        IWorkspaceRepository repository,
        IShellDialogs dialogs,
        ILogger<MainViewModel> logger,
        TimeProvider? time = null)
    {
        Workspace = workspace;
        Instances = instances;
        _dispatcher = dispatcher;
        _resources = resources;
        _repository = repository;
        _dialogs = dialogs;
        _logger = logger;
        _time = time ?? TimeProvider.System;
        SelectedScope = Scopes[0];

        Instances.InstanceChanged += OnInstanceChanged;
        Instances.NewPageRequested += OnNewPageRequested;
        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _saveTimer.Tick += async (_, _) => await SaveNowAsync();
        _resourceTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _resourceTimer.Tick += (_, _) => ObserveResources();
        _resourceTimer.Start();
        Refresh();
    }

    /// <summary>The tiles to show changed. It carries their keys in order.</summary>
    public event EventHandler<IReadOnlyList<string>>? PlacementChanged;

    /// <summary>A page was closed or forgotten, so its tile can go.</summary>
    public event EventHandler<string>? PageRemoved;

    public Workspace Workspace { get; }

    public LiveInstanceManager Instances { get; }

    /// <summary>Every page that is not closed, in layout order.</summary>
    public ObservableCollection<InstanceViewModel> Pages { get; } = [];

    /// <summary>The pages in the current collection, shown as tabs.</summary>
    public ObservableCollection<InstanceViewModel> Tabs { get; } = [];

    public ObservableCollection<CollectionItem> Collections { get; } = [];

    public ObservableCollection<IdentityItem> Identities { get; } = [];

    public ObservableCollection<InstanceViewModel> ClosedPages { get; } = [];

    public IReadOnlyList<ScopeItem> Scopes { get; } =
    [
        new("Active page", _ => new CommandTarget.ActiveInstance()),
        new("Selected pages", vm => new CommandTarget.SelectedInstances(
            [.. vm.Pages.Where(p => p.IsSelected).Select(p => p.Id)])),
        new("Shown collection", vm => vm.Workspace.Layout.ActiveCollection is { } id
            ? new CommandTarget.InCollection(id) : new CommandTarget.AllLiveInstances()),
        new("All live pages", _ => new CommandTarget.AllLiveInstances()),
    ];

    [ObservableProperty]
    public partial ScopeItem SelectedScope { get; set; }

    [ObservableProperty]
    public partial string AddressText { get; set; } = "";

    [ObservableProperty]
    public partial string LiveSummary { get; set; } = "";

    [ObservableProperty]
    public partial string ResourceSummary { get; set; } = "Measuring…";

    [ObservableProperty]
    public partial string StatusMessage { get; set; } = "";

    [ObservableProperty]
    public partial string PressureWarning { get; set; } = "";

    [ObservableProperty]
    public partial CollectionItem? SelectedCollection { get; set; }

    [ObservableProperty]
    public partial IdentityItem? SelectedIdentity { get; set; }

    [ObservableProperty]
    public partial InstanceViewModel? SelectedTab { get; set; }

    public bool IsGrid => Workspace.Layout.Mode == LayoutMode.Grid;

    public bool IsTabs => Workspace.Layout.Mode == LayoutMode.Tabs;

    public bool IsEmpty => Tabs.Count == 0;

    public Task StartAsync() => Guard(() => Instances.StartAllAsync());

    /// <summary>Runs an action and shows rule violations and storage problems to the user.</summary>
    public async Task Guard(Func<Task> action)
    {
        try
        {
            StatusMessage = "";
            await action();
        }
        catch (DomainException error)
        {
            StatusMessage = error.Message;
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "The action was cancelled.";
        }
    }

    public Task OpenPageAsync(IdentityId identity, Uri uri) => Guard(async () =>
    {
        var page = Workspace.AddInstance(identity, uri, _time.GetUtcNow());
        Workspace.Activate(page.Id);
        if (Workspace.Layout.ActiveCollection is { } shown)
        {
            Workspace.AddToCollection(shown, page.Id);
        }

        Refresh();
        await Instances.StartAsync(page.Id);
    });

    public void Activate(InstanceId id)
    {
        if (Workspace.Layout.ActiveInstance != id)
        {
            Workspace.Activate(id);
            Refresh();
        }
    }

    public void Move(InstanceId id, int offset)
    {
        // Moves past the neighbour the user sees, not past a page of another collection or a closed one.
        var scope = Workspace.InstancesInScope().ToList();
        var neighbour = scope.IndexOf(id) + offset;
        if (neighbour >= 0 && neighbour < scope.Count)
        {
            Workspace.MoveInstance(id, Workspace.Layout.Order.ToList().IndexOf(scope[neighbour]));
            Refresh();
        }
    }

    public void ToggleInCollection(CollectionId collection, InstanceId page)
    {
        if (Workspace.GetCollection(collection).Members.Contains(page))
        {
            Workspace.RemoveFromCollection(collection, page);
        }
        else
        {
            Workspace.AddToCollection(collection, page);
        }

        Refresh();
    }

    /// <summary>A minimized window shows nothing, so its pages are live in the background.</summary>
    public void SetMinimized(bool minimized)
    {
        if (_minimized != minimized)
        {
            _minimized = minimized;
            ApplyPlacement();
        }
    }

    public async Task<bool> SaveNowAsync()
    {
        _saveTimer.Stop();
        await _saveLock.WaitAsync();
        try
        {
            await _repository.SaveAsync(Workspace);
            if (StatusMessage == "Azure could not save the workspace. Your pages keep running.")
            {
                StatusMessage = "";
            }

            return true;
        }
        catch (Exception error)
        {
            LogSaveFailed(error);
            StatusMessage = "Azure could not save the workspace. Your pages keep running.";
            return false;
        }
        finally
        {
            _saveLock.Release();
        }
    }

    public void Dispose()
    {
        _saveTimer.Stop();
        _resourceTimer.Stop();
        Instances.InstanceChanged -= OnInstanceChanged;
        Instances.NewPageRequested -= OnNewPageRequested;
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task AddWebsite() => Guard(async () =>
    {
        var answer = _dialogs.AskForWebsite(Workspace.Identities, SelectedIdentity?.Id);
        if (answer is null)
        {
            return;
        }

        var identity = answer.Identity ?? Workspace.AddIdentity(answer.NewIdentityName, _time.GetUtcNow()).Id;
        if (answer.AccountLabel.Length > 0)
        {
            try
            {
                Workspace.BindSiteAccount(identity, answer.Address, answer.AccountLabel);
            }
            catch (DomainException)
            {
                Refresh(); // A new identity may have been added, and it stays.
                throw;
            }
        }

        await OpenPageAsync(identity, answer.Address);
    });

    [RelayCommand]
    private Task AddIdentity() => Guard(() =>
    {
        if (_dialogs.AskForName("New identity", "A name for this login, for example \"Instagram, account 2\"") is { } name)
        {
            Workspace.AddIdentity(name, _time.GetUtcNow());
            Refresh();
        }

        return Task.CompletedTask;
    });

    [RelayCommand]
    private Task AddCollection() => Guard(() =>
    {
        if (_dialogs.AskForName("New collection", "A name for the collection") is { } name)
        {
            Workspace.AddCollection(name);
            Refresh();
        }

        return Task.CompletedTask;
    });

    [RelayCommand]
    private void RemoveCollection()
    {
        if (Workspace.Layout.ActiveCollection is { } id
            && _dialogs.Confirm("Remove collection", "Remove this collection? Its pages keep running.", "Remove"))
        {
            Workspace.RemoveCollection(id);
            Refresh();
        }
    }

    [RelayCommand]
    private void ShowGrid() => SetMode(LayoutMode.Grid);

    [RelayCommand]
    private void ShowTabs() => SetMode(LayoutMode.Tabs);

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task OpenAddress() => Guard(async () =>
    {
        if (!WebAddress.TryParse(AddressText, out var uri))
        {
            throw new DomainException("Enter a website address, for example example.com.");
        }

        if (Workspace.Layout.ActiveInstance is not { } active)
        {
            throw new DomainException("Choose a page first, or add a website.");
        }

        await Instances.NavigateAsync(active, uri);
    });

    [RelayCommand]
    private void GoBack() => WithActive(Instances.GoBack);

    [RelayCommand]
    private void GoForward() => WithActive(Instances.GoForward);

    [RelayCommand]
    private void Reload() => WithActive(Instances.Reload);

    [RelayCommand]
    private void Broadcast(BroadcastCommand command)
    {
        if (SelectedScope.GetTarget(this) is not { } target)
        {
            return;
        }

        var preview = _dispatcher.Preview(command, target);
        if (preview.Recipients.Count == 0)
        {
            StatusMessage = "No live page is in that scope.";
            return;
        }

        if (!_dialogs.ConfirmCommand(preview, Describe))
        {
            return;
        }

        StatusMessage = _dispatcher.Dispatch(preview) switch
        {
            DispatchOutcome.Sent => $"{command} sent to {preview.Recipients.Count} page(s).",
            DispatchOutcome.RecipientsChanged => "The live pages changed while you were deciding, so nothing was sent.",
            _ => "No live page is in that scope.",
        };
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task Restore(InstanceViewModel page) => Guard(() => Instances.RestoreAsync(page.Id));

    [RelayCommand]
    private void Forget(InstanceViewModel page)
    {
        Workspace.ForgetInstance(page.Id);
        Instances.Forget(page.Id);
        PageRemoved?.Invoke(this, page.Key);
        Refresh();
    }

    partial void OnSelectedCollectionChanged(CollectionItem? value)
    {
        if (!_refreshing && value is not null)
        {
            Workspace.ShowCollection(value.Id);
            Refresh();
        }
    }

    partial void OnSelectedTabChanged(InstanceViewModel? value)
    {
        if (!_refreshing && value is not null)
        {
            Activate(value.Id);
        }
    }

    private string Describe(InstanceId id)
    {
        var page = Workspace.GetInstance(id);
        return $"{Workspace.GetIdentityOf(page.ProfileId).DisplayName}, {page.CurrentUri.Host}";
    }

    private void SetMode(LayoutMode mode)
    {
        Workspace.SetLayoutMode(mode);
        Refresh();
    }

    private void WithActive(Action<InstanceId> action)
    {
        if (Workspace.Layout.ActiveInstance is { } id)
        {
            action(id);
        }
    }

    private void OnInstanceChanged(object? sender, InstanceId id)
    {
        var state = Workspace.GetInstance(id).State;
        var closedChanged = ClosedPages.Any(p => p.Id == id) != (state == InstanceState.Closed);
        if (closedChanged)
        {
            Refresh();
            return;
        }

        Pages.FirstOrDefault(p => p.Id == id)?.Refresh();
        if (Workspace.Layout.ActiveInstance == id)
        {
            RefreshAddress();
        }

        RefreshCounts();
        ScheduleSave();
    }

    private void OnNewPageRequested(object? sender, NewPageRequest request)
    {
        var profile = Workspace.GetInstance(request.Source).ProfileId;
        _ = OpenPageAsync(Workspace.GetIdentityOf(profile).Id, request.Uri);
    }

    /// <summary>Brings every list in line with the workspace. View models are kept, so tiles are too.</summary>
    private void Refresh()
    {
        _refreshing = true;
        try
        {
            var known = Pages.Concat(ClosedPages).ToDictionary(p => p.Id);
            var all = Workspace.Layout.Order
                .Select(id => known.GetValueOrDefault(id) ?? new InstanceViewModel(Workspace.GetInstance(id), this))
                .ToList();
            Sync(Pages, all.Where(p => p.State != InstanceState.Closed));
            Sync(ClosedPages, all.Where(p => p.State == InstanceState.Closed));
            var scope = Workspace.InstancesInScope().ToHashSet();
            Sync(Tabs, Pages.Where(p => scope.Contains(p.Id)));
            foreach (var page in all)
            {
                page.IsActive = page.Id == Workspace.Layout.ActiveInstance;
                page.IsSelected &= page.State != InstanceState.Closed;
                page.Refresh();
            }

            Sync(Collections,
            [
                new CollectionItem(null, "All pages", Pages.Count),
                .. Workspace.Collections.Select(c => new CollectionItem(c.Id, c.Name, c.Members.Count)),
            ]);
            SelectedCollection = Collections.FirstOrDefault(c => c.Id == Workspace.Layout.ActiveCollection);
            SelectedTab = Tabs.FirstOrDefault(p => p.IsActive);
        }
        finally
        {
            _refreshing = false;
        }

        RefreshAddress();
        RefreshCounts();
        OnPropertyChanged(nameof(IsGrid));
        OnPropertyChanged(nameof(IsTabs));
        OnPropertyChanged(nameof(IsEmpty));
        ApplyPlacement();
        ScheduleSave();
    }

    private void ApplyPlacement()
    {
        var visible = _minimized ? [] : Workspace.VisibleInstances();
        PlacementChanged?.Invoke(this, [.. visible.Select(id => id.Value.ToString("N"))]);
        Instances.SetVisible(visible);
    }

    /// <summary>Follows the active page, but leaves alone what the user is typing until the page moves.</summary>
    private void RefreshAddress()
    {
        var address = Workspace.Layout.ActiveInstance is { } id
            ? Workspace.GetInstance(id).CurrentUri.AbsoluteUri
            : "";
        if (address != _shownAddress)
        {
            _shownAddress = address;
            AddressText = address;
        }
    }

    private void RefreshCounts()
    {
        var states = Workspace.Instances.CountBy(i => i.State).ToDictionary();
        int Count(params InstanceState[] of) => of.Sum(s => states.GetValueOrDefault(s));
        var summary =
            $"{Count(InstanceState.LiveVisible, InstanceState.LiveBackground)} live " +
            $"({Count(InstanceState.LiveVisible)} visible, {Count(InstanceState.LiveBackground)} in the background)";
        AddPart(Count(InstanceState.Created, InstanceState.Starting, InstanceState.Navigating, InstanceState.Recovering), "loading");
        AddPart(Count(InstanceState.PausedByUser), "paused");
        AddPart(Count(InstanceState.Faulted), "not working");
        LiveSummary = summary;

        var selected = SelectedIdentity?.Id;
        Sync(Identities, Workspace.Identities.Select(i => new IdentityItem(
            i.Id, i.DisplayName,
            Workspace.Instances.Count(p => p.ProfileId == i.ProfileId && p.State.IsLive()),
            string.Join("\n", Workspace.Bindings.Where(b => b.IdentityId == i.Id)
                .Select(b => $"{b.AccountLabel} on {b.SiteOrigin}")))));
        SelectedIdentity = Identities.FirstOrDefault(i => i.Id == selected);

        void AddPart(int count, string what)
        {
            if (count > 0)
            {
                summary += $", {count} {what}";
            }
        }
    }

    private void ObserveResources()
    {
        var now = _resources.Observe();
        ResourceSummary = string.Create(CultureInfo.CurrentCulture,
            $"{now.PrivateBytes / 1048576.0:N0} MB private in {now.BrowserProcessCount + 1} processes, CPU {now.CpuPercent ?? 0:N0}%");
        PressureWarning = now.IsUnderMemoryPressure
            ? $"The computer's memory is {now.SystemMemoryLoadPercent}% full. Azure closes nothing by itself. " +
              "You can keep going, or pause or close pages you do not need."
            : "";
        if (now.IsUnderMemoryPressure != _pressureLogged)
        {
            _pressureLogged = now.IsUnderMemoryPressure;
            LogPressure(now.IsUnderMemoryPressure, now.SystemMemoryLoadPercent ?? 0, now.PrivateBytes, now.BrowserProcessCount);
        }
    }

    private void ScheduleSave()
    {
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private static void Sync<T>(ObservableCollection<T> shown, IEnumerable<T> wanted)
    {
        var target = wanted.ToList();
        if (!shown.SequenceEqual(target))
        {
            shown.Clear();
            target.ForEach(shown.Add);
        }
    }

    [LoggerMessage(LogLevel.Error, "The workspace could not be saved")]
    private partial void LogSaveFailed(Exception error);

    [LoggerMessage(LogLevel.Warning, "Memory pressure {UnderPressure}: system {LoadPercent}%, Azure {PrivateBytes} bytes in {ProcessCount} browser processes")]
    private partial void LogPressure(bool underPressure, int loadPercent, long privateBytes, int processCount);
}
