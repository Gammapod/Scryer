using Avalonia;
using Avalonia.Browser;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;
using Scryer.Desktop.View;

internal static class Program
{
    private static Task Main(string[] args) =>
        AppBuilder.Configure<BrowserSessionApp>().StartBrowserAppAsync("out");
}

public sealed class BrowserSessionApp : Application
{
    public override void Initialize() => Styles.Add(new FluentTheme());

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is ISingleViewApplicationLifetime lifetime)
            lifetime.MainView = new SessionView(new SyntheticSession());
        base.OnFrameworkInitializationCompleted();
    }
}
