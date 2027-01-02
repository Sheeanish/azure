using Azure.Testing;
using Azure.TestSite;

namespace Azure.Browser.Tests;

/// <summary>One UI thread and one local web server for all browser tests, which run one at a time.</summary>
public sealed class BrowserFixture : IAsyncLifetime
{
    private readonly WpfThread _ui = new();

    public TestSiteServer Site { get; private set; } = null!;

    public Task RunAsync(Func<Task> test) => _ui.RunAsync(test);

    public async Task InitializeAsync() => Site = await TestSiteServer.StartAsync();

    public async Task DisposeAsync()
    {
        _ui.Dispose();
        await Site.DisposeAsync();
    }
}

[CollectionDefinition(Name)]
public sealed class BrowserCollection : ICollectionFixture<BrowserFixture>
{
    public const string Name = "Browser";
}
