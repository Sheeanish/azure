namespace Azure.Domain;

/// <summary>A durable login context the user has named. It exists whether or not a page is running.</summary>
public sealed class SavedIdentity
{
    public SavedIdentity(
        IdentityId id,
        string displayName,
        BrowserProfileId profileId,
        DateTimeOffset createdAt,
        DateTimeOffset? lastUsedAt = null)
    {
        Id = id;
        DisplayName = Names.Require(displayName, "identity");
        ProfileId = profileId;
        CreatedAt = createdAt;
        LastUsedAt = lastUsedAt;
    }

    public IdentityId Id { get; }

    public string DisplayName { get; private set; }

    public BrowserProfileId ProfileId { get; }

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset? LastUsedAt { get; private set; }

    internal void Rename(string displayName) => DisplayName = Names.Require(displayName, "identity");

    internal void MarkUsed(DateTimeOffset now) => LastUsedAt = now;
}
