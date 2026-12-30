using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using Azure.Domain;
using Azure.Infrastructure;
using Azure.Testing;

namespace Azure.Browser.Tests;

/// <summary>Starts the real Azure.Desktop.exe on a temporary data folder and drives it like a user.</summary>
[Collection(BrowserCollection.Name)]
public sealed class DesktopAppTests(BrowserFixture fixture)
{
    [Fact]
    public async Task The_app_restores_live_pages_switches_layout_and_keeps_logins_across_restarts()
    {
        var folder = BrowserHarness.NewFolder();
        try
        {
            // Four pages: two share the first identity, the others have their own.
            var workspace = Workspace.CreateNew();
            var identities = Enumerable.Range(1, 3)
                .Select(i => workspace.AddIdentity($"Account {i}", DateTimeOffset.UtcNow)).ToList();
            foreach (var identity in identities.Prepend(identities[0]))
            {
                workspace.AddInstance(identity.Id, fixture.Site.Url("social", "/visit"), DateTimeOffset.UtcNow);
            }

            await new SqliteWorkspaceRepository(new AppPaths(folder).Database).SaveAsync(workspace);
            fixture.Site.Visitors.Clear();

            string[] firstVisitors;
            using (var app = await RunningApp.StartAsync(folder))
            {
                await app.WaitForLiveAsync("4 live (4 visible, 0 in the background)");
                app.Screenshot("app-grid.png");
                Assert.Contains("Active page", app.TextsIn("CommandScope"));
                firstVisitors = [.. fixture.Site.Visitors];
                Assert.Equal(4, firstVisitors.Length);

                app.Click("LayoutTabs");
                await app.WaitForLiveAsync("4 live (1 visible, 3 in the background)");
                app.Screenshot("app-tabs.png");
                app.Click("LayoutGrid");
                await app.WaitForLiveAsync("4 live (4 visible, 0 in the background)");
                Assert.Equal(4, fixture.Site.Visitors.Count);

                // A fifth page through the Add website dialog.
                app.Click("AddWebsite", waitForReturn: false);
                await app.SetTextAsync("NewAddress", fixture.Site.Url("social", "/visit").AbsoluteUri);
                await app.SetTextAsync("NewIdentityName", "Account 4");
                app.Screenshot("app-add-dialog.png");
                app.Click("DialogAccept");
                await app.WaitForLiveAsync("5 live (5 visible, 0 in the background)");
                app.Screenshot("app-after-add.png");
                Assert.Equal(0, await app.CloseAsync());
            }

            // Two pages that ask for their first cookie at once each get one, and the browser keeps the last.
            // From the second start on, both pages of Account 1 must send the same cookie.
            var beforeRestart = fixture.Site.Visitors.ToHashSet();
            fixture.Site.Visitors.Clear();
            using (var app = await RunningApp.StartAsync(folder))
            {
                await app.WaitForLiveAsync("5 live (5 visible, 0 in the background)");
                app.Screenshot("app-after-restart.png");
                app.Click("More", waitForReturn: false);
                app.Screenshot("app-page-menu.png");
                Assert.Equal(0, await app.CloseAsync());
            }

            // The server recognises every login again, and Account 4 is a login of its own.
            Assert.Equal(5, fixture.Site.Visitors.Count);
            Assert.Subset(beforeRestart, fixture.Site.Visitors.ToHashSet());
            Assert.Equal(4, fixture.Site.Visitors.Distinct().Count());

            var log = string.Concat(Directory.GetFiles(new AppPaths(folder).Logs).Select(File.ReadAllText));
            Assert.Contains("Azure started", log);
            Assert.DoesNotContain("/visit", log);
            Assert.DoesNotContain("\"level\":\"Critical\"", log);
        }
        finally
        {
            await BrowserHarness.DeleteAsync(folder);
        }
    }

    private sealed class RunningApp : IDisposable
    {
        private static readonly string ExePath = typeof(RunningApp).Assembly
            .GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "DesktopExe").Value!;

        private readonly Process _process;
        private AutomationElement _window = null!;

        private RunningApp(Process process) => _process = process;

        public static async Task<RunningApp> StartAsync(string folder)
        {
            var start = new ProcessStartInfo(Path.GetFullPath(ExePath))
            {
                Environment = { [AppPaths.OverrideVariable] = folder },
                UseShellExecute = false,
            };
            var app = new RunningApp(Process.Start(start)!);
            await BrowserHarness.WaitUntilAsync(
                () =>
                {
                    app._process.Refresh();
                    return app._process.HasExited || app._process.MainWindowHandle != 0;
                },
                "the main window");
            Assert.False(app._process.HasExited, "The app exited while starting.");
            app._window = AutomationElement.FromHandle(app._process.MainWindowHandle);
            SetWindowPos(app._process.MainWindowHandle, TopMost, 0, 0, 0, 0, KeepSizeAndPosition); // For the pictures.
            return app;
        }

        public async Task WaitForLiveAsync(string expected)
        {
            var actual = "";
            try
            {
                await BrowserHarness.WaitUntilAsync(
                    () => (actual = Find("LiveSummary")?.Current.Name ?? "") == expected, expected, seconds: 60);
            }
            catch (TimeoutException)
            {
                Screenshot("app-failure.png");
                Assert.Equal(expected, actual);
            }
        }

        public void Click(string id, bool waitForReturn = true)
        {
            var button = Find(id) ?? throw new InvalidOperationException($"No button {id}.");
            var invoke = (InvokePattern)button.GetCurrentPattern(InvokePattern.Pattern);
            if (waitForReturn)
            {
                invoke.Invoke();
            }
            else
            {
                _ = Task.Run(invoke.Invoke); // A modal dialog keeps the call open.
            }
        }

        public IEnumerable<string> TextsIn(string id) => Find(id)!
            .FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text))
            .Cast<AutomationElement>().Select(e => e.Current.Name).ToList();

        public async Task SetTextAsync(string id, string text)
        {
            await BrowserHarness.WaitUntilAsync(() => Find(id) is not null, id);
            ((ValuePattern)Find(id)!.GetCurrentPattern(ValuePattern.Pattern)).SetValue(text);
        }

        public void Screenshot(string name)
        {
            Thread.Sleep(1000);
            var area = _window.Current.BoundingRectangle;
            using var image = new System.Drawing.Bitmap((int)area.Width, (int)area.Height);
            using (var graphics = System.Drawing.Graphics.FromImage(image))
            {
                graphics.CopyFromScreen((int)area.X, (int)area.Y, 0, 0, image.Size);
            }

            var folder = Environment.GetEnvironmentVariable("AZURE_TEST_OUTPUT") ?? AppContext.BaseDirectory;
            Directory.CreateDirectory(folder);
            image.Save(Path.Combine(folder, name));
        }

        public async Task<int> CloseAsync()
        {
            _process.CloseMainWindow();
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(40));
            await _process.WaitForExitAsync(limit.Token);
            return _process.ExitCode;
        }

        public void Dispose()
        {
            if (!_process.HasExited)
            {
                _process.Kill(entireProcessTree: true);
            }

            _process.Dispose();
        }

        private const nint TopMost = -1;
        private const uint KeepSizeAndPosition = 0x0001 | 0x0002;

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);

        private AutomationElement? Find(string id) => _window.FindFirst(
            TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, id));
    }
}
