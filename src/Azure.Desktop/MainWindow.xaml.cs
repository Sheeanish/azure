using System.Windows;
using Azure.Desktop.Controls;
using Azure.Desktop.ViewModels;

namespace Azure.Desktop;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }

    /// <summary>The one place that holds browser controls.</summary>
    public LiveSurfacePanel BrowserSurface => Surface;

    public void Bind(MainViewModel viewModel)
    {
        Surface.TileFactory = key => new InstanceTile(viewModel.Pages.First(p => p.Key == key));
        viewModel.PlacementChanged += (_, keys) => Surface.Show(keys);
        viewModel.PageRemoved += (_, key) => Surface.RemoveTile(key);
        StateChanged += (_, _) => viewModel.SetMinimized(WindowState == WindowState.Minimized);
        DataContext = viewModel;
        Surface.Show([.. viewModel.Workspace.VisibleInstances().Select(id => id.Value.ToString("N"))]);
    }
}
