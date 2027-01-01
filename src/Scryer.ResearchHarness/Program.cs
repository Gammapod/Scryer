using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;
using Scryer.Desktop.View;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args) =>
        AppBuilder.Configure<App>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);
}

internal sealed class App : Application
{
    public override void Initialize() => Styles.Add(new FluentTheme());

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var session = new SyntheticSession();
            var window = new SessionWindow(session);
            desktop.MainWindow = window;
            var resultPath = Environment.GetEnvironmentVariable("SCRYER_SYNTHETIC_PROBE_RESULT");
            if (!string.IsNullOrEmpty(resultPath))
            {
                window.Opened += async (_, _) =>
                {
                    try { await NativeProbe.Run(window, session, resultPath); }
                    finally { session.Dispose(); window.Close(); }
                };
                base.OnFrameworkInitializationCompleted();
                return;
            }
            var controls = new Window { Title = "Synthetic research stages", Width = 400, Height = 180 };
            var next = new Button { Content = "Next synthetic stage" };
            var label = new TextBlock { Text = session.Description };
            next.Click += (_, _) => { session.Next(); label.Text = session.Description; };
            controls.Content = new StackPanel { Spacing = 10, Margin = new Thickness(16), Children = { label, next } };
            window.Closed += (_, _) => { session.Dispose(); controls.Close(); };
            controls.Show();
        }
        base.OnFrameworkInitializationCompleted();
    }
}
