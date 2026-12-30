using Avalonia;
using Avalonia.Automation;
using Avalonia.Browser;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Themes.Fluent;

internal static class Program
{
    private static Task Main(string[] args) =>
        AppBuilder.Configure<AccessibilityComparisonApp>().StartBrowserAppAsync("out");
}

public sealed class AccessibilityComparisonApp : Application
{
    public override void Initialize() => Styles.Add(new FluentTheme());

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is ISingleViewApplicationLifetime lifetime)
        {
            var label = new TextBlock { Text = "Comparison input" };
            var input = new TextBox { Watermark = "Type here", Width = 260, HorizontalAlignment = HorizontalAlignment.Left };
            AutomationProperties.SetLabeledBy(input, label);
            AutomationProperties.SetName(input, "Comparison input");
            var status = new TextBlock { Text = "Button has not been pressed." };
            var button = new Button { Content = "Comparison button", HorizontalAlignment = HorizontalAlignment.Left };
            button.Click += (_, _) => status.Text = "Button was pressed.";
            lifetime.MainView = new StackPanel
            {
                Margin = new Thickness(24),
                Spacing = 12,
                Children =
                {
                    new TextBlock { Text = "Stock Avalonia browser accessibility comparison" },
                    label, input, button, status
                }
            };
        }
        base.OnFrameworkInitializationCompleted();
    }
}
