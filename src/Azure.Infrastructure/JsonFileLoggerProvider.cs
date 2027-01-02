using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Azure.Infrastructure;

/// <summary>Writes one JSON object per line to a daily file, after redaction. Keeps the newest seven files.</summary>
public sealed class JsonFileLoggerProvider : ILoggerProvider
{
    private const int FilesToKeep = 7;
    private readonly Lock _lock = new();
    private readonly StreamWriter _writer;
    private readonly TimeProvider _time;
    private bool _disposed;

    public JsonFileLoggerProvider(string folder, TimeProvider? time = null)
    {
        _time = time ?? TimeProvider.System;
        Directory.CreateDirectory(folder);
        var name = $"azure-{_time.GetUtcNow().ToString("yyyyMMdd", CultureInfo.InvariantCulture)}.jsonl";
        _writer = new StreamWriter(new FileStream(
            Path.Combine(folder, name), FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
        { AutoFlush = true };
        foreach (var old in Directory.GetFiles(folder, "azure-*.jsonl").OrderDescending().Skip(FilesToKeep))
        {
            File.Delete(old);
        }
    }

    public ILogger CreateLogger(string categoryName) => new JsonLogger(this, categoryName);

    public void Dispose()
    {
        lock (_lock)
        {
            _disposed = true;
            _writer.Dispose();
        }
    }

    private void Write(Dictionary<string, object?> entry)
    {
        var line = JsonSerializer.Serialize(entry);
        lock (_lock)
        {
            if (!_disposed)
            {
                _writer.WriteLine(line);
            }
        }
    }

    private sealed class JsonLogger(JsonFileLoggerProvider owner, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            var entry = new Dictionary<string, object?>
            {
                ["time"] = owner._time.GetUtcNow().ToString("O", CultureInfo.InvariantCulture),
                ["level"] = logLevel.ToString(),
                ["category"] = category,
                ["event"] = eventId.Name,
            };
            var hasSensitiveField = false;
            if (state is IReadOnlyList<KeyValuePair<string, object?>> fields)
            {
                foreach (var (name, value) in fields.Where(f => f.Key != "{OriginalFormat}"))
                {
                    var sensitive = LogRedactor.IsSensitiveName(name);
                    hasSensitiveField |= sensitive;
                    entry["data." + name] = sensitive
                        ? LogRedactor.Mask
                        : LogRedactor.Redact(Convert.ToString(value, CultureInfo.InvariantCulture) ?? "");
                }

                // The formatted message would repeat the value of a sensitive field.
                entry["message"] = hasSensitiveField
                    ? fields.FirstOrDefault(f => f.Key == "{OriginalFormat}").Value?.ToString()
                    : LogRedactor.Redact(formatter(state, exception));
            }
            else
            {
                entry["message"] = LogRedactor.Redact(formatter(state, exception));
            }

            if (exception is not null)
            {
                entry["error"] = exception.GetType().FullName;
                entry["errorMessage"] = LogRedactor.Redact(exception.Message);
                entry["stack"] = LogRedactor.Redact(exception.StackTrace ?? "");
            }

            owner.Write(entry);
        }
    }
}
