using System.ComponentModel;
using System.Diagnostics;
using Azure.Browser.Abstractions;

namespace Azure.Application;

/// <summary>Reads how much of the computer's memory is in use, for all programs together.</summary>
public interface ISystemMemoryProbe
{
    int? GetLoadPercent();
}

/// <param name="WorkingSetBytes">
/// Sum over all processes. Memory shared between processes is counted in each, so this overstates.
/// </param>
/// <param name="CpuPercent">Share of all processors since the last observation. Null for the first.</param>
public sealed record ResourceObservation(
    DateTimeOffset At,
    int BrowserProcessCount,
    long WorkingSetBytes,
    long PrivateBytes,
    double? CpuPercent,
    int? SystemMemoryLoadPercent)
{
    public const int PressurePercent = 90;

    /// <summary>A reason to warn the user. Azure never pauses or closes a page because of it.</summary>
    public bool IsUnderMemoryPressure => SystemMemoryLoadPercent >= PressurePercent;
}

/// <summary>Measures Azure and its browser processes. It only observes.</summary>
public sealed class ResourceMonitor(IBrowserRuntime runtime, ISystemMemoryProbe memory, TimeProvider? time = null)
{
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private Dictionary<int, TimeSpan> _lastCpu = [];
    private long _lastTimestamp;

    public ResourceObservation Observe()
    {
        long workingSet = 0, privateBytes = 0;
        var cpu = new Dictionary<int, TimeSpan>();
        var browserProcesses = runtime.GetProcesses();
        foreach (var id in browserProcesses.Select(p => p.ProcessId).Append(Environment.ProcessId).Distinct())
        {
            try
            {
                using var process = Process.GetProcessById(id);
                workingSet += process.WorkingSet64;
                privateBytes += process.PrivateMemorySize64;
                cpu[id] = process.TotalProcessorTime;
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException or Win32Exception)
            {
                // The process ended between listing and reading it.
            }
        }

        var now = _time.GetTimestamp();
        double? cpuPercent = null;
        if (_lastTimestamp != 0)
        {
            var elapsed = _time.GetElapsedTime(_lastTimestamp, now).TotalMilliseconds * Environment.ProcessorCount;
            var used = cpu.Sum(p => (p.Value - _lastCpu.GetValueOrDefault(p.Key)).TotalMilliseconds);
            cpuPercent = elapsed > 0 ? Math.Clamp(used / elapsed * 100, 0, 100) : null;
        }

        (_lastCpu, _lastTimestamp) = (cpu, now);
        return new ResourceObservation(
            _time.GetUtcNow(), browserProcesses.Count, workingSet, privateBytes, cpuPercent, memory.GetLoadPercent());
    }
}
