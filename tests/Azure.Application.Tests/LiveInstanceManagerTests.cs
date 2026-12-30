using Azure.Browser.Abstractions;
using Azure.Domain;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Azure.Application.Tests;

public sealed class LiveInstanceManagerTests
{
    private static readonly Uri Site = new("https://site.example/");
    private static readonly Uri Other = new("https://site.example/other");
    private readonly Workspace _workspace = Workspace.CreateNew();
    private readonly FakeBrowserRuntime _runtime = new();
    private readonly FakeTimeProvider _time = new();

    [Fact]
    public void Twenty_pages_become_live_together_and_starts_are_paced() => Run(async manager =>
    {
        var pages = AddPages(20);
        manager.SetVisible(pages.Take(5).Select(p => p.Id));

        await manager.StartAllAsync();

        Assert.Equal(20, _workspace.LiveCount);
        Assert.Equal(20, manager.ResidentCount);
        Assert.Equal(20, _runtime.Resident.Select(v => v.ProfileName).Distinct().Count());
        Assert.Equal(5, pages.Count(p => p.State == InstanceState.LiveVisible));
        Assert.InRange(_runtime.MostCreatingAtOnce, 2, 4);
    });

    [Fact]
    public void Pages_of_one_identity_attach_to_the_same_profile() => Run(async manager =>
    {
        var identity = _workspace.AddIdentity("Shared", _time.GetUtcNow());
        _workspace.AddInstance(identity.Id, Site, _time.GetUtcNow());
        _workspace.AddInstance(identity.Id, Other, _time.GetUtcNow());

        await manager.StartAllAsync();

        var expected = _workspace.GetProfile(identity.ProfileId).EngineProfileName;
        Assert.Equal([expected, expected], _runtime.Created.Select(v => v.ProfileName));
    });

    [Fact]
    public void A_view_attached_to_the_wrong_profile_is_released_and_never_shown() => Run(async manager =>
    {
        _runtime.ForcedProfile = "somebody-else";
        var page = AddPages(1)[0];

        Assert.Equal(InstanceState.Faulted, await manager.StartAsync(page.Id));

        Assert.Equal(FaultReason.StartFailed, page.Fault);
        Assert.Empty(_runtime.Resident);
    });

    [Fact]
    public void Layout_changes_never_touch_a_browser_view() => Run(async manager =>
    {
        var pages = AddPages(6);
        var collection = _workspace.AddCollection("Half");
        pages.Take(3).ToList().ForEach(p => _workspace.AddToCollection(collection.Id, p.Id));
        await manager.StartAllAsync();
        var views = pages.Select(p => manager.GetView(p.Id)).ToList();
        var calls = _runtime.Created.Sum(v => v.Calls.Count);

        void Apply() => manager.SetVisible(_workspace.VisibleInstances());
        Apply();
        _workspace.SetLayoutMode(LayoutMode.Tabs);
        foreach (var page in pages)
        {
            _workspace.Activate(page.Id);
            Apply();
            Assert.Equal(InstanceState.LiveVisible, page.State);
            Assert.Equal(5, pages.Count(p => p.State == InstanceState.LiveBackground));
        }

        _workspace.ShowCollection(collection.Id);
        Apply();
        _workspace.SetLayoutMode(LayoutMode.Grid);
        _workspace.MoveInstance(pages[5].Id, 0);
        Apply();
        _workspace.RemoveCollection(collection.Id);
        Apply();

        Assert.Equal(6, _workspace.LiveCount);
        Assert.Equal(6, _runtime.Created.Count);
        Assert.Equal(views, pages.Select(p => manager.GetView(p.Id)));
        Assert.Equal(calls, _runtime.Created.Sum(v => v.Calls.Count));
    });

    [Fact]
    public void A_page_is_not_live_before_its_own_navigation_is_ready() => Run(async manager =>
    {
        _runtime.AutoLoad = false;
        var page = AddPages(1)[0];
        var start = manager.StartAsync(page.Id);
        var view = await ViewOf(manager, page);
        Assert.Equal(InstanceState.Navigating, page.State);

        var first = view.Begin(Site);
        view.Begin(Other); // A redirect by script replaces the first load.
        view.Ready(first);
        Assert.Equal(InstanceState.Navigating, page.State);
        Assert.False(start.IsCompleted);

        view.Ready();
        Assert.Equal(InstanceState.LiveBackground, await start);
        Assert.Equal(Other, page.CurrentUri);
    });

    [Fact]
    public void The_previous_load_cannot_make_a_newly_requested_address_live() => Run(async manager =>
    {
        _runtime.AutoLoad = false;
        var page = AddPages(1)[0];
        _ = manager.StartAsync(page.Id);
        var view = await ViewOf(manager, page);
        view.Begin(Site);

        _ = manager.NavigateAsync(page.Id, Other);
        view.Ready(); // Belongs to the first address.

        Assert.Equal(InstanceState.Navigating, page.State);
    });

    [Fact]
    public void A_failed_navigation_is_a_fault_and_recovery_reuses_the_controller() => Run(async manager =>
    {
        _runtime.AutoLoad = false;
        var page = AddPages(1)[0];
        var start = manager.StartAsync(page.Id);
        var view = await ViewOf(manager, page);
        view.Begin(Site);
        view.FailNavigation("HostNameNotResolved");
        Assert.Equal(InstanceState.Faulted, await start);
        Assert.Equal(FaultReason.NavigationFailed, page.Fault);
        Assert.Contains("HostNameNotResolved", manager.GetFaultDetail(page.Id));
        Assert.Equal(0, _workspace.LiveCount);

        var recover = manager.RecoverAsync(page.Id);
        view.Begin(Site);
        view.Ready();
        Assert.Equal(InstanceState.LiveBackground, await recover);
        Assert.Single(_runtime.Created);
    });

    [Fact]
    public void A_download_leaves_the_current_page_live() => Run(async manager =>
    {
        var page = AddPages(1)[0];
        await manager.StartAllAsync();
        var view = (FakeView)manager.GetView(page.Id)!;

        view.Begin(new Uri("https://site.example/file.zip"));
        Assert.Equal(InstanceState.Navigating, page.State);
        view.FailNavigation("ConnectionAborted", previousRemains: true);

        Assert.Equal(InstanceState.LiveBackground, page.State);
        Assert.Equal(Site, page.CurrentUri);
    });

    [Fact]
    public void A_slow_page_times_out_and_still_becomes_live_when_it_arrives() => Run(async manager =>
    {
        _runtime.AutoLoad = false;
        var page = AddPages(1)[0];
        var start = manager.StartAsync(page.Id);
        var view = await ViewOf(manager, page);
        view.Begin(Site);

        _time.Advance(TimeSpan.FromSeconds(61));
        Assert.Equal(InstanceState.Faulted, await start);
        Assert.Equal(FaultReason.NavigationTimedOut, page.Fault);
        Assert.False(view.IsDisposed);

        view.Ready();
        Assert.Equal(InstanceState.LiveBackground, page.State);
    });

    [Fact]
    public void A_page_crash_faults_only_that_page_and_waits_for_the_user() => Run(async manager =>
    {
        var pages = AddPages(3);
        await manager.StartAllAsync();
        var view = (FakeView)manager.GetView(pages[1].Id)!;

        view.Crash(BrowserFailureKind.PageExited);

        Assert.Equal(FaultReason.PageProcessExited, pages[1].Fault);
        Assert.Equal(2, _workspace.LiveCount);
        Assert.DoesNotContain("reload", view.Calls);

        Assert.Equal(InstanceState.LiveBackground, await manager.RecoverAsync(pages[1].Id));
        Assert.Contains("reload", view.Calls);
        Assert.Equal(3, _runtime.Created.Count);
    });

    [Fact]
    public void After_an_engine_crash_recovery_creates_a_new_view_on_the_same_profile() => Run(async manager =>
    {
        var pages = AddPages(2);
        await manager.StartAllAsync();
        foreach (var view in _runtime.Created.ToList())
        {
            view.Crash(BrowserFailureKind.BrowserExited);
        }

        Assert.All(pages, p => Assert.Equal(FaultReason.BrowserProcessExited, p.Fault));
        Assert.Equal(0, manager.ResidentCount);

        Assert.Equal(InstanceState.LiveBackground, await manager.RecoverAsync(pages[0].Id));
        Assert.Equal(_runtime.Created[0].ProfileName, _runtime.Resident.Single().ProfileName);
        Assert.Equal(InstanceState.Faulted, pages[1].State);
    });

    [Fact]
    public void An_unresponsive_page_is_flagged_but_not_released() => Run(async manager =>
    {
        var page = AddPages(1)[0];
        await manager.StartAllAsync();
        var view = (FakeView)manager.GetView(page.Id)!;
        view.Crash(BrowserFailureKind.PageUnresponsive);
        Assert.True(manager.IsUnresponsive(page.Id));
        Assert.False(view.IsDisposed);
        view.ChangeDetails();
        Assert.False(manager.IsUnresponsive(page.Id));
    });

    [Fact]
    public void Pausing_releases_the_page_and_resuming_loads_it_again() => Run(async manager =>
    {
        var pages = AddPages(2);
        await manager.StartAllAsync();
        await manager.NavigateAsync(pages[0].Id, Other);

        await manager.PauseAsync(pages[0].Id);
        Assert.Equal(InstanceState.PausedByUser, pages[0].State);
        Assert.Equal(1, _workspace.LiveCount);
        Assert.Equal(1, manager.ResidentCount);

        await manager.StartAsync(pages[0].Id);
        Assert.Equal(2, _workspace.LiveCount);
        Assert.Equal($"navigate {Other}", _runtime.Created[^1].Calls[0]);
        Assert.Equal(_runtime.Created[0].ProfileName, _runtime.Created[^1].ProfileName);
    });

    [Fact]
    public void Closing_one_page_leaves_a_page_on_the_same_profile_alone() => Run(async manager =>
    {
        var identity = _workspace.AddIdentity("Shared", _time.GetUtcNow());
        var a = _workspace.AddInstance(identity.Id, Site, _time.GetUtcNow());
        var b = _workspace.AddInstance(identity.Id, Site, _time.GetUtcNow());
        await manager.StartAllAsync();

        await Task.WhenAll(manager.CloseAsync(a.Id), manager.CloseAsync(a.Id));

        Assert.Equal(InstanceState.Closed, a.State);
        Assert.Equal(InstanceState.LiveBackground, b.State);
        Assert.Single(_runtime.Resident);

        Assert.Equal(InstanceState.LiveBackground, await manager.RestoreAsync(a.Id));
        Assert.Equal(3, _runtime.Created.Count);
    });

    [Fact]
    public void A_page_can_be_closed_while_it_is_starting() => Run(async manager =>
    {
        _runtime.BeforeCreate = token => Task.Delay(Timeout.Infinite, token);
        var page = AddPages(1)[0];
        var start = manager.StartAsync(page.Id);
        Assert.Equal(InstanceState.Starting, page.State);

        await manager.CloseAsync(page.Id);

        await start;
        Assert.Equal(InstanceState.Closed, page.State);
        Assert.Empty(_runtime.Created);
    });

    [Fact]
    public void An_engine_that_finishes_after_the_close_does_not_leave_a_view_behind() => Run(async manager =>
    {
        var gate = new TaskCompletionSource();
        _runtime.BeforeCreate = _ => gate.Task;
        var page = AddPages(1)[0];
        _ = manager.StartAsync(page.Id);
        await Task.Yield();
        var close = manager.CloseAsync(page.Id);
        gate.SetResult();
        await close;

        Assert.Equal(InstanceState.Closed, page.State);
        Assert.Empty(_runtime.Resident);
    });

    [Fact]
    public void An_engine_that_cannot_start_faults_the_page_and_can_be_retried() => Run(async manager =>
    {
        _runtime.BeforeCreate = _ => throw new BrowserStartException("WebView2 is not installed.");
        var page = AddPages(1)[0];
        Assert.Equal(InstanceState.Faulted, await manager.StartAsync(page.Id));
        Assert.Equal("WebView2 is not installed.", manager.GetFaultDetail(page.Id));

        _runtime.BeforeCreate = null;
        Assert.Equal(InstanceState.LiveBackground, await manager.RecoverAsync(page.Id));
    });

    [Fact]
    public void An_engine_start_that_hangs_faults_after_the_timeout() => Run(async manager =>
    {
        _runtime.BeforeCreate = token => Task.Delay(Timeout.Infinite, token);
        var page = AddPages(1)[0];
        var start = manager.StartAsync(page.Id);
        await Task.Yield();
        _time.Advance(TimeSpan.FromSeconds(61));
        Assert.Equal(InstanceState.Faulted, await start);
        Assert.Equal(FaultReason.StartFailed, page.Fault);
    });

    [Fact]
    public void Events_of_a_released_view_are_ignored() => Run(async manager =>
    {
        var page = AddPages(1)[0];
        await manager.StartAllAsync();
        var view = (FakeView)manager.GetView(page.Id)!;
        await manager.PauseAsync(page.Id);
        view.Begin(Other);
        view.Ready();
        view.Crash(BrowserFailureKind.PageExited);
        Assert.Equal(InstanceState.PausedByUser, page.State);
    });

    [Fact]
    public void Shutdown_releases_every_view_and_does_not_record_pages_as_closed() => Run(async manager =>
    {
        var pages = AddPages(3);
        await manager.StartAllAsync();
        await manager.DisposeAsync();
        Assert.Empty(_runtime.Resident);
        Assert.All(pages, p => Assert.NotEqual(InstanceState.Closed, p.State));
    });

    [Fact]
    public void Muting_applies_to_the_view_and_survives_a_restart_of_the_page() => Run(async manager =>
    {
        var page = AddPages(1)[0];
        await manager.StartAllAsync();
        manager.SetMuted(page.Id, true);
        Assert.True(manager.GetView(page.Id)!.IsMuted);
        await manager.PauseAsync(page.Id);
        await manager.StartAsync(page.Id);
        Assert.True(manager.GetView(page.Id)!.IsMuted);
    });

    [Fact]
    public void Links_to_other_schemes_do_not_open_a_page() => Run(async manager =>
    {
        var page = AddPages(1)[0];
        await manager.StartAllAsync();
        var requests = new List<NewPageRequest>();
        manager.NewPageRequested += (_, r) => requests.Add(r);
        var view = (FakeView)manager.GetView(page.Id)!;
        view.RequestNewPage(new Uri("file:///C:/secret"));
        view.RequestNewPage(Other);
        Assert.Equal([new NewPageRequest(page.Id, Other)], requests);
    });

    private void Run(Func<LiveInstanceManager, Task> test) => UiThread.Run(async () =>
    {
        await using var manager = new LiveInstanceManager(
            _workspace, _runtime, NullLogger<LiveInstanceManager>.Instance, time: _time);
        await test(manager);
    });

    private List<LiveWebsiteInstance> AddPages(int count) =>
        [.. Enumerable.Range(1, count).Select(i => _workspace.AddInstance(
            _workspace.AddIdentity($"Account {i}", _time.GetUtcNow()).Id, Site, _time.GetUtcNow()))];

    private static async Task<FakeView> ViewOf(LiveInstanceManager manager, LiveWebsiteInstance page)
    {
        while (manager.GetView(page.Id) is null)
        {
            await Task.Yield();
        }

        return (FakeView)manager.GetView(page.Id)!;
    }
}
