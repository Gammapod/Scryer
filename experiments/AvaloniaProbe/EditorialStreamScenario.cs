using System.Collections.Immutable;
using Scryer;
using Scryer.Editorial;

namespace AvaloniaProbe;

/// <summary>Trusted synthetic fixture. Gates are released only by console commands.</summary>
internal sealed class EditorialStreamScenario
{
    private readonly StreamGeneration generation = new();
    public RunningInquirySession Session { get; }

    public EditorialStreamScenario()
    {
        var runner = new EditorialRunner(new Sources(), generation);
        Session = new RunningInquirySession(
            sink => new Shell(TextWriter.Null, null, new DemoLookup(), handoffUpdate: sink),
            runner);
    }

    public async Task RunCommandsAsync(TextReader input, TextWriter output)
    {
        while (true)
        {
            var command = await input.ReadLineAsync();
            if (command is null || command.Equals("quit", StringComparison.OrdinalIgnoreCase)) break;
            if (command.Equals("release", StringComparison.OrdinalIgnoreCase))
            {
                generation.ReleaseFragment();
                await output.WriteLineAsync("released cumulative provisional revision");
            }
            else if (command.Equals("accept", StringComparison.OrdinalIgnoreCase))
            {
                generation.Accept();
                await output.WriteLineAsync("final proposal released; validation and acceptance follow");
                break;
            }
            else await output.WriteLineAsync("commands: release, accept, quit");
            await output.FlushAsync();
        }
        ReleaseAll();
    }

    public void ReleaseAll() => generation.ReleaseAll();

    public static async Task CheckSequenceAsync()
    {
        var fixture = new StreamGeneration();
        var updates = new System.Collections.Concurrent.ConcurrentQueue<string>();
        var request = new EditorialRequest("synthetic sample", [], [], []);
        var running = fixture.ComposeIncrementallyAsync(EditorialStage.Scry, request, text => updates.Enqueue(text),
            CancellationToken.None);
        fixture.ReleaseFragment();
        // Queue polling is only a synchronization point in this offline check.
        while (updates.Count < 1) await Task.Delay(1);
        fixture.ReleaseFragment();
        while (updates.Count < 2) await Task.Delay(1);
        fixture.Accept();
        var proposal = await running;
        var observed = updates.ToArray();
        if (observed.Length != 2 ||
            observed[0] != "Provisional: the fixture mentions a cobalt marker." ||
            !observed[1].StartsWith(observed[0], StringComparison.Ordinal) ||
            observed[1] == observed[0] ||
            proposal.Text != "A validated synthetic answer about the cobalt marker.")
            throw new InvalidOperationException($"Synthetic incremental fixture sequence was not cumulative and final (updates={observed.Length}, proposal={proposal.Text}).");
        Console.WriteLine("PASS EDITORIAL STREAM fixture emits two cumulative provisional updates before final proposal.");
    }

    private sealed class Sources : IEditorialSources
    {
        private static readonly SourceKey Article = new("synthetic-editorial-probe", "fixture");
        private static readonly SourceKey Section = new("synthetic-editorial-probe", "fixture", 1);
        public string PackageId => "synthetic-editorial-probe";
        public SourceGraph Graph { get; } = new(
            [new(Article, "fixture", "Synthetic fixture", "", ApocryphaPermission.Missing),
             new(Section, "fixture", "Synthetic fixture", "Marker", ApocryphaPermission.Missing)],
            [new("membership", Article, Section, "membership", "synthetic", [Section], true)]);
        public ImmutableArray<SourceKey> Search(string query, int limit) => [Section];
        public ResolvedSource Resolve(SourceKey section, int maxCharacters) =>
            new("Synthetic fixture evidence: a cobalt marker is described. No authored setting material.", false);
    }

    private sealed class StreamGeneration : IIncrementalEditorialGeneration, IEditorialSelectionIdentity
    {
        private readonly SemaphoreSlim releases = new(0);
        private int fragment;
        private int accepted;
        public string? SelectionIdentity => "synthetic:offline-probe";
        public Task<SelectionProposal> SelectAsync(EditorialRequest request, CancellationToken token) =>
            Task.FromResult(new SelectionProposal(["e1"], Judgment.False, Judgment.False));
        public Task<AnswerProposal> ComposeAsync(EditorialStage stage, EditorialRequest request, CancellationToken token) =>
            Task.FromResult(new AnswerProposal("A validated synthetic answer about the cobalt marker.", ["e1"],
                Judgment.True, Judgment.False));
        public async Task<AnswerProposal> ComposeIncrementallyAsync(EditorialStage stage, EditorialRequest request,
            Action<string> onText, CancellationToken cancellationToken)
        {
            for (var i = 1; i <= 2; i++)
            {
                await releases.WaitAsync(cancellationToken).ConfigureAwait(false);
                fragment = i;
                onText(i == 1
                    ? "Provisional: the fixture mentions a cobalt marker."
                    : "Provisional: the fixture mentions a cobalt marker. Its role remains unverified.");
            }
            await releases.WaitAsync(cancellationToken).ConfigureAwait(false);
            Interlocked.Exchange(ref accepted, 1);
            return new("A validated synthetic answer about the cobalt marker.", ["e1"],
                Judgment.True, Judgment.False);
        }
        public void ReleaseFragment() => releases.Release();
        public void Accept() => releases.Release();
        public void ReleaseAll()
        {
            // Unblock all waits during window close; no provider or external work exists.
            releases.Release(3);
        }
    }
}
