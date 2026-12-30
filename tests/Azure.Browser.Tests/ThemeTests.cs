using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Azure.Browser.Tests;

[Collection(BrowserCollection.Name)]
public sealed class ThemeTests(BrowserFixture fixture)
{
    private sealed record Choice(string Label);

    [Fact]
    public Task A_box_shows_the_chosen_entry_in_readable_colours() => fixture.RunAsync(() =>
    {
        var theme = (ResourceDictionary)System.Windows.Application.LoadComponent(
            new Uri("/Azure.Desktop;component/Theme.xaml", UriKind.Relative));
        var box = new ComboBox { ItemsSource = new[] { new Choice("Active page") }, DisplayMemberPath = "Label", SelectedIndex = 0 };
        var window = new Window { Resources = theme, Content = box, Width = 300, Height = 100, ShowInTaskbar = false };
        window.Show();
        try
        {
            window.UpdateLayout();
            var text = Assert.Single(TextsUnder(box), t => t.Text == "Active page");
            Assert.Equal(((SolidColorBrush)theme["TextBrush"]).Color, ((SolidColorBrush)text.Foreground).Color);
        }
        finally
        {
            window.Close();
        }

        return Task.CompletedTask;
    });

    private static IEnumerable<TextBlock> TextsUnder(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is TextBlock text)
            {
                yield return text;
            }

            foreach (var deeper in TextsUnder(child))
            {
                yield return deeper;
            }
        }
    }
}
