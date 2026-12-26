using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
using Scryer;
using Scryer.Editorial;

if (args.Length > 1 || (args.Length == 1 && args[0] != "--json"))
{
    Console.Error.WriteLine("Usage: EditorialPackageDemo [--json]; embedded synthetic sources only.");
    return 2;
}
var root = Path.Combine(Path.GetTempPath(), "scryer-editorial-demo-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
try
{
    var vault = Path.Combine(root, "synthetic");
    Directory.CreateDirectory(vault);
    File.WriteAllText(Path.Combine(vault, "Alpha.md"),
        "---\nid: synthetic-alpha\napocrypha_allowed: true\n---\n# Alpha\nThe synthetic beacon indicator is amber. [[Beta]] [[Gamma]]");
    File.WriteAllText(Path.Combine(vault, "Beta.md"),
        "---\nid: synthetic-beta\napocrypha_allowed: true\n---\n# Beta\nThe synthetic harbor indicator is blue.");
    File.WriteAllText(Path.Combine(vault, "Gamma.md"),
        "---\nid: synthetic-gamma\n---\n# Gamma\nA synthetic remote indicator is white.");
    var package = Path.Combine(root, "fixture.db");
    SqliteKnowledgePackage.Create(package, VaultCompiler.Compile(vault));
    using var sources = new SqliteEditorialSources(package);
    var runner = new EditorialRunner(sources, new DemoGeneration());
    foreach (var query in new[] { "beacon", "harbor", "beacon", "unfindablefixtureterm" })
        await runner.RunAsync(query);
    if (args.Length == 1)
    {
        var options = new JsonSerializerOptions { WriteIndented = true };
        options.Converters.Add(new JsonStringEnumConverter());
        Console.WriteLine(JsonSerializer.Serialize(new { runner.Packets, runner.Chat, runner.Research }, options));
    }
    else
    {
        Console.WriteLine("OFFLINE SYNTHETIC PACKAGE DEMO — scripted generation, no product command/provider");
        foreach (var p in runner.Packets)
        {
            Console.WriteLine($"\nTurn {p.Turn}: {p.Query} [{p.Status}] policy={p.Policy.Version}");
            foreach (var s in p.Stages) Console.WriteLine($"  {s.Stage}: {s.Status} ({s.Reason})");
            Console.WriteLine($"  Sufficiency: assessed={p.Sufficient}, effective={p.EffectiveSufficiency}");
            foreach (var response in p.Responses) Console.WriteLine($"  [{response.Mode}] {response.Text}");
            foreach (var suggestion in p.Suggestions)
                Console.WriteLine($"  Oracle: {suggestion.Article.Article} core={suggestion.ConnectedCore} score={suggestion.InverseDegree}");
        }
        Console.WriteLine("\nUse --json for packets, exact projections, chat and graph provenance.");
    }
    return 0;
}
finally { Directory.Delete(root, true); }

sealed class DemoGeneration : IEditorialGeneration
{
    private int turn;
    public Task<SelectionProposal> SelectAsync(EditorialRequest request, CancellationToken token)
    {
        turn++;
        var title = request.Query == "harbor" ? "Beta" : "Alpha";
        var handle = request.Evidence.Single(e => e.Title == title).Handle;
        return Task.FromResult(new SelectionProposal([handle], turn == 2 ? Judgment.True : Judgment.False, Judgment.Unknown));
    }
    public Task<AnswerProposal> ComposeAsync(EditorialStage stage, EditorialRequest request, CancellationToken token)
    {
        if (turn == 3 && stage == EditorialStage.Apocrypha)
            throw new EditorialException(EditorialFailure.Provider);
        var text = stage switch
        {
            EditorialStage.Scry when turn == 2 => "The synthetic evidence leaves the explanation unresolved.",
            EditorialStage.Scry => "A bounded factual response was accepted from the synthetic evidence.",
            EditorialStage.Apocrypha => "Fictional illustration: an imaginary observer compares the indicators.",
            EditorialStage.Speculate => "Hypothesis only: the indicators might share an explanation.",
            _ => throw new InvalidOperationException("No script for this stage.")
        };
        return Task.FromResult(new AnswerProposal(text, [request.Evidence[0].Handle],
            stage == EditorialStage.Scry ? turn == 2 ? Judgment.False : Judgment.True : Judgment.Unknown,
            stage == EditorialStage.Scry ? Judgment.True : Judgment.Unknown));
    }
}
