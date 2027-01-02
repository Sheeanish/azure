using System.Diagnostics;
using System.IO;
using System.Windows;
using Azure.Application;
using Azure.Browser.WebView2;
using Azure.Domain;
using Azure.Infrastructure;
using Azure.Testing;
using Azure.TestSite;

namespace Azure.CapacityBenchmark;

internal sealed record Check(string Name, double Value, string Limit, bool Passed);

internal static class Capacity
{
    public static async Task<bool> RunAsync(HostingMode mode, int count, int seconds, string folder)
    {
        await using var site = await TestSiteServer.StartAsync();
        await using var browser = new BrowserHarness(mode, size: new Size(1600, 1000));
        using var delay = new UiDelay();
        var resources = new ResourceMonitor(browser.Runtime, new WindowsMemoryProbe());

        // Three quarters of the pages have their own profile. The rest share the first ones.
        var identities = Enumerable.Range(1, Math.Max(1, count * 3 / 4)).Select(i => browser.AddIdentity($"Profile {i}")).ToList();
        var pages = Enumerable.Range(0, count).Select(i => browser.AddPage(
            identities[i % identities.Count],
            site.Url($"w{i + 1}", $"/work/{Workloads.Kinds[i % Workloads.Kinds.Count]}?id=w{i + 1}"))).ToList();

        var changes = new List<string>();
        var liveAfter = new Dictionary<InstanceId, double>();
        var clock = Stopwatch.StartNew();
        browser.Manager.InstanceChanged += (_, id) =>
        {
            var state = browser.Workspace.GetInstance(id).State;
            if (state.IsLive())
            {
                liveAfter.TryAdd(id, clock.Elapsed.TotalSeconds);
            }
            else if (liveAfter.ContainsKey(id))
            {
                changes.Add($"{id.Value}: {state}");
            }
        };
        await browser.Manager.StartAllAsync();
        var allLiveSeconds = clock.Elapsed.TotalSeconds;
        var liveAtStart = browser.Workspace.LiveCount;
        Console.WriteLine($"{liveAtStart} of {count} live after {allLiveSeconds:N1} s");
        if (liveAtStart < count)
        {
            foreach (var page in pages.Where(p => !p.State.IsLive()))
            {
                Console.WriteLine($"  {page.CurrentUri}: {page.State}, {browser.Manager.GetFaultDetail(page.Id)}");
            }

            Measure.Save(folder, $"capacity-{mode}.json", new { mode = mode.ToString(), liveAtStart, allLiveSeconds, passed = false });
            return false;
        }

        var views = pages.Select(p => browser.Manager.GetView(p.Id)).ToList();
        var markers = await Task.WhenAll(pages.Select(p => browser.EvalAsync(p, "window.marker")));
        delay.Milliseconds.Clear(); // Start-up has its own limit.
        resources.Observe();

        var samples = new List<(double At, int Live, ResourceObservation Resources)>();
        var systemAtStart = Measure.SystemTimes();
        void Sample() => samples.Add((clock.Elapsed.TotalSeconds, browser.Workspace.LiveCount, resources.Observe()));

        // First half: everything visible.
        var gridEnd = clock.Elapsed + TimeSpan.FromSeconds(seconds / 2.0);
        var gridFrames = await Measure.FrameRatesAsync(browser, pages, seconds: 10);
        Measure.SaveScreen(Path.Combine(folder, $"capacity-{mode}.png"));
        while (clock.Elapsed < gridEnd)
        {
            Sample();
            await Task.Delay(3000);
        }

        var gridCpu = Measure.SystemCpuPercent(systemAtStart, Measure.SystemTimes());

        // Second half: one page in front, in turn.
        var beatsBefore = pages.ToDictionary(p => p.Id, p => Beats(site, p));
        var tabsStart = clock.Elapsed;
        var tabsEnd = tabsStart + TimeSpan.FromSeconds(seconds / 2.0);
        var switches = new List<double>();
        browser.Workspace.SetLayoutMode(LayoutMode.Tabs);
        for (var i = 0; clock.Elapsed < tabsEnd; i++)
        {
            var page = pages[(i + 1) % count];
            switches.Add(await Measure.UntilDrawnAsync(browser, page, () =>
            {
                browser.Workspace.Activate(page.Id);
                browser.ApplyLayout();
            }));
            Sample();
            await Task.Delay(1500);
        }

        var tabsSeconds = (clock.Elapsed - tabsStart).TotalSeconds;
        var backgroundBeats = pages.Select(p => (Beats(site, p) - beatsBefore[p.Id]) / tabsSeconds).ToList();

        // Hidden pages must have stopped drawing, or the switch times above would mean nothing.
        var tabFrames = await Measure.FrameRatesAsync(browser, pages, seconds: 5);
        var hiddenFrames = tabFrames.Where((_, i) => pages[i].State == InstanceState.LiveBackground).ToList();

        var markersAfter = await Task.WhenAll(pages.Select(p => browser.EvalAsync(p, "window.marker")));
        var replaced = pages.Where((p, i) =>
            markers[i] != markersAfter[i] || !ReferenceEquals(views[i], browser.Manager.GetView(p.Id))).Count();

        double Memory(IEnumerable<(double, int, ResourceObservation Resources)> part) =>
            part.Average(s => s.Resources.PrivateBytes) / 1048576;
        var third = Math.Max(1, samples.Count / 3);
        var growth = (Memory(samples.TakeLast(third)) / Memory(samples.Take(third)) - 1) * 100;
        var peak = samples.Max(s => s.Resources.PrivateBytes) / 1048576.0;
        var uiDelay = Measure.Percentile(delay.Milliseconds, 95);
        var tabSwitch = Measure.Percentile(switches, 95);
        List<Check> checks =
        [
            new("Fewest pages live in any sample", samples.Min(s => s.Live), $"= {count}", samples.All(s => s.Live == count)),
            new("Seconds until all pages were live", Math.Round(allLiveSeconds, 1), "<= 120", allLiveSeconds <= 120),
            new("Pages reloaded, recreated or faulted", replaced + changes.Count, "= 0", replaced + changes.Count == 0),
            new("Highest private memory, MB", Math.Round(peak), "<= 8192", peak <= 8192),
            new("Private memory growth, %", Math.Round(growth, 1), "<= 25", growth <= 25),
            new("UI thread delay p95, ms", Math.Round(uiDelay, 1), "<= 100", uiDelay <= 100),
            new("Tab switch p95, ms", Math.Round(tabSwitch), "<= 1000", tabSwitch <= 1000),
        ];
        var passed = checks.TrueForAll(c => c.Passed);
        Measure.Save(folder, $"capacity-{mode}.json", new
        {
            mode = mode.ToString(),
            passed,
            webView2 = browser.Runtime.EngineVersion,
            pages = count,
            profiles = identities.Count,
            observedSeconds = seconds,
            samples = samples.Count,
            checks,
            stateChanges = changes,
            medianSecondsToLive = Math.Round(Measure.Percentile(liveAfter.Values, 50), 1),
            processes = samples.Max(s => s.Resources.BrowserProcessCount),
            highestWorkingSetMb = Math.Round(samples.Max(s => s.Resources.WorkingSetBytes) / 1048576.0),
            averageCpuPercent = Math.Round(samples.Average(s => s.Resources.CpuPercent ?? 0)),
            wholeComputerCpuPercentInGrid = Math.Round(gridCpu),
            hiddenPages = hiddenFrames.Count,
            hiddenFramesPerSecondHighest = Math.Round(hiddenFrames.Max(), 1),
            systemMemoryLoadPercent = samples.Max(s => s.Resources.SystemMemoryLoadPercent),
            uiDelayMaxMs = Math.Round(delay.Milliseconds.Max()),
            tabSwitchMedianMs = Math.Round(Measure.Percentile(switches, 50)),
            tabSwitches = switches.Count,
            gridFramesPerSecondMedian = Math.Round(Measure.Percentile(gridFrames, 50), 1),
            gridFramesPerSecondLowest = Math.Round(gridFrames.Min(), 1),
            backgroundTimerRunsPerSecondLowest = Math.Round(backgroundBeats.Min(), 2),
        });
        return passed;
    }

    private static int Beats(TestSiteServer site, LiveWebsiteInstance page) =>
        site.Beats.GetValueOrDefault(page.CurrentUri.Host.Split('.')[0]);
}
