using System.Windows;
using System.Windows.Controls;
using Azure.Browser.WebView2;

namespace Azure.Desktop.Controls;

/// <summary>A tile with a place for one browser control.</summary>
public interface ISurfaceTile
{
    FrameworkElement Root { get; }

    void SetSurface(FrameworkElement? surface);
}

/// <summary>
/// Holds every tile for as long as its page exists. A layout change only moves, sizes or hides tiles. It
/// never removes one, moves one to another parent or recycles one, because each of those could destroy
/// the browser control inside. That is why this is not an ItemsControl and does not virtualize.
/// </summary>
public sealed class LiveSurfacePanel : Panel, IBrowserSurfaceHost
{
    private readonly Dictionary<string, ISurfaceTile> _tiles = [];
    private readonly Dictionary<string, FrameworkElement> _surfaces = [];
    private readonly Dictionary<UIElement, Rect> _places = [];
    private List<string> _shown = [];

    /// <summary>Creates the tile for a view key. The default is a bare tile without buttons.</summary>
    public Func<string, ISurfaceTile> TileFactory { get; set; } = _ => new BareTile();

    public void AddTile(string key) => GetOrAdd(key);

    /// <summary>Shows exactly these tiles, in this order, as an even grid. The others stay, hidden.</summary>
    public void Show(IReadOnlyList<string> keys)
    {
        _shown = [.. keys];
        foreach (var key in keys)
        {
            GetOrAdd(key);
        }

        foreach (var (key, tile) in _tiles)
        {
            tile.Root.Visibility = _shown.Contains(key) ? Visibility.Visible : Visibility.Hidden;
        }

        InvalidateMeasure();
    }

    public void RemoveTile(string key)
    {
        if (_tiles.Remove(key, out var tile))
        {
            _surfaces.Remove(key);
            tile.SetSurface(null);
            Children.Remove(tile.Root);
            _places.Remove(tile.Root);
            _shown.Remove(key);
            InvalidateMeasure();
        }
    }

    void IBrowserSurfaceHost.Attach(string viewKey, FrameworkElement surface)
    {
        _surfaces[viewKey] = surface;
        GetOrAdd(viewKey).SetSurface(surface);
    }

    void IBrowserSurfaceHost.Detach(string viewKey, FrameworkElement surface)
    {
        // A late release from a failed start must not clear a newer surface reusing this tile key.
        if (_surfaces.TryGetValue(viewKey, out var attached) && ReferenceEquals(attached, surface))
        {
            _surfaces.Remove(viewKey);
            if (_tiles.TryGetValue(viewKey, out var tile))
            {
                tile.SetSurface(null);
            }
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var size = new Size(
            double.IsInfinity(availableSize.Width) ? 0 : availableSize.Width,
            double.IsInfinity(availableSize.Height) ? 0 : availableSize.Height);
        Place(size);
        foreach (UIElement child in Children)
        {
            child.Measure(_places[child].Size);
        }

        return size;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        Place(finalSize);
        foreach (UIElement child in Children)
        {
            child.Arrange(_places[child]);
        }

        return finalSize;
    }

    private void Place(Size size)
    {
        var shown = _shown.Where(_tiles.ContainsKey).ToList();
        var columns = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(shown.Count)));
        var rows = Math.Max(1, (int)Math.Ceiling(shown.Count / (double)columns));
        for (var i = 0; i < shown.Count; i++)
        {
            _places[_tiles[shown[i]].Root] = new Rect(
                i % columns * size.Width / columns, i / columns * size.Height / rows,
                size.Width / columns, size.Height / rows);
        }

        // A hidden page keeps its last size, so that hiding it does not make it lay out again.
        foreach (UIElement child in Children)
        {
            _places.TryAdd(child, new Rect(size));
        }
    }

    private ISurfaceTile GetOrAdd(string key)
    {
        if (!_tiles.TryGetValue(key, out var tile))
        {
            _tiles[key] = tile = TileFactory(key);
            tile.Root.Visibility = _shown.Contains(key) ? Visibility.Visible : Visibility.Hidden;
            Children.Add(tile.Root);
        }

        return tile;
    }

    private sealed class BareTile : ISurfaceTile
    {
        private readonly Border _border = new();

        public FrameworkElement Root => _border;

        public void SetSurface(FrameworkElement? surface) => _border.Child = surface;
    }
}
