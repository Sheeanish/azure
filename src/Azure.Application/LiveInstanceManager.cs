using Azure.Browser.Abstractions;
using Azure.Domain;
using Microsoft.Extensions.Logging;

namespace Azure.Application;

/// <summary>
/// Owns the browser view behind each instance and drives its lifecycle. A view is released only by
/// pausing, closing, recovering from an engine exit, or shutting down. Nothing here reacts to layout or
/// memory by releasing a page.
/// </summary>
/// <remarks>Use it from one thread that has a synchronization context, normally the UI thread.</remarks>
public sealed partial class LiveInstanceManager : IAsyncDisposable
{
    private readonly Dictionary<InstanceId, Slot> _slots = [];
    private readonly Workspace _workspace;
    private readonly IBrowserRuntime _runtime;
    private readonly LiveInstanceOptions _options;
    private readonly TimeProvider _time;
    private readonly ILogger _logger;
    private readonly SemaphoreSlim _startGate;
    private readonly int _ownerThread = Environment.CurrentManagedThreadId;
    private HashSet<InstanceId> _visible = [];
    private bool _disposed;

    public LiveInstanceManager(
        Workspace workspace,
        IBrowserRuntime runtime,
        ILogger<LiveInstanceManager> logger,
        LiveInstanceOptions? options = null,
        TimeProvider? time = null)
    {
        _workspace = workspace;
        _runtime = runtime;
        _logger = logger;
        _options = options ?? new LiveInstanceOptions();
        _time = time ?? TimeProvider.System;
        _startGate = new SemaphoreSlim(_options.ConcurrentStarts);
    }

    /// <summary>The state, address, title or responsiveness of an instance changed.</summary>
    public event EventHandler<InstanceId>? InstanceChanged;

    /// <summary>A page asked to open a link in a new page that uses the same profile.</summary>
    public event EventHandler<NewPageRequest>? NewPageRequested;

    /// <summary>Controllers that exist now, whether or not their page is live.</summary>
    public int ResidentCount => _slots.Values.Count(s => s.View is not null);

    public ILiveBrowserView? GetView(InstanceId id) => _slots.GetValueOrDefault(id)?.View;

    public bool IsUnresponsive(InstanceId id) => _slots.GetValueOrDefault(id)?.Unresponsive ?? false;

    /// <summary>Why the last navigation or start failed, in words that are safe to show.</summary>
    public string? GetFaultDetail(InstanceId id) => _slots.GetValueOrDefault(id)?.FaultDetail;

    /// <summary>Starts every instance that is waiting to start and returns when each has settled.</summary>
    public Task StartAllAsync(CancellationToken cancellationToken = default) =>
        Task.WhenAll(_workspace.Instances
            .Where(i => i.State == InstanceState.Created)
            .Select(i => StartAsync(i.Id, cancellationToken))
            .ToList());

    /// <summary>
    /// Creates the view and loads the page. Returns when the page is live or has faulted, so read the
    /// returned state. Also resumes a paused page, which loads again from its last address.
    /// </summary>
    public async Task<InstanceState> StartAsync(InstanceId id, CancellationToken cancellationToken = default)
    {
        var slot = Enter(id);
        using (await slot.LockAsync(cancellationToken))
        {
            await StartCoreAsync(slot, cancellationToken);
        }

        return await slot.Settled.WaitAsync(cancellationToken);
    }

    /// <summary>Loads another address in the same page.</summary>
    public async Task<InstanceState> NavigateAsync(
        InstanceId id, Uri uri, CancellationToken cancellationToken = default)
    {
        var slot = Enter(id);
        WebAddress.Require(uri);
        if (slot.View is null)
        {
            throw new DomainException("Start or resume this page first.");
        }

        RequestNavigation(slot, uri, view => view.Navigate(uri));
        return await slot.Settled.WaitAsync(cancellationToken);
    }

    public void GoBack(InstanceId id) => Enter(id).View?.GoBack();

    public void GoForward(InstanceId id) => Enter(id).View?.GoForward();

    public void Reload(InstanceId id) => Enter(id).View?.Reload();

    public void StopLoading(InstanceId id) => Enter(id).View?.Stop();

    public void SetMuted(InstanceId id, bool muted)
    {
        var slot = Enter(id);
        slot.Instance.IsMuted = muted;
        if (slot.View is { } view)
        {
            view.IsMuted = muted;
        }

        Notify(slot);
    }

    /// <summary>
    /// Says which instances the layout now shows. It moves live pages between LiveVisible and
    /// LiveBackground and touches nothing else.
    /// </summary>
    public void SetVisible(IEnumerable<InstanceId> visible)
    {
        VerifyThread();
        _visible = [.. visible];
        foreach (var instance in _workspace.Instances.Where(i => i.State.IsLive()))
        {
            var wanted = LiveStateFor(instance.Id);
            if (instance.State != wanted)
            {
                instance.TransitionTo(wanted);
                Notify(GetSlot(instance));
            }
        }
    }

    /// <summary>Releases the page's controller because the user asked. Its login stays in the profile.</summary>
    public async Task PauseAsync(InstanceId id)
    {
        var slot = Enter(id);
        using (await slot.LockAsync(CancellationToken.None))
        {
            slot.Instance.TransitionTo(InstanceState.PausedByUser);
            slot.Settle();
            Notify(slot);
            await ReleaseViewAsync(slot);
        }
    }

    /// <summary>Closes the page. It works in every state, including while the page is starting.</summary>
    public async Task CloseAsync(InstanceId id)
    {
        var slot = Enter(id);
        if (slot.Instance.State == InstanceState.Closed)
        {
            return;
        }

        if (slot.Instance.State != InstanceState.Closing)
        {
            slot.Instance.TransitionTo(InstanceState.Closing);
            slot.Settle();
            Notify(slot);
        }

        slot.CancelStart();
        using (await slot.LockAsync(CancellationToken.None))
        {
            if (slot.Instance.State != InstanceState.Closing)
            {
                return;
            }

            await ReleaseViewAsync(slot);
            slot.Instance.TransitionTo(InstanceState.Closed);
            Notify(slot);
        }
    }

    /// <summary>Opens a closed page again under the same ID. It loads anew from its last address.</summary>
    public Task<InstanceState> RestoreAsync(InstanceId id, CancellationToken cancellationToken = default)
    {
        var slot = Enter(id);
        slot.Instance.TransitionTo(InstanceState.Created);
        Notify(slot);
        return StartAsync(id, cancellationToken);
    }

    /// <summary>
    /// Tries a faulted page again. It reuses the controller when that survived, and otherwise creates a
    /// new one on the same profile.
    /// </summary>
    public async Task<InstanceState> RecoverAsync(InstanceId id, CancellationToken cancellationToken = default)
    {
        var slot = Enter(id);
        using (await slot.LockAsync(cancellationToken))
        {
            var pageExited = slot.Instance.Fault == FaultReason.PageProcessExited;
            slot.Instance.TransitionTo(InstanceState.Recovering);
            slot.Unresponsive = false;
            Notify(slot);
            if (slot.View is null)
            {
                await StartCoreAsync(slot, cancellationToken);
            }
            else if (pageExited)
            {
                RequestNavigation(slot, slot.Instance.CurrentUri, view => view.Reload());
            }
            else
            {
                RequestNavigation(slot, slot.Instance.CurrentUri, view => view.Navigate(slot.Instance.CurrentUri));
            }
        }

        return await slot.Settled.WaitAsync(cancellationToken);
    }

    /// <summary>
    /// Releases every controller at shutdown. Save the workspace first: this does not record the pages
    /// as closed, so they are restored at the next start.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        VerifyThread();
        _disposed = true;
        foreach (var slot in _slots.Values)
        {
            slot.CancelStart();
        }

        foreach (var slot in _slots.Values.ToList())
        {
            using (await slot.LockAsync(CancellationToken.None))
            {
                await ReleaseViewAsync(slot);
                slot.Settle();
            }
        }
    }

    private async Task StartCoreAsync(Slot slot, CancellationToken cancellationToken)
    {
        var instance = slot.Instance;
        instance.TransitionTo(InstanceState.Starting);
        slot.FaultDetail = null;
        slot.Unresponsive = false;
        slot.BeginSettling();
        Notify(slot);

        using var start = slot.BeginStart(cancellationToken);
        ILiveBrowserView? view = null;
        try
        {
            await _startGate.WaitAsync(start.Token);
            try
            {
                using var timeout = new CancellationTokenSource(_options.StartTimeout, _time);
                using var both = CancellationTokenSource.CreateLinkedTokenSource(start.Token, timeout.Token);
                var profile = _workspace.GetProfile(instance.ProfileId);
                view = await _runtime.CreateViewAsync(
                    new BrowserViewRequest(instance.Id.Value.ToString("N"), profile.EngineProfileName), both.Token);
            }
            finally
            {
                _startGate.Release();
            }

            start.Token.ThrowIfCancellationRequested();
            if (view.ProfileName != _workspace.GetProfile(instance.ProfileId).EngineProfileName)
            {
                // Showing a page with another account's login is worse than showing no page.
                throw new BrowserStartException("The browser attached the page to the wrong profile.");
            }
        }
        catch (Exception error)
        {
            if (view is not null)
            {
                await view.DisposeAsync();
            }

            if (instance.State != InstanceState.Starting)
            {
                return; // The user closed the page while it was starting.
            }

            LogStartFailed(error.GetType().Name, instance.Id.Value);
            Fail(slot, FaultReason.StartFailed, error switch
            {
                BrowserStartException => error.Message,
                OperationCanceledException when cancellationToken.IsCancellationRequested || _disposed =>
                    "Starting the page was cancelled.",
                OperationCanceledException => "The browser took too long to start.",
                _ => "The browser could not start this page.",
            });
            return;
        }

        slot.View = view;
        Subscribe(slot, view);
        view.IsMuted = instance.IsMuted;
        RequestNavigation(slot, instance.CurrentUri, v => v.Navigate(instance.CurrentUri));
    }

    private void RequestNavigation(Slot slot, Uri uri, Action<ILiveBrowserView> navigate)
    {
        var view = slot.View!;
        if (slot.Instance.State.IsLive() && uri.Fragment.Length > 0 && SameDocument(uri, view.Address))
        {
            navigate(view); // Moves within the loaded page, so the page stays live.
            return;
        }

        BeginNavigating(slot, navigationId: null);
        slot.Instance.RecordAddress(uri);
        Notify(slot);
        try
        {
            navigate(view);
        }
        catch (Exception error) when (error is InvalidOperationException or ArgumentException
            or System.Runtime.InteropServices.COMException)
        {
            LogNavigationRefused(error.GetType().Name, slot.Instance.Id.Value);
            Fail(slot, FaultReason.NavigationFailed, "The browser refused to open this address.");
        }
    }

    /// <param name="navigationId">
    /// Null until the engine reports the start. Until then, events of an earlier load must not count.
    /// </param>
    private void BeginNavigating(Slot slot, ulong? navigationId)
    {
        if (slot.Instance.State != InstanceState.Navigating)
        {
            slot.Instance.TransitionTo(InstanceState.Navigating);
        }

        slot.NavigationId = navigationId;
        slot.FaultDetail = null;
        slot.BeginSettling();
        _ = WatchTimeoutAsync(slot, slot.RestartTimeout());
    }

    private async Task WatchTimeoutAsync(Slot slot, CancellationToken stop)
    {
        try
        {
            await Task.Delay(_options.NavigationTimeout, _time, stop);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (!stop.IsCancellationRequested && slot.Instance.State == InstanceState.Navigating)
        {
            Fail(slot, FaultReason.NavigationTimedOut, "The page took too long to load.");
        }
    }

    private void Subscribe(Slot slot, ILiveBrowserView view)
    {
        // Events of a released view are ignored, because the slot no longer holds it.
        view.NavigationStarted += (_, e) => On(e, OnNavigationStarted);
        view.DocumentReady += (_, e) => On(e, OnDocumentReady);
        view.NavigationFailed += (_, e) => On(e, OnNavigationFailed);
        view.Failed += (_, e) => On(e, OnBrowserFailed);
        view.DetailsChanged += (_, e) => On(e, OnDetailsChanged);
        view.NewPageRequested += (_, uri) => On(uri, (s, u) =>
        {
            if (WebAddress.IsWebsite(u))
            {
                NewPageRequested?.Invoke(this, new NewPageRequest(s.Instance.Id, u));
            }
        });

        void On<T>(T args, Action<Slot, T> handler)
        {
            if (ReferenceEquals(slot.View, view) && slot.Instance.State != InstanceState.Closing)
            {
                handler(slot, args);
            }
        }
    }

    private void OnNavigationStarted(Slot slot, PageNavigation navigation)
    {
        BeginNavigating(slot, navigation.NavigationId);
        if (navigation.Uri is { } uri)
        {
            slot.Instance.RecordAddress(uri);
        }

        Notify(slot);
    }

    private void OnDocumentReady(Slot slot, PageNavigation navigation)
    {
        if (slot.NavigationId != navigation.NavigationId || slot.Instance.State.IsLive())
        {
            return;
        }

        if (slot.Instance.State == InstanceState.Faulted)
        {
            if (slot.Instance.Fault != FaultReason.NavigationTimedOut)
            {
                return;
            }

            slot.Instance.TransitionTo(InstanceState.Navigating); // Slow, but it arrived.
        }

        GoLive(slot);
    }

    private void OnNavigationFailed(Slot slot, PageNavigationFailure failure)
    {
        if (slot.NavigationId != failure.NavigationId)
        {
            return;
        }

        if (failure.PreviousPageRemains && slot.HasLoadedPage && slot.Instance.State == InstanceState.Navigating)
        {
            GoLive(slot);
            return;
        }

        LogNavigationFailed(failure.Reason, slot.Instance.Id.Value);
        Fail(slot, FaultReason.NavigationFailed, $"The page did not load ({failure.Reason}).");
    }

    private void OnBrowserFailed(Slot slot, BrowserFailure failure)
    {
        LogBrowserFailure(failure.Kind, failure.Detail, slot.Instance.Id.Value);
        switch (failure.Kind)
        {
            case BrowserFailureKind.PageExited:
                Fail(slot, FaultReason.PageProcessExited, "The page stopped working.");
                break;
            case BrowserFailureKind.BrowserExited:
                Fail(slot, FaultReason.BrowserProcessExited, "The browser engine stopped working.");
                _ = ReleaseViewAsync(slot);
                break;
            case BrowserFailureKind.PageUnresponsive:
                slot.Unresponsive = true;
                Notify(slot);
                break;
        }
    }

    private void OnDetailsChanged(Slot slot, EventArgs args)
    {
        if (slot.Instance.State.IsLive() && slot.View!.Address is { } address)
        {
            slot.Instance.RecordAddress(address);
        }

        slot.Unresponsive = false;
        Notify(slot);
    }

    private void GoLive(Slot slot)
    {
        slot.StopTimeout();
        slot.HasLoadedPage = true;
        slot.Unresponsive = false;
        slot.FaultDetail = null;
        slot.Instance.TransitionTo(LiveStateFor(slot.Instance.Id));
        if (slot.View!.Address is { } address)
        {
            slot.Instance.RecordAddress(address);
        }

        slot.Settle();
        Notify(slot);
    }

    private void Fail(Slot slot, FaultReason reason, string detail)
    {
        slot.StopTimeout();
        slot.HasLoadedPage = false;
        slot.FaultDetail = detail;
        slot.Instance.Fail(reason);
        slot.Settle();
        Notify(slot);
    }

    private async Task ReleaseViewAsync(Slot slot)
    {
        slot.StopTimeout();
        slot.HasLoadedPage = false;
        slot.NavigationId = null;
        if (slot.View is not { } view)
        {
            return;
        }

        slot.View = null;
        try
        {
            await view.DisposeAsync();
        }
        catch (Exception error) when (error is InvalidOperationException
            or System.Runtime.InteropServices.COMException)
        {
            LogReleaseFailed(error.GetType().Name, slot.Instance.Id.Value);
        }
    }

    private InstanceState LiveStateFor(InstanceId id) =>
        _visible.Contains(id) ? InstanceState.LiveVisible : InstanceState.LiveBackground;

    private static bool SameDocument(Uri a, Uri? b) =>
        b is not null && a.GetLeftPart(UriPartial.Query) == b.GetLeftPart(UriPartial.Query);

    private void Notify(Slot slot) => InstanceChanged?.Invoke(this, slot.Instance.Id);

    private Slot Enter(InstanceId id)
    {
        VerifyThread();
        ObjectDisposedException.ThrowIf(_disposed, this);
        return GetSlot(_workspace.GetInstance(id));
    }

    private Slot GetSlot(LiveWebsiteInstance instance)
    {
        if (!_slots.TryGetValue(instance.Id, out var slot))
        {
            _slots[instance.Id] = slot = new Slot(instance);
        }

        return slot;
    }

    /// <summary>Drops the bookkeeping of a page that the workspace has forgotten.</summary>
    public void Forget(InstanceId id)
    {
        VerifyThread();
        if (_slots.TryGetValue(id, out var slot) && slot.View is null)
        {
            _slots.Remove(id);
        }
    }

    private void VerifyThread()
    {
        if (Environment.CurrentManagedThreadId != _ownerThread)
        {
            throw new InvalidOperationException("Use the live-instance manager from the thread that created it.");
        }
    }

    [LoggerMessage(LogLevel.Error, "Page {InstanceId} could not start: {Error}")]
    private partial void LogStartFailed(string error, Guid instanceId);

    [LoggerMessage(LogLevel.Warning, "Page {InstanceId} could not begin a navigation: {Error}")]
    private partial void LogNavigationRefused(string error, Guid instanceId);

    [LoggerMessage(LogLevel.Warning, "Page {InstanceId} did not load: {Reason}")]
    private partial void LogNavigationFailed(string reason, Guid instanceId);

    [LoggerMessage(LogLevel.Error, "Browser failure {Kind} ({Detail}) in page {InstanceId}")]
    private partial void LogBrowserFailure(BrowserFailureKind kind, string detail, Guid instanceId);

    [LoggerMessage(LogLevel.Warning, "Page {InstanceId} was not released cleanly: {Error}")]
    private partial void LogReleaseFailed(string error, Guid instanceId);

    private sealed class Slot(LiveWebsiteInstance instance)
    {
        private readonly SemaphoreSlim _lock = new(1);
        private TaskCompletionSource<InstanceState> _settled = NewSettled();
        private CancellationTokenSource? _start;
        private CancellationTokenSource? _timeout;

        public LiveWebsiteInstance Instance { get; } = instance;

        public ILiveBrowserView? View { get; set; }

        public ulong? NavigationId { get; set; }

        /// <summary>A page that reached readiness is on screen, unless a later load has replaced it.</summary>
        public bool HasLoadedPage { get; set; }

        public bool Unresponsive { get; set; }

        public string? FaultDetail { get; set; }

        /// <summary>Completes when the page is live, faulted, paused or closing.</summary>
        public Task<InstanceState> Settled => _settled.Task;

        public void BeginSettling()
        {
            if (_settled.Task.IsCompleted)
            {
                _settled = NewSettled();
            }
        }

        public void Settle() => _settled.TrySetResult(Instance.State);

        public async Task<IDisposable> LockAsync(CancellationToken cancellationToken)
        {
            await _lock.WaitAsync(cancellationToken);
            return new Releaser(_lock);
        }

        public CancellationTokenSource BeginStart(CancellationToken cancellationToken) =>
            _start = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        public void CancelStart()
        {
            try
            {
                _start?.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // The start already finished.
            }
        }

        public CancellationToken RestartTimeout()
        {
            StopTimeout();
            _timeout = new CancellationTokenSource();
            return _timeout.Token;
        }

        public void StopTimeout()
        {
            _timeout?.Cancel();
            _timeout?.Dispose();
            _timeout = null;
        }

        private static TaskCompletionSource<InstanceState> NewSettled() =>
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        private sealed class Releaser(SemaphoreSlim semaphore) : IDisposable
        {
            public void Dispose() => semaphore.Release();
        }
    }
}

public sealed record NewPageRequest(InstanceId Source, Uri Uri);
