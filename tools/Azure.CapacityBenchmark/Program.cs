using System.IO;
using Azure.Browser.WebView2;
using Azure.CapacityBenchmark;
using Azure.Testing;

// Azure.CapacityBenchmark capacity|compare [--mode Standard|Composition] [--pages 20] [--seconds 120] [--out folder]
string Option(string name, string fallback)
{
    var index = Array.IndexOf(args, "--" + name);
    return index >= 0 && index + 1 < args.Length ? args[index + 1] : fallback;
}

var command = args.FirstOrDefault() ?? "capacity";
var folder = Option("out", "artifacts/benchmark");
Directory.CreateDirectory(folder);
using var ui = new WpfThread();
var passed = false;
await ui.RunAsync(async () => passed = command switch
{
    "capacity" => await Capacity.RunAsync(
        Enum.Parse<HostingMode>(Option("mode", "Standard"), ignoreCase: true),
        int.Parse(Option("pages", "20")), int.Parse(Option("seconds", "120")), folder),
    "compare" => await HostingComparison.RunAsync(folder),
    _ => throw new ArgumentException($"Unknown command {command}."),
});
return passed ? 0 : 1;
