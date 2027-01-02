using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Azure.Desktop.ViewModels;

namespace Azure.Desktop.Controls;

public partial class InstanceTile : UserControl, ISurfaceTile
{
    public InstanceTile(InstanceViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }

    public FrameworkElement Root => this;

    private InstanceViewModel ViewModel => (InstanceViewModel)DataContext;

    public void SetSurface(FrameworkElement? surface)
    {
        if (surface is not null)
        {
            surface.GotFocus += (_, _) => ViewModel.ActivateCommand.Execute(null);
        }

        Surface.Content = surface;
    }

    private void OnHeaderClick(object sender, MouseButtonEventArgs e) => ViewModel.ActivateCommand.Execute(null);

    private void OnMoreClick(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = (Button)sender, Placement = PlacementMode.Bottom };
        menu.Items.Add(new MenuItem { Header = "Back", Command = ViewModel.GoBackCommand });
        menu.Items.Add(new MenuItem { Header = "Forward", Command = ViewModel.GoForwardCommand });
        menu.Items.Add(new MenuItem { Header = "Reload", Command = ViewModel.ReloadCommand });
        menu.Items.Add(new Separator());
        menu.Items.Add(new MenuItem { Header = "Open another page with this login", Command = ViewModel.DuplicateCommand });
        menu.Items.Add(new MenuItem { Header = "Move earlier", Command = ViewModel.MoveEarlierCommand });
        menu.Items.Add(new MenuItem { Header = "Move later", Command = ViewModel.MoveLaterCommand });
        var collections = ViewModel.GetCollectionChoices();
        if (collections.Count > 0)
        {
            menu.Items.Add(new Separator());
        }

        foreach (var choice in collections)
        {
            var item = new MenuItem { Header = choice.Name, IsCheckable = true, IsChecked = choice.IsMember };
            item.Click += (_, _) => choice.Toggle();
            menu.Items.Add(item);
        }

        menu.IsOpen = true;
    }
}
