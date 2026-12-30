using System.Windows;

namespace Azure.Browser.WebView2;

/// <summary>
/// The window area that holds browser controls. A control must be inside a shown window before the
/// engine can start it, and must stay under the same parent for as long as it lives.
/// </summary>
public interface IBrowserSurfaceHost
{
    void Attach(string viewKey, FrameworkElement surface);

    void Detach(string viewKey, FrameworkElement surface);
}

public enum HostingMode
{
    /// <summary>WebView2, a child window. WPF content cannot be drawn over it.</summary>
    Standard,

    /// <summary>WebView2CompositionControl, drawn by WPF. WPF content can be drawn over it.</summary>
    Composition,
}
