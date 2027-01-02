using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Threading;
using Azure.Domain;
using Azure.Testing;

namespace Azure.CapacityBenchmark;

internal static class Measure
{
    public static double Percentile(IEnumerable<double> values, double percent)
    {
        var sorted = values.Order().ToList();
        return sorted.Count == 0 ? 0 : sorted[(int)Math.Ceiling(percent / 100 * sorted.Count) - 1];
    }

    /// <summary>Frames each page draws per second, measured inside the pages.</summary>
    public static async Task<List<double>> FrameRatesAsync(
        BrowserHarness browser, IReadOnlyList<LiveWebsiteInstance> pages, int seconds)
    {
        async Task<List<double>> Read() =>
            [.. (await Task.WhenAll(pages.Select(p => browser.EvalAsync(p, "window.frames_")))).Select(double.Parse)];

        var clock = Stopwatch.StartNew();
        var before = await Read();
        await Task.Delay(TimeSpan.FromSeconds(seconds));
        var elapsed = clock.Elapsed.TotalSeconds;
        var after = await Read();
        return [.. before.Zip(after, (b, a) => (a - b) / elapsed)];
    }

    /// <summary>Milliseconds until a page is visible and has drawn a new frame.</summary>
    public static async Task<double> UntilDrawnAsync(BrowserHarness browser, LiveWebsiteInstance page, Action change)
    {
        var before = double.Parse(await browser.EvalAsync(page, "window.frames_"));
        var clock = Stopwatch.StartNew();
        change();
        while (clock.Elapsed.TotalSeconds < 15)
        {
            var now = await browser.EvalAsync(page, "document.visibilityState === 'visible' ? window.frames_ : -1");
            if (double.Parse(now) > before)
            {
                break;
            }

            await Task.Delay(5);
        }

        return clock.Elapsed.TotalMilliseconds;
    }

    public static Color ScreenPixel(System.Windows.Point point)
    {
        using var image = new Bitmap(1, 1);
        using var graphics = Graphics.FromImage(image);
        graphics.CopyFromScreen((int)point.X, (int)point.Y, 0, 0, image.Size);
        return image.GetPixel(0, 0);
    }

    public static void SaveScreen(string path)
    {
        var bounds = System.Windows.Forms.Screen.PrimaryScreen!.Bounds;
        using var image = new Bitmap(bounds.Width, bounds.Height);
        using (var graphics = Graphics.FromImage(image))
        {
            graphics.CopyFromScreen(0, 0, 0, 0, image.Size);
        }

        image.Save(path);
    }

    public static void Click(System.Windows.Point point)
    {
        SetCursorPos((int)point.X, (int)point.Y);
        mouse_event(0x0002, 0, 0, 0, 0);
        mouse_event(0x0004, 0, 0, 0, 0);
    }

    public static void Save(string folder, string name, object result)
    {
        var json = JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(Path.Combine(folder, name), json);
        Console.WriteLine(json);
    }

    /// <summary>
    /// Processor use of the whole computer between two readings. It checks the sum over Azure's own
    /// processes, which would miss work done in a process the browser does not report.
    /// </summary>
    public static double SystemCpuPercent((long Idle, long Total) from, (long Idle, long Total) to) =>
        to.Total == from.Total ? 0 : (1 - (to.Idle - from.Idle) / (double)(to.Total - from.Total)) * 100;

    public static (long Idle, long Total) SystemTimes()
    {
        GetSystemTimes(out var idle, out var kernel, out var user);
        return (idle, kernel + user); // Kernel time includes idle time.
    }

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);

    [DllImport("user32.dll")]
    private static extern bool SetCursorPos(int x, int y);

    [DllImport("user32.dll")]
    private static extern void mouse_event(uint flags, uint x, uint y, uint data, nuint extra);
}

/// <summary>Asks the UI thread for an answer ten times a second and records how long each answer took.</summary>
internal sealed class UiDelay : IDisposable
{
    private readonly CancellationTokenSource _stop = new();

    public UiDelay()
    {
        var dispatcher = Dispatcher.CurrentDispatcher;
        _ = Task.Run(async () =>
        {
            while (!_stop.IsCancellationRequested)
            {
                var clock = Stopwatch.StartNew();
                await dispatcher.InvokeAsync(() => Milliseconds.Add(clock.Elapsed.TotalMilliseconds), DispatcherPriority.Input);
                await Task.Delay(100);
            }
        });
    }

    /// <summary>Written and read on the UI thread only.</summary>
    public List<double> Milliseconds { get; } = [];

    public void Dispose() => _stop.Cancel();
}
