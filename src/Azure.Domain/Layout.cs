namespace Azure.Domain;

public enum LayoutMode
{
    /// <summary>Every instance in scope is on screen at once.</summary>
    Grid,

    /// <summary>Only the active instance is on screen. The others stay resident behind it.</summary>
    Tabs,
}

/// <summary>Where instances appear. Changing it changes presentation only.</summary>
public sealed class Layout
{
    private readonly List<InstanceId> _order;

    public Layout(
        LayoutMode mode = LayoutMode.Grid,
        IEnumerable<InstanceId>? order = null,
        InstanceId? activeInstance = null,
        CollectionId? activeCollection = null)
    {
        Mode = mode;
        _order = [.. (order ?? []).Distinct()];
        ActiveInstance = activeInstance;
        ActiveCollection = activeCollection;
    }

    public LayoutMode Mode { get; internal set; }

    public IReadOnlyList<InstanceId> Order => _order;

    public InstanceId? ActiveInstance { get; internal set; }

    /// <summary>The collection on screen, or null for every instance.</summary>
    public CollectionId? ActiveCollection { get; internal set; }

    internal void Append(InstanceId id) => _order.Add(id);

    internal void Remove(InstanceId id)
    {
        _order.Remove(id);
        if (ActiveInstance == id)
        {
            ActiveInstance = null;
        }
    }

    internal void Move(InstanceId id, int index)
    {
        if (_order.Remove(id))
        {
            _order.Insert(Math.Clamp(index, 0, _order.Count), id);
        }
    }
}
