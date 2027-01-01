using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;

namespace Scryer.Desktop.View;

// Explicit colors avoid the platform's light Expander template in dark menus.
internal sealed class DisclosurePanel : StackPanel
{
    public ToggleButton Toggle { get; }

    public DisclosurePanel(string heading, string text, InterfaceTheme theme)
    {
        Toggle = new ToggleButton
        {
            Content = heading, Foreground = theme.Text, Background = theme.Button,
            HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Left,
            FontFamily = theme.Font, Padding = new Thickness(10, 8)
        };
        var details = new Border
        {
            Background = theme.State, Padding = new Thickness(10),
            IsVisible = false,
            Child = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap,
                Foreground = theme.Text, FontFamily = theme.Font }
        };
        Toggle.IsCheckedChanged += (_, _) => details.IsVisible = Toggle.IsChecked == true;
        Children.Add(Toggle);
        Children.Add(details);
    }
}
