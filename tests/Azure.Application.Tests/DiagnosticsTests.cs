using System.Text.Json;
using Azure.Infrastructure;
using Microsoft.Extensions.Logging;

namespace Azure.Application.Tests;

public sealed class DiagnosticsTests
{
    [Theory]
    [InlineData("Opened https://u:SECRET@a.example/p?token=SECRET#SECRET now", "https://a.example")]
    [InlineData("Cookie: sid=SECRET; other=SECRET", "Cookie")]
    [InlineData("Authorization: Bearer SECRETSECRET", "Authorization")]
    [InlineData("used Bearer SECRETSECRET here", "here")]
    [InlineData("password=SECRET user=bob", "user=bob")]
    [InlineData("private_key=SECRET access_key=SECRET keep=1", "keep=1")]
    [InlineData("{\"refresh_token\": \"SECRET\", \"n\": 1}", "\"n\": 1")]
    [InlineData("jwt eyJhbGciOiSECRET.eyJzdWIiSECRET.SECRET end", "end")]
    public void Sensitive_text_is_removed_and_the_rest_stays(string text, string expected)
    {
        var redacted = LogRedactor.Redact(text);
        Assert.DoesNotContain("SECRET", redacted);
        Assert.Contains(expected, redacted);
    }

    [Theory]
    [InlineData("PrivateKey")]
    [InlineData("access_key")]
    [InlineData("SigningKey")]
    public void Sensitive_key_field_names_are_detected(string name) =>
        Assert.True(LogRedactor.IsSensitiveName(name));

    [Fact]
    public void The_log_file_is_structured_and_redacted()
    {
        var folder = Directory.CreateTempSubdirectory("azure-log-").FullName;
        try
        {
            using (var file = new JsonFileLoggerProvider(folder))
            using (var factory = LoggerFactory.Create(b => b.AddProvider(file)))
            {
                var logger = factory.CreateLogger("Test");
#pragma warning disable CA1848, CA2254
                logger.LogWarning(
                    new InvalidOperationException("at https://a.example/?code=SECRET"),
                    "Page {Id} with {SessionToken} at {Address}", 7, "SECRET", "https://a.example/SECRET");
#pragma warning restore CA1848, CA2254
            }

            var line = Assert.Single(File.ReadAllLines(Assert.Single(Directory.GetFiles(folder))));
            Assert.DoesNotContain("SECRET", line);
            var entry = JsonDocument.Parse(line).RootElement;
            Assert.Equal("7", entry.GetProperty("data.Id").GetString());
            Assert.Equal("https://a.example", entry.GetProperty("data.Address").GetString());
            Assert.Equal("Warning", entry.GetProperty("level").GetString());
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void Resource_observation_measures_this_process_and_flags_pressure()
    {
        var monitor = new ResourceMonitor(new FakeBrowserRuntime(), new FixedMemory(95));
        var first = monitor.Observe();
        Assert.True(first.WorkingSetBytes > 0);
        Assert.Null(first.CpuPercent);
        Assert.True(first.IsUnderMemoryPressure);
        Assert.NotNull(monitor.Observe().CpuPercent);
        Assert.False(new ResourceMonitor(new FakeBrowserRuntime(), new FixedMemory(null)).Observe().IsUnderMemoryPressure);
    }

    private sealed class FixedMemory(int? percent) : ISystemMemoryProbe
    {
        public int? GetLoadPercent() => percent;
    }
}
