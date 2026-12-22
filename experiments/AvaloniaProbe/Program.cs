using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Scryer;
using ScourStore;

using Scryer.Desktop.View;

namespace AvaloniaProbe;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        if (args.Length > 0 && (args.Length != 1 || args[0] != "--scenario"))
            throw new ArgumentException("Expected no arguments or --scenario.");
        ProbeApp.ScenarioMode = args.Length == 1;
        AppBuilder.Configure<ProbeApp>().UsePlatformDetect().StartWithClassicDesktopLifetime([]);
    }
}

public sealed class ProbeApp : Application
{
    internal static bool ScenarioMode { get; set; }
    public override void Initialize() => Styles.Add(new FluentTheme());
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            if (ScenarioMode)
            {
                var scenario = new SyntheticScenario();
                var window = new SessionWindow(scenario.Session);
                desktop.MainWindow = window;
                window.Closed += (_, _) => scenario.Release();
                window.Opened += (_, _) => _ = Task.Run(async () =>
                {
                    try { await scenario.RunAsync(Console.In, Console.Out,
                        (snapshot, theme) => ProbeCapture.CaptureAsync(window, scenario.Session, snapshot, theme)); }
                    finally
                    {
                        Dispatcher.UIThread.Post(() => desktop.Shutdown());
                    }
                });
                base.OnFrameworkInitializationCompleted();
                return;
            }
            var records = RecordStore.FromPlaintext([
                new("sample-note", "Sample note", "letter", "Example", SyntheticDocument.Body)]).CreateSession();
            var session = new RunningInquirySession(sink => new Shell(TextWriter.Null, null, new DemoLookup(),
                new DemoCreative(), apocrypha: new DemoCreative(),
                oraclePreview: (q, _) => new(q, "synthetic", "ok", ["sample"], [], false, false),
                oracle: new DemoOracle(), records: records, handoffUpdate: sink));
            desktop.MainWindow = new SessionWindow(session);
        }
        base.OnFrameworkInitializationCompleted();
    }
}

internal sealed class DemoLookup : IScryOutcomeLookup
{
    public string Lookup(string inquiry) => throw new NotSupportedException();
    public ValidatedScryOutcome LookupOutcome(string inquiry, Action<string> trace, Action<string>? researchTrace = null)
    {
        trace("state=search");
        if (inquiry.Contains("missing", StringComparison.OrdinalIgnoreCase))
            return new("No matching synthetic material.", false, null, true, []);
        trace("state=select-starts candidates=1");
        trace("state=compose");
        trace("state=validate valid=true");
        return new("This is a synthetic answer; no vault or provider was used.", true, true, false,
            [new(new CompositionEvidence("Synthetic source", "", "Fixture evidence."), "fixture")]);
    }
}
internal sealed class DemoOracle : IOracleComposer
{
    public string Oracle(OfflineOraclePacket.Packet packet) => "A synthetic oracle response.";
    public string Oracle(OfflineOraclePacket.Packet packet, IReadOnlyList<SessionExchange> history) => Oracle(packet);
}
internal sealed class DemoCreative : ISpeculation, IApocrypha
{
    public string Speculate(string? query, IReadOnlyList<SessionExchange> history,
        IReadOnlyList<CompositionEvidence> pastEvidence, bool newSearch, string? startLabel = null) =>
        "A synthetic speculation.";
    public string Generate(string? query, IReadOnlyList<SessionExchange> history,
        IReadOnlyList<CompositionEvidence> pastEvidence, bool newSearch, string? startLabel = null) =>
        "A synthetic apocryphal response.";
}
