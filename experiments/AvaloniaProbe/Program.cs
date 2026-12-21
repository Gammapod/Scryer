using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;
using Scryer;
using ScourStore;

namespace AvaloniaProbe;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args) =>
        AppBuilder.Configure<ProbeApp>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);
}

public sealed class ProbeApp : Application
{
    public override void Initialize() => Styles.Add(new FluentTheme());
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var records = RecordStore.FromPlaintext([
                new("sample-note", "Sample note", "letter", "Example", "A synthetic record body.\n")]).CreateSession();
            var session = new RunningInquirySession(sink => new Shell(TextWriter.Null, null, new DemoLookup(),
                new DemoCreative(), apocrypha: new DemoCreative(),
                oraclePreview: (q, _) => new(q, "synthetic", "ok", ["sample"], [], false, false),
                oracle: new DemoOracle(), records: records, handoffUpdate: sink));
            desktop.MainWindow = new ProbeWindow(session);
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
