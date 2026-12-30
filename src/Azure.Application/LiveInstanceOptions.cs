namespace Azure.Application;

public sealed record LiveInstanceOptions
{
    /// <summary>How long a page may take to reach its readiness signal before it is shown as faulted.</summary>
    public TimeSpan NavigationTimeout { get; init; } = TimeSpan.FromSeconds(60);

    /// <summary>How long the engine may take to create one controller.</summary>
    public TimeSpan StartTimeout { get; init; } = TimeSpan.FromSeconds(60);

    /// <summary>Controllers created at the same time. This paces start-up. It does not limit live pages.</summary>
    public int ConcurrentStarts { get; init; } = 4;
}
