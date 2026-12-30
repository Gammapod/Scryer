using Avalonia;
using Avalonia.Browser;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;

internal static class Program
{
    private static Task Main(string[] args) =>
        AppBuilder.Configure<BrowserEngineApp>().StartBrowserAppAsync("out");
}

public sealed class BrowserEngineApp : Application
{
    public override void Initialize() => Styles.Add(new FluentTheme());
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is ISingleViewApplicationLifetime lifetime)
            lifetime.MainView = new EnginePanel();
        base.OnFrameworkInitializationCompleted();
    }
}
