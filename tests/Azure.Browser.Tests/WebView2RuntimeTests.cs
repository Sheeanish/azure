using System.Diagnostics;
using Azure.Application;
using Azure.Browser.WebView2;
using Azure.Domain;
using Azure.Testing;
using Microsoft.Web.WebView2.Core;

namespace Azure.Browser.Tests;

/// <summary>
/// Runs against the real WebView2 Runtime. Each scenario uses a temporary user-data folder and local
/// pages, never a real account.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class WebView2RuntimeTests(BrowserFixture fixture)
{
    private static readonly LiveInstanceOptions ShortTimeout = new() { NavigationTimeout = TimeSpan.FromSeconds(6) };

    [Theory]
    [InlineData(HostingMode.Standard)]
    [InlineData(HostingMode.Composition)]
    public Task Profiles_are_isolated_and_pages_of_one_profile_share_storage(HostingMode mode) => fixture.RunAsync(async () =>
    {
        await using var browser = new BrowserHarness(mode);
        var alice = browser.AddIdentity("Alice");
        var bob = browser.AddIdentity("Bob");
        var nobody = browser.AddIdentity("Nobody");
        var alice1 = browser.AddPage(alice, fixture.Site.Url("social", "/login?as=alice"));
        var bob1 = browser.AddPage(bob, fixture.Site.Url("social", "/login?as=bob"));
        await browser.Manager.StartAllAsync();
        Assert.Equal(2, browser.Workspace.LiveCount);
        await browser.EvalUntilAsync(alice1, "window.stored");
        await browser.EvalUntilAsync(bob1, "window.stored");

        var who = fixture.Site.Url("social", "/whoami");
        var alice2 = browser.AddPage(alice, who);
        var bob2 = browser.AddPage(bob, who);
        var nobody1 = browser.AddPage(nobody, who);
        await browser.Manager.StartAllAsync();
        Assert.Equal(5, browser.Workspace.LiveCount);

        // Cookie, local storage, IndexedDB and Cache Storage, in that order.
        Assert.Equal("\"alice alice alice alice\"", await browser.EvalUntilAsync(alice2, "window.answer"));
        Assert.Equal("\"bob bob bob bob\"", await browser.EvalUntilAsync(bob2, "window.answer"));
        Assert.Equal("\"none none none none\"", await browser.EvalUntilAsync(nobody1, "window.answer"));

        // One folder and one browser process serve three separate profiles.
        Assert.Single(new[] { alice1, bob1, nobody1 }.Select(p => browser.View(p).Core.BrowserProcessId).Distinct());
        Assert.Equal(3, new[] { alice1, alice2, bob1, bob2, nobody1 }
            .Select(p => browser.View(p).Core.Profile.ProfilePath).Distinct().Count());
        Assert.Equal(
            browser.View(alice1).Core.Profile.ProfilePath, browser.View(alice2).Core.Profile.ProfilePath);

        // Closing one page of a shared profile leaves the other one signed in and running.
        await browser.Manager.CloseAsync(alice1.Id);
        Assert.True(alice2.State.IsLive());
        await browser.Manager.NavigateAsync(alice2.Id, who);
        Assert.Equal("\"alice alice alice alice\"", await browser.EvalUntilAsync(alice2, "window.answer"));
    });

    [Theory]
    [InlineData(HostingMode.Standard)]
    [InlineData(HostingMode.Composition)]
    public Task Layout_and_focus_changes_keep_every_page_as_it_was(HostingMode mode) => fixture.RunAsync(async () =>
    {
        await using var browser = new BrowserHarness(mode);
        var pages = Enumerable.Range(1, 5)
            .Select(i => browser.AddPage(browser.AddIdentity($"Account {i}"), fixture.Site.Url($"site{i}", "/plain")))
            .ToList();
        await browser.Manager.StartAllAsync();
        Assert.Equal(5, browser.Workspace.LiveCount);
        var views = pages.Select(p => browser.Manager.GetView(p.Id)).ToList();
        foreach (var page in pages)
        {
            await browser.EvalAsync(page, $"window.marker = '{page.Id.Value}'; typed.value = 'half a sentence'");
        }

        var requests = fixture.Site.PageRequests.Count;
        var collection = browser.Workspace.AddCollection("Two");
        browser.Workspace.AddToCollection(collection.Id, pages[0].Id);
        browser.Workspace.AddToCollection(collection.Id, pages[1].Id);

        browser.Workspace.SetLayoutMode(LayoutMode.Tabs);
        foreach (var page in pages)
        {
            browser.Workspace.Activate(page.Id);
            browser.ApplyLayout();
            await browser.EvalUntilAsync(page, "document.visibilityState === 'visible'");
            Assert.Equal(InstanceState.LiveVisible, page.State);
        }

        await browser.EvalUntilAsync(pages[0], "document.visibilityState === 'hidden'");
        Assert.Equal(InstanceState.LiveBackground, pages[0].State);

        browser.Workspace.SetLayoutMode(LayoutMode.Grid);
        browser.Workspace.ShowCollection(collection.Id);
        browser.ApplyLayout();
        await Task.Delay(300);
        browser.Workspace.ShowCollection(null);
        browser.Workspace.MoveInstance(pages[4].Id, 0);
        browser.ApplyLayout();
        browser.Window.Width = 900;
        await Task.Delay(300);

        Assert.Equal(5, browser.Workspace.LiveCount);
        Assert.Equal(views, pages.Select(p => browser.Manager.GetView(p.Id)));
        Assert.Equal(requests, fixture.Site.PageRequests.Count);
        foreach (var page in pages)
        {
            Assert.Equal(
                $"\"{page.Id.Value} half a sentence\"",
                await browser.EvalAsync(page, "window.marker + ' ' + typed.value"));
            await browser.EvalUntilAsync(page, "document.visibilityState === 'visible'");
        }
    });

    [Theory]
    [InlineData(HostingMode.Standard)]
    [InlineData(HostingMode.Composition)]
    public Task Logins_survive_a_restart_of_the_engine(HostingMode mode) => fixture.RunAsync(async () =>
    {
        var folder = BrowserHarness.NewFolder();
        try
        {
            string alice, bob;
            await using (var first = new BrowserHarness(mode, folder))
            {
                var a = first.AddPage(first.AddIdentity("Alice"), fixture.Site.Url("social", "/login?as=alice"));
                var b = first.AddPage(first.AddIdentity("Bob"), fixture.Site.Url("social", "/login?as=bob"));
                await first.Manager.StartAllAsync();
                await first.EvalUntilAsync(a, "window.stored");
                await first.EvalUntilAsync(b, "window.stored");
                alice = first.View(a).ProfileName;
                bob = first.View(b).ProfileName;
            }

            await using var second = new BrowserHarness(mode, folder);
            foreach (var (profile, expected) in new[] { (bob, "bob"), (alice, "alice") })
            {
                await using var view = (WebView2LiveView)await second.Runtime.CreateViewAsync(
                    new(expected, profile), CancellationToken.None);
                var ready = new TaskCompletionSource();
                view.DocumentReady += (_, _) => ready.TrySetResult();
                view.Navigate(fixture.Site.Url("social", "/whoami"));
                await ready.Task.WaitAsync(TimeSpan.FromSeconds(30));
                string answer;
                while ((answer = await view.EvaluateAsync("window.answer")) == "null")
                {
                    await Task.Delay(50);
                }

                Assert.Equal($"\"{expected} {expected} {expected} {expected}\"", answer);
            }
        }
        finally
        {
            await BrowserHarness.DeleteAsync(folder);
        }
    });

    [Fact]
    public Task Failed_and_unfinished_loads_are_never_live() => fixture.RunAsync(async () =>
    {
        await using var browser = new BrowserHarness(HostingMode.Standard, options: ShortTimeout);
        var identity = browser.AddIdentity("A");
        var error = browser.AddPage(identity, fixture.Site.Url("a", "/status/500"));
        var refused = browser.AddPage(identity, new Uri("http://localhost:1/"));
        var unfinished = browser.AddPage(identity, fixture.Site.Url("a", "/unfinished"));
        var good = browser.AddPage(identity, fixture.Site.Url("a", "/plain"));

        await browser.Manager.StartAllAsync();

        Assert.Equal(FaultReason.NavigationFailed, error.Fault);
        Assert.Contains("HTTP 500", browser.Manager.GetFaultDetail(error.Id));
        Assert.Equal(FaultReason.NavigationFailed, refused.Fault);
        Assert.Equal(FaultReason.NavigationTimedOut, unfinished.Fault);
        Assert.Equal(1, browser.Workspace.LiveCount);
        Assert.True(good.State.IsLive());

        // The controller survived, so another address works at once.
        Assert.Equal(InstanceState.LiveVisible,
            await browser.Manager.NavigateAsync(error.Id, fixture.Site.Url("a", "/plain")));
    });

    [Fact]
    public Task A_download_keeps_the_page_live() => fixture.RunAsync(async () =>
    {
        await using var browser = new BrowserHarness(HostingMode.Standard);
        var page = browser.AddPage(browser.AddIdentity("A"), fixture.Site.Url("a", "/plain"));
        await browser.Manager.StartAllAsync();
        await browser.EvalAsync(page, "window.marker = 1");
        browser.View(page).Core.DownloadStarting += (_, e) => e.Cancel = true; // Leaves no file on the machine.

        var state = await browser.Manager.NavigateAsync(page.Id, fixture.Site.Url("a", "/file.zip"));

        Assert.Equal(InstanceState.LiveVisible, state);
        Assert.Equal("1", await browser.EvalAsync(page, "window.marker"));
        Assert.EndsWith("/plain", page.CurrentUri.AbsolutePath);
    });

    [Fact]
    public Task A_link_to_a_new_page_opens_in_the_same_profile() => fixture.RunAsync(async () =>
    {
        await using var browser = new BrowserHarness(HostingMode.Standard);
        var page = browser.AddPage(browser.AddIdentity("A"), fixture.Site.Url("a", "/plain"));
        await browser.Manager.StartAllAsync();
        var requested = new TaskCompletionSource<NewPageRequest>();
        browser.Manager.NewPageRequested += (_, r) => requested.TrySetResult(r);

        await browser.View(page).Core.CallDevToolsProtocolMethodAsync(
            "Runtime.evaluate", """{"expression":"document.getElementById('new').click()","userGesture":true}""");

        var request = await requested.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(new NewPageRequest(page.Id, fixture.Site.Url("a", "/plain?new")), request);
        Assert.True(page.State.IsLive());
    });

    [Fact]
    public Task A_page_crash_leaves_the_others_running_and_can_be_recovered() => fixture.RunAsync(async () =>
    {
        await using var browser = new BrowserHarness(HostingMode.Standard);
        var crashing = browser.AddPage(browser.AddIdentity("A"), fixture.Site.Url("a", "/plain"));
        var other = browser.AddPage(browser.AddIdentity("B"), fixture.Site.Url("b", "/plain"));
        await browser.Manager.StartAllAsync();
        await browser.EvalAsync(other, "window.marker = 1");

        _ = browser.View(crashing).Core.CallDevToolsProtocolMethodAsync("Page.crash", "{}");
        await BrowserHarness.WaitUntilAsync(() => crashing.State == InstanceState.Faulted, "the crash report");

        Assert.Equal(FaultReason.PageProcessExited, crashing.Fault);
        Assert.Equal(1, browser.Workspace.LiveCount);
        Assert.Equal("1", await browser.EvalAsync(other, "window.marker"));

        Assert.Equal(InstanceState.LiveVisible, await browser.Manager.RecoverAsync(crashing.Id));
        Assert.Equal("1", await browser.EvalAsync(other, "window.marker"));
    });

    [Fact]
    public Task An_engine_crash_is_reported_on_every_page_and_logins_survive_recovery() => fixture.RunAsync(async () =>
    {
        await using var browser = new BrowserHarness(HostingMode.Standard);
        var a = browser.AddPage(browser.AddIdentity("A"), fixture.Site.Url("a", "/plain"));
        var b = browser.AddPage(browser.AddIdentity("B"), fixture.Site.Url("b", "/plain"));
        await browser.Manager.StartAllAsync();

        using (var engine = Process.GetProcessById((int)browser.View(a).Core.BrowserProcessId))
        {
            engine.Kill();
        }

        await BrowserHarness.WaitUntilAsync(
            () => a.State == InstanceState.Faulted && b.State == InstanceState.Faulted, "both crash reports");
        Assert.Equal(FaultReason.BrowserProcessExited, a.Fault);
        Assert.Equal(0, browser.Workspace.LiveCount);
        Assert.Equal(0, browser.Manager.ResidentCount);

        Assert.Equal(InstanceState.LiveVisible, await browser.Manager.RecoverAsync(a.Id));
        Assert.Equal(InstanceState.LiveVisible, await browser.Manager.RecoverAsync(b.Id));
        Assert.Equal(2, browser.Workspace.LiveCount);
    });

    [Fact]
    public Task Shutdown_ends_every_engine_process() => fixture.RunAsync(async () =>
    {
        int[] processes;
        await using (var browser = new BrowserHarness(HostingMode.Standard))
        {
            browser.AddPage(browser.AddIdentity("A"), fixture.Site.Url("a", "/plain"));
            await browser.Manager.StartAllAsync();
            processes = [.. browser.Runtime.GetProcesses().Select(p => p.ProcessId)];
            Assert.NotEmpty(processes);
        }

        await BrowserHarness.WaitUntilAsync(() => !processes.Any(IsRunning), "the engine to exit");
    });

    [Fact]
    public Task Pages_have_no_bridge_into_the_application() => fixture.RunAsync(async () =>
    {
        await using var browser = new BrowserHarness(HostingMode.Standard);
        var page = browser.AddPage(browser.AddIdentity("A"), fixture.Site.Url("a", "/plain"));
        await browser.Manager.StartAllAsync();
        CoreWebView2Settings settings = browser.View(page).Core.Settings;
        Assert.False(settings.AreHostObjectsAllowed);
        Assert.False(settings.IsWebMessageEnabled);
        Assert.False(settings.IsPasswordAutosaveEnabled);
    });

    private static bool IsRunning(int id)
    {
        try
        {
            using var process = Process.GetProcessById(id);
            return process.ProcessName.Contains("msedgewebview2", StringComparison.OrdinalIgnoreCase) && !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}
