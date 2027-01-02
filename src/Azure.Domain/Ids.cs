namespace Azure.Domain;

// Stable identifiers. Nothing in Azure identifies a page by its position on screen.

public readonly record struct WorkspaceId(Guid Value)
{
    public static WorkspaceId New() => new(Guid.NewGuid());
}

public readonly record struct IdentityId(Guid Value)
{
    public static IdentityId New() => new(Guid.NewGuid());
}

public readonly record struct BrowserProfileId(Guid Value)
{
    public static BrowserProfileId New() => new(Guid.NewGuid());
}

public readonly record struct SiteAccountBindingId(Guid Value)
{
    public static SiteAccountBindingId New() => new(Guid.NewGuid());
}

public readonly record struct InstanceId(Guid Value)
{
    public static InstanceId New() => new(Guid.NewGuid());
}

public readonly record struct CollectionId(Guid Value)
{
    public static CollectionId New() => new(Guid.NewGuid());
}
