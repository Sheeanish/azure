using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Azure.Application;
using Azure.Browser.WebView2;
using Azure.Domain;
using Azure.Infrastructure;
using Azure.Testing;
using Azure.TestSite;

namespace Azure.CapacityBenchmark;

/// <summary>Runs the same six-page grid in both WPF hosting modes and records how they differ.</summary>
internal static class HostingComparison
{
    public static async Task<bool> RunAsync(string folder)
    {
        await using var site = await TestSiteServer.StartAsync();
        var results = new List<object>();
        foreach (var mode in Enum.GetValues<HostingMode>())
        {
            results.Add(await RunAsync(mode, site, folder));
        }

        Measure.Save(folder, "hosting-comparison.json", results);
        return true;
    }

    private static async Task<object> RunAsync(HostingMode mode, TestSiteServer site, string folder)
    {
        await using var browser = new BrowserHarness(mode, size: new Size(1000, 700));
        var pages = Enumerable.Range(0, 6).Select(i => browser.AddPage(
            browser.AddIdentity($"P{i}"),
            i == 0 ? site.Url("c0", "/plain") : site.Url($"c{i}", $"/work/{Workloads.Kinds[i - 1]}?id=c{i}"))).ToList();
        var clock = Stopwatch.StartNew();
        await browser.Manager.StartAllAsync();
        var startSeconds = clock.Elapsed.TotalSeconds;
        var live = browser.Workspace.LiveCount;

        var resources = new ResourceMonitor(browser.Runtime, new WindowsMemoryProbe());
        resources.Observe();
        var frames = await Measure.FrameRatesAsync(browser, pages, seconds: 10);
        var load = resources.Observe();

        // Resize: how long until the first page has laid out at its new width.
        var resizes = new List<double>();
        foreach (var width in new[] { 800, 1000, 700, 950, 1000 })
        {
            var before = await browser.EvalAsync(pages[0], "innerWidth");
            var resize = Stopwatch.StartNew();
            browser.Window.Width = width;
            while (await browser.EvalAsync(pages[0], "innerWidth") == before && resize.Elapsed.TotalSeconds < 10)
            {
                await Task.Delay(5);
            }

            resizes.Add(resize.Elapsed.TotalMilliseconds);
            await Task.Delay(200);
        }

        // Real mouse input in the middle of the first tile, plus typing focus.
        browser.Window.Activate();
        var tile = (FrameworkElement)browser.Panel.Children[0];
        var middle = tile.PointToScreen(new Point(tile.ActualWidth / 2, tile.ActualHeight / 2));
        Measure.Click(middle);
        await Task.Delay(1000);
        var clicked = await browser.EvalAsync(pages[0], "window.clicks") == "1";

        // Overlay: a red WPF rectangle on top of the first tile. Is red what the screen shows?
        browser.Window.Content = null;
        var grid = new Grid();
        grid.Children.Add(browser.Panel);
        grid.Children.Add(new Border
        {
            Background = Brushes.Red,
            Width = 120,
            Height = 60,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(tile.ActualWidth / 2 - 60, tile.ActualHeight / 2 - 30, 0, 0),
        });
        browser.Window.Content = grid;
        await Task.Delay(1500);
        var pixel = Measure.ScreenPixel(middle);
        var overlayVisible = pixel is { R: > 200, G: < 60, B: < 60 };
        Measure.SaveScreen(Path.Combine(folder, $"hosting-{mode}.png"));

        // The step above also moved the whole panel to another parent, which the shell never does.
        var liveAfterReparenting = browser.Workspace.LiveCount;
        return new
        {
            mode = mode.ToString(),
            live,
            startSeconds = Math.Round(startSeconds, 1),
            framesPerSecond = pages.Zip(frames, (p, f) => $"{p.CurrentUri.AbsolutePath}: {f:N1}"),
            cpuPercent = Math.Round(load.CpuPercent ?? 0),
            privateMemoryMb = Math.Round(load.PrivateBytes / 1048576.0),
            processes = load.BrowserProcessCount,
            resizeMedianMs = Math.Round(Measure.Percentile(resizes, 50)),
            resizeMaxMs = Math.Round(resizes.Max()),
            mouseClickReachedPage = clicked,
            wpfOverlayVisible = overlayVisible,
            liveAfterReparenting,
        };
    }
}
