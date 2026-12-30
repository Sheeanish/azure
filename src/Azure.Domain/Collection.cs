namespace Azure.Domain;

/// <summary>Named, ordered references to instances. It never owns a browser controller.</summary>
public sealed class Collection
{
    private readonly List<InstanceId> _members;

    public Collection(CollectionId id, string name, IEnumerable<InstanceId>? members = null)
    {
        Id = id;
        Name = Names.Require(name, "collection");
        _members = [.. (members ?? []).Distinct()];
    }

    public CollectionId Id { get; }

    public string Name { get; private set; }

    public IReadOnlyList<InstanceId> Members => _members;

    internal void Rename(string name) => Name = Names.Require(name, "collection");

    internal void Add(InstanceId id)
    {
        if (!_members.Contains(id))
        {
            _members.Add(id);
        }
    }

    internal void Remove(InstanceId id) => _members.Remove(id);
}
