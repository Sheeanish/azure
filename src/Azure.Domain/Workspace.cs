namespace Azure.Domain;

/// <summary>
/// The aggregate that owns identities, profile references, instance records, collections and layout,
/// and keeps the rules between them. It holds no browser controller.
/// </summary>
public sealed class Workspace
{
    private readonly List<BrowserProfile> _profiles;
    private readonly List<SavedIdentity> _identities;
    private readonly List<SiteAccountBinding> _bindings;
    private readonly List<LiveWebsiteInstance> _instances;
    private readonly List<Collection> _collections;

    public Workspace(
        WorkspaceId id,
        IEnumerable<BrowserProfile>? profiles = null,
        IEnumerable<SavedIdentity>? identities = null,
        IEnumerable<SiteAccountBinding>? bindings = null,
        IEnumerable<LiveWebsiteInstance>? instances = null,
        IEnumerable<Collection>? collections = null,
        Layout? layout = null)
    {
        Id = id;
        _profiles = [.. profiles ?? []];
        _identities = [.. identities ?? []];
        _bindings = [.. bindings ?? []];
        _instances = [.. instances ?? []];
        _collections = [.. collections ?? []];
        Layout = layout ?? new Layout();
        CheckReferences();
    }

    public WorkspaceId Id { get; }

    public IReadOnlyList<BrowserProfile> Profiles => _profiles;

    public IReadOnlyList<SavedIdentity> Identities => _identities;

    public IReadOnlyList<SiteAccountBinding> Bindings => _bindings;

    public IReadOnlyList<LiveWebsiteInstance> Instances => _instances;

    public IReadOnlyList<Collection> Collections => _collections;

    public Layout Layout { get; }

    public int LiveCount => _instances.Count(i => i.State.IsLive());

    public static Workspace CreateNew() => new(WorkspaceId.New());

    // Identities and profiles

    /// <summary>Creates the identity together with its own new profile, so two identities never share one.</summary>
    public SavedIdentity AddIdentity(string displayName, DateTimeOffset now)
    {
        var profile = BrowserProfile.Create(now);
        var identity = new SavedIdentity(IdentityId.New(), displayName, profile.Id, now);
        if (_identities.Any(i => SameName(i.DisplayName, identity.DisplayName)))
        {
            throw new DomainException($"An identity named \"{identity.DisplayName}\" already exists.");
        }

        _profiles.Add(profile);
        _identities.Add(identity);
        return identity;
    }

    public void RenameIdentity(IdentityId id, string displayName)
    {
        if (_identities.Any(i => i.Id != id && SameName(i.DisplayName, displayName.Trim())))
        {
            throw new DomainException($"An identity named \"{displayName.Trim()}\" already exists.");
        }

        GetIdentity(id).Rename(displayName);
    }

    public SavedIdentity GetIdentity(IdentityId id) =>
        _identities.Find(i => i.Id == id) ?? throw new DomainException("That identity no longer exists.");

    public SavedIdentity GetIdentityOf(BrowserProfileId profileId) => _identities.Single(i => i.ProfileId == profileId);

    public BrowserProfile GetProfile(BrowserProfileId id) =>
        _profiles.Find(p => p.Id == id) ?? throw new DomainException("That browser profile no longer exists.");

    /// <summary>
    /// Records which account an identity uses on a site. One identity holds one account per site,
    /// because its profile has a single cookie store.
    /// </summary>
    public SiteAccountBinding BindSiteAccount(IdentityId identityId, Uri site, string accountLabel)
    {
        GetIdentity(identityId);
        var origin = WebAddress.Origin(WebAddress.Require(site));
        var label = Names.Require(accountLabel, "account");
        var existing = _bindings.Find(b => b.IdentityId == identityId && b.SiteOrigin == origin);
        if (existing is not null)
        {
            return SameName(existing.AccountLabel, label)
                ? existing
                : throw new DomainException(
                    $"This identity already uses the account \"{existing.AccountLabel}\" on {origin}. " +
                    "A different account needs its own identity.");
        }

        var binding = new SiteAccountBinding(SiteAccountBindingId.New(), identityId, origin, label);
        _bindings.Add(binding);
        return binding;
    }

    public void RemoveBinding(SiteAccountBindingId id) => _bindings.RemoveAll(b => b.Id == id);

    // Instances

    /// <summary>
    /// Adds a page that uses the identity's profile. Calling it again for the same identity is how the
    /// user intentionally shares one login between pages.
    /// </summary>
    public LiveWebsiteInstance AddInstance(IdentityId identityId, Uri uri, DateTimeOffset now)
    {
        var identity = GetIdentity(identityId);
        var instance = new LiveWebsiteInstance(InstanceId.New(), identity.ProfileId, uri);
        _instances.Add(instance);
        Layout.Append(instance.Id);
        Layout.ActiveInstance ??= instance.Id;
        identity.MarkUsed(now);
        return instance;
    }

    public LiveWebsiteInstance GetInstance(InstanceId id) =>
        _instances.Find(i => i.Id == id) ?? throw new DomainException("That page no longer exists.");

    /// <summary>Forgets a closed page. The identity and its login stay.</summary>
    public void ForgetInstance(InstanceId id)
    {
        var instance = GetInstance(id);
        if (instance.State != InstanceState.Closed)
        {
            throw new DomainException("Close the page before removing it.");
        }

        _instances.Remove(instance);
        Layout.Remove(id);
        foreach (var collection in _collections)
        {
            collection.Remove(id);
        }
    }

    // Collections

    public Collection AddCollection(string name)
    {
        var collection = new Collection(CollectionId.New(), name);
        if (_collections.Any(c => SameName(c.Name, collection.Name)))
        {
            throw new DomainException($"A collection named \"{collection.Name}\" already exists.");
        }

        _collections.Add(collection);
        return collection;
    }

    public Collection GetCollection(CollectionId id) =>
        _collections.Find(c => c.Id == id) ?? throw new DomainException("That collection no longer exists.");

    public void AddToCollection(CollectionId collectionId, InstanceId instanceId)
    {
        GetInstance(instanceId);
        GetCollection(collectionId).Add(instanceId);
    }

    public void RemoveFromCollection(CollectionId collectionId, InstanceId instanceId) =>
        GetCollection(collectionId).Remove(instanceId);

    /// <summary>Removes the grouping only. Its pages keep running.</summary>
    public void RemoveCollection(CollectionId id)
    {
        _collections.RemoveAll(c => c.Id == id);
        if (Layout.ActiveCollection == id)
        {
            Layout.ActiveCollection = null;
        }
    }

    // Layout

    public void SetLayoutMode(LayoutMode mode) => Layout.Mode = mode;

    public void ShowCollection(CollectionId? id)
    {
        if (id is { } collectionId)
        {
            GetCollection(collectionId);
        }

        Layout.ActiveCollection = id;
    }

    public void Activate(InstanceId id)
    {
        GetInstance(id);
        Layout.ActiveInstance = id;
    }

    public void MoveInstance(InstanceId id, int index)
    {
        GetInstance(id);
        Layout.Move(id, index);
    }

    /// <summary>Instances in the current scope, in layout order. Closed pages have no tile.</summary>
    public IReadOnlyList<InstanceId> InstancesInScope()
    {
        var members = Layout.ActiveCollection is { } id ? GetCollection(id).Members : null;
        return [.. Layout.Order.Where(i =>
            GetInstance(i).State != InstanceState.Closed && (members is null || members.Contains(i)))];
    }

    /// <summary>The instances the current layout puts on screen.</summary>
    public IReadOnlyList<InstanceId> VisibleInstances()
    {
        var scope = InstancesInScope();
        if (Layout.Mode == LayoutMode.Grid || scope.Count == 0)
        {
            return scope;
        }

        return [Layout.ActiveInstance is { } active && scope.Contains(active) ? active : scope[0]];
    }

    private static bool SameName(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private void CheckReferences()
    {
        var profiles = _profiles.Select(p => p.Id).ToHashSet();
        var instances = _instances.Select(i => i.Id).ToHashSet();
        var identities = _identities.Select(i => i.Id).ToHashSet();
        var consistent =
            _identities.All(i => profiles.Contains(i.ProfileId))
            && _identities.Select(i => i.ProfileId).Distinct().Count() == _identities.Count
            && _profiles.All(p => _identities.Exists(i => i.ProfileId == p.Id))
            && _profiles.Select(p => p.EngineProfileName).Distinct().Count() == _profiles.Count
            && _bindings.All(b => identities.Contains(b.IdentityId))
            && _instances.All(i => profiles.Contains(i.ProfileId))
            && _collections.All(c => c.Members.All(instances.Contains))
            && instances.SetEquals(Layout.Order)
            && (Layout.ActiveInstance is not { } active || instances.Contains(active))
            && (Layout.ActiveCollection is not { } shown || _collections.Exists(c => c.Id == shown));
        if (!consistent)
        {
            throw new DomainException("The saved workspace has broken references.");
        }
    }
}
