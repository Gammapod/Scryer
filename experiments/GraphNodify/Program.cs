using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace GraphNodify;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        if (args is ["--check"])
        {
            var f = new Fixture();
            if (f.Nodes.Length != 14 || f.Edges.Length != 16 ||
                !f.Edges.Any(e => ReferenceEquals(e.Source, e.Target)) ||
                f.Edges.Count(e => ReferenceEquals(e.Source, f.Nodes[0]) && ReferenceEquals(e.Target, f.Nodes[1])) != 2)
                throw new InvalidOperationException("Synthetic fixture check failed.");
            Console.WriteLine("Synthetic fixture check passed.");
            return;
        }
        AppBuilder.Configure<App>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);
    }
}

public class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = new MainWindow();
        base.OnFrameworkInitializationCompleted();
    }
}
