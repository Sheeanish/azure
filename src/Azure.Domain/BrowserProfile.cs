namespace Azure.Domain;

/// <summary>
/// Reference to a persistent storage partition that the browser engine owns. Cookies and site
/// storage live inside the engine; Azure keeps only this reference.
/// </summary>
public sealed record BrowserProfile(BrowserProfileId Id, string EngineProfileName, DateTimeOffset CreatedAt)
{
    public static BrowserProfile Create(DateTimeOffset now)
    {
        var id = BrowserProfileId.New();
        // Derived from the ID, never from the display name, so that renaming an identity can never
        // attach it to different storage.
        return new BrowserProfile(id, $"azure-{id.Value:N}", now);
    }
}
