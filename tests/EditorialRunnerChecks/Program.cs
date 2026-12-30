using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
using Scryer;
using Scryer.Editorial;

if (args.Length != 0 && !args.SequenceEqual(["--demo"]))
{
    Console.Error.WriteLine("Usage: EditorialRunnerChecks [--demo]");
    return 2;
}

if (args.Length == 1)
{
    var source = Fixtures.Basic();
    source.Find = (query, _) => query == "first" ? [Fixtures.Key("A", 1)] : [Fixtures.Key("B", 1)];
    var generator = new Generator
    {
        Select = (request, _) => Task.FromResult(new SelectionProposal(["e1"], Judgment.True, Judgment.Unknown) { QuestionType = EditorialQuestionType.Interpretive })
    };
    var runner = new EditorialRunner(source, generator);
    var options = new JsonSerializerOptions { Converters = { new JsonStringEnumConverter() } };
    foreach (var query in new[] { "first", "second" })
        Console.WriteLine(JsonSerializer.Serialize(await runner.RunAsync(query), options));
    return 0;
}

var checks = new (string Name, Func<Task> Run)[]
{
    ("editorial stages execute in fixed order", Checks.Order),
    ("static opening uses package identities once without provider", Checks.Opening),
    ("static opening is excluded from guarded history", Checks.OpeningGuardedHistory),
    ("TIMING fixed events and first fragment", Checks.TimingEvents),
    ("TIMING skipped and cancelled stages", Checks.TimingSkippedCancelled),
    ("TIMING sink failure is nonfatal", Checks.TimingFailure),
    ("TIMING opt-in stderr schema", Checks.TimingOptIn),
    ("TIMING model cancellation outcome", Checks.TimingModelCancellation),
    ("USAGE opt-in call schema failure and cancellation", Checks.UsageCalls),
    ("USAGE selected adapter identity and unsafe model", Checks.UsageIdentity),
    ("METRICS rolling snapshot and privacy", Checks.MetricsRolling),
    ("EXPORT retained packets metrics and create-only save", Checks.Export),
    ("EXPORT running snapshot is detached", Checks.ExportRunning),
    ("METRICS failure and cancellation", Checks.MetricsFailures),
    ("METRICS selected identity without stderr", Checks.MetricsIdentity),
    ("METRICS optional usage is per call", Checks.MetricsUsage),
    ("USAGE invalid diagnostic element is nonfatal", Checks.UsageInvalidElement),
    ("METRICS aggregate window statistics", Checks.MetricsAggregates),
    ("METRICS interrupted runner is not completed", Checks.MetricsInterrupted),
    ("METRICS aggregate partial usage and overflow", Checks.MetricsAggregatePartial),
    ("METRICS latest versus preceding baseline", Checks.MetricsComparison),
    ("NULL-READING empty outcomes generate after Oracle", Checks.Empty),
    ("NULL-READING context and separate failures", Checks.NullReadingBoundary),
    ("evidence states and invalid enum rejection", Checks.Judgments),
    ("selection handles must be offered unique and bounded", Checks.Selections),
    ("answers reject invalid citations empty unsafe and copied bodies", Checks.Answers),
    ("speculation follows question type and evidence state", Checks.Speculation),
    ("multi-turn direct-only research separates history prefix and provenance", Checks.MultipleTurns),
    ("cited research uses stage-local accepted citations only", Checks.CitedResearch),
    ("recent window includes exactly current plus nine previous turns", Checks.Window),
    ("running and terminal snapshots remain immutable", Checks.Snapshots),
    ("apocrypha filters article permissions and provenance edges", Checks.Apocrypha),
    ("apocrypha requires partial or strong and fitting connected bodies", Checks.ApocryphaGates),
    ("context item and body budgets record omissions", Checks.Budgets),
    ("provider safety adapter and recovery failures never retry", Checks.Failures),
    ("late answer cancellation preserves earlier accepted output", Checks.Cancellation),
    ("late selection and pre-cancelled turns accept no output", Checks.SelectionCancellation),
    ("cancellation during resolution stops further source reads", Checks.ResolutionCancellation),
    ("failed composition retains no uncited research or rejected chat", Checks.FailedResearch),
    ("recovery failure takes precedence over simultaneous cancellation", Checks.RecoveryCancellation),
    ("concurrent and reentrant runs are refused", Checks.Busy),
    ("oracle uses distinct degree exact fractions ties and top five", Checks.Oracle),
    ("oracle prioritizes most recent cited research", Checks.OracleRecency),
    ("invalid source graph and search results fail closed", Checks.Sources),
    ("provider/model changes require explicit packet-context transfer confirmation", Checks.ContextTransfer),
    ("bound transfer checks exact prior and destination identities at runner start", Checks.BoundTransfer),
    ("CLI editorial session approval and confirmed context transfer", Checks.CliConsent),
    ("CLI static opening is provider independent and preserves first turn consent", Checks.CliOpening),
    ("CLI distinguishes null reading from failed and generated output", Checks.CliNullReading),
    ("CLI opening rejects startup output beyond static opening limit", Checks.CliOpeningLimit),
    ("CLI editorial failures expose only safe provider codes and validated request references", Checks.CliDiagnostic),
    ("editorial topic labels resolve exact stage-local identities", Checks.TopicLabels),
    ("CLI shows resolved editorial citations and Oracle topics", Checks.CliTopics),
    ("invalid queries and policies do not start turns", Checks.Inputs)
};
var failures = 0;
foreach (var (name, run) in checks)
{
    try
    {
        await run();
        Console.WriteLine($"PASS {name}");
    }
    catch (Exception error)
    {
        failures++;
        Console.Error.WriteLine($"FAIL {name}: {error}");
    }
}
Console.WriteLine($"{checks.Length - failures}/{checks.Length} checks passed.");
return failures == 0 ? 0 : 1;

static class Checks
{
    public static async Task Export()
    {
        var previous = Environment.GetEnvironmentVariable("SCRYER_EDITORIAL_METRICS");
        Environment.SetEnvironmentVariable("SCRYER_EDITORIAL_METRICS", "1");
        var source = Fixtures.Basic();
        source.Find = (_, _) => [Fixtures.Key("A", 1)];
        EditorialRunner runner;
        try { runner = new EditorialRunner(source, new Generator
        {
            Select = (_, _) =>
            {
                using var usage = JsonDocument.Parse("""{"prompt_tokens":23,"completion_tokens":4,"cost":0.25}""");
                EditorialUsage.Capture(usage.RootElement, true);
                return Task.FromResult(new SelectionProposal(["e1"], Judgment.Unknown, Judgment.Unknown)
                    { QuestionType = EditorialQuestionType.Interpretive });
            }
        }); }
        finally { Environment.SetEnvironmentVariable("SCRYER_EDITORIAL_METRICS", previous); }
        runner.Initialize("private opening text");
        for (var i = 1; i <= 12; i++)
            await runner.RunAsync($"private question {i} \" <untrusted>");
        var snapshot = runner.ExportSnapshot;
        if (snapshot.Schema != 3 || snapshot.Packets.Length != 13 || runner.Metrics.RecentTurns.Length != 10)
            throw new Exception("Export missed retained packets or window changed.");
        var options = new JsonSerializerOptions { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };
        for (var i = 0; i < runner.Packets.Length; i++)
        {
            var original = JsonSerializer.SerializeToElement(runner.Packets[i], options);
            var exported = snapshot.Packets[i];
            if (exported.TryGetProperty("Direct", out _) || exported.TryGetProperty("Adjacent", out _))
                throw new Exception("Packet graph was exported.");
            foreach (var property in original.EnumerateObject().Where(p => p.Name is not ("Direct" or "Adjacent")))
                if (exported.GetProperty(property.Name).GetRawText() != property.Value.GetRawText())
                    throw new Exception($"Packet {i} lost or changed {property.Name}.");
        }
        var serialized = JsonSerializer.SerializeToElement(snapshot);
        if (serialized.TryGetProperty("Metrics", out _))
            throw new Exception("Derived report was exported.");
        if (!snapshot.Packets[12].GetProperty("Metrics").GetRawText().Contains("\"InputTokens\":23"))
            throw new Exception("Retained token usage missing.");
        var fileOptions = new JsonSerializerOptions { WriteIndented = true, Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };
        var oldBytes = JsonSerializer.SerializeToUtf8Bytes(new { Schema = 2, Metrics = runner.Metrics, Packets = runner.Packets }, fileOptions).Length;
        var newBytes = JsonSerializer.SerializeToUtf8Bytes(snapshot, fileOptions).Length;
        Console.WriteLine($"Synthetic export size (opening + 12 turns): schema 2 {oldBytes} bytes; schema 3 {newBytes} bytes.");
        var firstTurn = snapshot.Packets[1];
        if (firstTurn.GetProperty("Query").GetString() != "private question 1 \" <untrusted>" ||
            firstTurn.GetProperty("Metrics").GetProperty("Turn").GetInt32() != 1 ||
            !firstTurn.GetProperty("Responses").EnumerateArray().Any(r =>
                r.GetProperty("Text").GetString() == "This is an original synthetic response for the offline fixture.") ||
            firstTurn.GetProperty("Projections").GetArrayLength() == 0 ||
            !firstTurn.GetProperty("Projections").GetRawText().Contains("Synthetic source body", StringComparison.Ordinal) ||
            snapshot.Packets[12].GetProperty("Metrics").GetProperty("Turn").GetInt32() != 12)
            throw new Exception("Retained questions, responses, projections or older metrics missing.");
        var directory = Path.Combine(Path.GetTempPath(), "scryer-export-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var path = Path.Combine(directory, "export.json");
            EditorialExportFile.SaveNew(path, snapshot);
            var first = File.ReadAllText(path);
            try { EditorialExportFile.SaveNew(path, snapshot); throw new Exception("Overwrote destination."); }
            catch (IOException) { }
            if (File.ReadAllText(path) != first || Directory.GetFiles(directory).Length != 1)
                throw new Exception("Destination changed or temporary file remained.");
            using var document = JsonDocument.Parse(first);
            if (document.RootElement.GetProperty("Packets")[1].GetProperty("Query").GetString()
                != "private question 1 \" <untrusted>") throw new Exception("Untrusted text changed.");
        }
        finally { Directory.Delete(directory, true); }
    }
    public static async Task ExportRunning()
    {
        var source = Fixtures.Basic();
        source.Find = (_, _) => [Fixtures.Key("A", 1)];
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<SelectionProposal>(TaskCreationOptions.RunContinuationsAsynchronously);
        var generator = new Generator { Select = (_, _) => { entered.SetResult(); return release.Task; } };
        var runner = new EditorialRunner(source, generator);
        runner.Initialize("opening");
        var pending = runner.RunAsync("running question");
        await entered.Task;
        var captured = runner.ExportSnapshot;
        if (captured.Packets[1].GetProperty("Status").GetString() != "Running" ||
            captured.Packets[1].GetProperty("Metrics").ValueKind != JsonValueKind.Null)
            throw new Exception("Running packet was misrepresented.");
        release.SetResult(new(["e1"], Judgment.Unknown, Judgment.Unknown) { QuestionType = EditorialQuestionType.Interpretive });
        await pending;
        if (captured.Packets[1].GetProperty("Status").GetString() != "Running" ||
            runner.ExportSnapshot.Packets[1].GetProperty("Status").GetString() == "Running")
            throw new Exception("Snapshot changed after capture.");
    }
    internal static async Task OpeningGuardedHistory()
    {
        var source = Fixtures.Create(Enumerable.Range(0, 12)
            .Select(i => ($"seed{i:D2}", ApocryphaPermission.Allowed)));
        source.StartingResearch = source.Graph.Nodes.Where(n => n.Key.Section is null)
            .Select(n => n.Key).Reverse().ToImmutableArray();
        source.Find = (_, _) => [Fixtures.Key("seed00", 1)];
        var wires = new List<EditorialWireRequest>();
        var provider = new WireProvider("fixture:model")
        {
            Generate = (wire, _) =>
            {
                wires.Add(wire);
                using var input = JsonDocument.Parse(wire.InputJson);
                return Task.FromResult(input.RootElement.GetProperty("task").GetString() == "augury"
                    ? """{"handles":["e1"],"question_type":"determinate"}"""
                    : """{"text":"Synthetic guarded answer.","citations":["e1"],"evidence_state":"strong"}""");
            }
        };
        var runner = new EditorialRunner(source, new EditorialGuardedGeneration(() => provider, () => { }));
        var openingText = "Synthetic startup diagnostic " + new string('x', 1500);
        var opening = runner.Initialize(openingText);
        Equal(12, opening.Responses.Single().Citations.Length);
        Equal(12, runner.Research.Nodes.Count(n => n.Source.Section is null &&
            n.Contributions.Any(c => c.Turn == 0 && c.Role == "direct")));
        var first = await runner.RunAsync("first question");
        Equal(TurnStatus.Completed, first.Status);
        True(wires.Count >= 2 && first.Turn == 1);
        foreach (var wire in wires)
        {
            using var json = JsonDocument.Parse(wire.InputJson);
            var history = json.RootElement.GetProperty("conversation_context");
            Equal(0, history.GetArrayLength());
            True(!wire.InputJson.Contains("Synthetic startup diagnostic", StringComparison.Ordinal));
        }
        Equal(12, runner.Packets[0].Responses.Single().Citations.Length);
        True(runner.Chat[0].IsStaticOpening && runner.Chat[0].Responses.Single().Citations.Length == 12);
        var projected = first.Projections.First().Request;
        True(projected.History.IsEmpty);
        var fakeOpening = new EditorialChat(0, opening.Query, opening.Responses) { IsStaticOpening = true };
        var invalid = projected with { History = [fakeOpening] };
        Throws<EditorialException>(() => EditorialJsonProtocol.CreateRequest(EditorialStage.Augury, invalid, new()));
        invalid = projected with { History = [fakeOpening with { Turn = 1 }] };
        Throws<EditorialException>(() => EditorialJsonProtocol.CreateRequest(EditorialStage.Augury, invalid, new()));
        Throws<ArgumentException>(() => new EditorialRunner(Fixtures.Basic(), new Generator())
            .Initialize(new string('x', EditorialRunner.MaxStaticOpening + 1)));
        var maxOpening = new EditorialRunner(Fixtures.Basic(), new Generator(), new EditorialPolicy { MaxQuery = 5 });
        Equal(EditorialRunner.MaxStaticOpening, maxOpening.Initialize(new string('x', EditorialRunner.MaxStaticOpening)).Responses.Single().Text.Length);

        var second = await runner.RunAsync("second question");
        Equal(TurnStatus.Completed, second.Status);
        var secondHistory = second.Projections.First().Request.History;
        Equal(1, secondHistory.Length);
        True(!secondHistory[0].IsStaticOpening && secondHistory[0].Turn == 1 &&
            secondHistory[0].Responses.Single().Citations.Length == 1);
        True(!wires[^1].InputJson.Contains("Synthetic startup diagnostic", StringComparison.Ordinal));

        var constrained = new EditorialPolicy { MaxContext = 5 };
        var budgetRunner = new EditorialRunner(Fixtures.Basic(),
            new EditorialGuardedGeneration(() => provider, () => { }, constrained), constrained);
        budgetRunner.Initialize("Long static opening.");
        var before = wires.Count;
        var budgetTurn = await budgetRunner.RunAsync("question");
        Equal("context_budget", Outcome(budgetTurn, EditorialStage.Augury).Reason);
        Equal(before, wires.Count);
        var oversizedProvider = new WireProvider("fixture:model")
        {
            Generate = (wire, _) => Task.FromResult(JsonDocument.Parse(wire.InputJson).RootElement.GetProperty("task").GetString() == "augury"
                ? """{"handles":["e1"],"question_type":"determinate"}"""
                : JsonSerializer.Serialize(new { text = new string('x', 1001), citations = new[] { "e1" }, sufficient = true, interpretation = false }))
        };
        var oversized = new EditorialRunner(Fixtures.Basic(), new EditorialGuardedGeneration(() => oversizedProvider, () => { }));
        oversized.Initialize(openingText);
        var rejected = await oversized.RunAsync("question");
        True(Outcome(rejected, EditorialStage.Scry).Status == StageStatus.Failed && rejected.Responses.IsEmpty);
    }
    internal static async Task Opening()
    {
        var source = Fixtures.Basic();
        source.StartingResearch = [Fixtures.Key("B"), Fixtures.Key("A")];
        var generation = new SwitchableGeneration("provider/model");
        var runner = new EditorialRunner(source, generation);
        var opening = runner.Initialize("Synthetic compiled introduction.");
        True(opening.Turn == 0 && opening.Query == "initialize scryer." && opening.IsStaticOpening);
        True(opening.Projections.Single().Request.Query == "initialize scryer.");
        Sequence(new[] { Fixtures.Key("A"), Fixtures.Key("B") }, opening.Selected);
        True(opening.Suggestions.IsEmpty && opening.Stages.All(s => s.Status == StageStatus.Skipped));
        True(opening.Responses.Single().Text == "Synthetic compiled introduction." && generation.Calls == 0);
        Sequence(new[] { "Title A", "Title B" }, EditorialTopicDisplay.Citations(source.Graph, opening, opening.Responses.Single()));
        True(ReferenceEquals(opening, runner.Initialize("Other text.")) && runner.Packets.Length == 1);
        var turn = await runner.RunAsync("first question");
        True(turn.Turn == 1 && generation.Calls > 0);
        True(generation.HistoryRequests.All(h => h.All(c => c.Turn != 0)));
        var empty = new EditorialRunner(Fixtures.Basic(), new Generator()).Initialize("Opening.");
        True(empty.Selected.IsEmpty && empty.Responses.Single().Citations.IsEmpty);
        var bad = Fixtures.Basic();
        bad.StartingResearch = [Fixtures.Key("missing")];
        Throws<EditorialException>(() => new EditorialRunner(bad, new Generator()).Initialize("Opening."));
        var late = new EditorialRunner(Fixtures.Basic(), new Generator());
        await late.RunAsync("first question");
        Throws<InvalidOperationException>(() => late.Initialize("Opening."));
    }
    internal static Task MetricsComparison()
    {
        var collector = new EditorialMetricsCollector();
        var turns = new List<EditorialMetricTurn>();
        var empty = collector.Snapshot(turns).Comparison!;
        True(empty.Latest is null && empty.BaselineTurnCount == 0 && empty.BaselineCalls.Duration is null);
        for (var i = 1; i <= 12; i++)
        {
            var start = System.Diagnostics.Stopwatch.GetTimestamp();
            collector.Begin(i, start);
            collector.Event(new("stage_start", EditorialStage.Scry, StageStatus.Running, 0));
            var scope = new EditorialUsage.Scope(i, 1, EditorialStage.Scry, start, false)
                { Input = i % 2 == 0 ? i : null, Output = 0, Provider = "chatgpt", Model = "fixture/model" };
            var fragment = System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            collector.Event(new("first_displayable_fragment", EditorialStage.Scry, null, fragment));
            collector.Call(scope, i == 11 ? StageStatus.Failed : StageStatus.Succeeded);
            if (i != 11) collector.Event(new("stage_end", EditorialStage.Scry, StageStatus.Succeeded, i));
            turns.Add(collector.End(i == 11 ? null : EditorialTurnStatus.Completed)!);
        }
        var comparison = collector.Snapshot(turns).Comparison!;
        Equal(12, comparison.Latest!.Turn);
        Equal("fixture/model", comparison.Latest.Calls.Single().Model!);
        True(comparison.Latest.Calls.Single().FirstSafeProvisionalFromCallStartMilliseconds >= 0);
        Equal(9, comparison.BaselineTurnCount);
        Equal(9, comparison.BaselineCalls.Count);
        Equal(4, comparison.BaselineCalls.InputTokens!.Samples);
        Equal(7m, comparison.BaselineCalls.InputTokens.Median);
        Equal(9, comparison.BaselineCalls.OutputTokens!.Samples);
        Equal(9, comparison.BaselineCalls.FirstSafeProvisionalFromCallStart!.Samples);
        Equal(1, comparison.BaselineCalls.Outcomes.Single(x => x.Status == EditorialTurnStageStatus.Failed).Count);
        Equal(8, comparison.BaselineStages.Single().Duration!.Samples);
        Equal(6.5d, comparison.BaselineStages.Single().Duration!.MedianMilliseconds);
        var another = new EditorialMetricsCollector();
        var t = System.Diagnostics.Stopwatch.GetTimestamp();
        another.Begin(1, t);
        var a = new EditorialUsage.Scope(1, 1, EditorialStage.Scry, t, false);
        another.Event(new("first_displayable_fragment", EditorialStage.Scry, null,
            System.Diagnostics.Stopwatch.GetElapsedTime(t).TotalMilliseconds));
        another.Call(a, StageStatus.Failed);
        another.Call(new EditorialUsage.Scope(1, 2, EditorialStage.Scry, t, false), StageStatus.Cancelled);
        var anotherTurn = another.End(null)!;
        True(another.Snapshot([anotherTurn]).Comparison!.Latest!.Calls.All(c => c.FirstSafeProvisionalFromCallStartMilliseconds is null));
        return Task.CompletedTask;
    }

    internal static Task MetricsAggregatePartial()
    {
        var collector = new EditorialMetricsCollector();
        var turns = new List<EditorialMetricTurn>();
        var start = System.Diagnostics.Stopwatch.GetTimestamp();
        collector.Begin(1, start);
        collector.Event(new("stage_start", EditorialStage.Scry, StageStatus.Running, 10));
        collector.Event(new("first_displayable_fragment", EditorialStage.Scry, null, 15));
        collector.Call(new EditorialUsage.Scope(1, 1, EditorialStage.Scry, start, false)
            { Input = 7, Cost = decimal.MaxValue }, StageStatus.Failed);
        collector.Call(new EditorialUsage.Scope(1, 2, EditorialStage.Scry, start, false)
            { Cost = 1 }, StageStatus.Cancelled);
        turns.Add(collector.End(null)!);
        var snapshot = collector.Snapshot(turns);
        var stage = snapshot.StageSummaries.Single();
        Equal(EditorialTurnStageStatus.Running, stage.Outcomes.Single().Status);
        True(stage.Duration is null);
        Equal(15d, stage.FirstProvisional!.MedianMilliseconds);
        Equal(2, stage.Calls.Count);
        Equal(1, stage.Calls.InputTokens.Samples);
        Equal(7m, stage.Calls.InputTokens.Total!.Value);
        Equal(2, stage.Calls.ReportedCost.Samples);
        True(stage.Calls.ReportedCost.Total is null);
        Equal(1, stage.Calls.Outcomes.Single(o => o.Status == EditorialTurnStageStatus.Failed).Count);
        Equal(1, stage.Calls.Outcomes.Single(o => o.Status == EditorialTurnStageStatus.Cancelled).Count);
        True(snapshot.RecentCompletedTurns.IsEmpty && snapshot.RecentTurns.Single().Outcome is null);
        collector.Begin(2, start);
        turns.Add(collector.End(EditorialTurnStatus.Failed)!);
        Equal(1, snapshot.RecentTurns.Length);
        Equal(EditorialTurnStatus.Failed, collector.Snapshot(turns).RecentTurns[^1].Outcome!.Value);
        return Task.CompletedTask;
    }

    internal static Task MetricsAggregates()
    {
        var collector = new EditorialMetricsCollector();
        var turns = new List<EditorialMetricTurn>();
        for (var i = 1; i <= 12; i++)
        {
            var start = System.Diagnostics.Stopwatch.GetTimestamp();
            collector.Begin(i, start);
            collector.Event(new("stage_start", EditorialStage.Augury, StageStatus.Running, 1));
            collector.Event(new("stage_end", EditorialStage.Augury, i % 2 == 0 ? StageStatus.Succeeded : StageStatus.Failed, 1 + i));
            collector.Event(new("stage_end", EditorialStage.Scry, StageStatus.Skipped, 1 + i));
            var scope = new EditorialUsage.Scope(i, 1, EditorialStage.Augury, start, false)
            {
                Input = i % 2 == 0 ? i : null,
                Output = 0
            };
            collector.Call(scope, i % 2 == 0 ? StageStatus.Succeeded : StageStatus.Failed);
            turns.Add(collector.End(EditorialTurnStatus.Completed)!);
        }
        var snapshot = collector.Snapshot(turns);
        Equal(10, snapshot.RecentTurns.Length);
        var augury = snapshot.StageSummaries.Single(s => s.Stage == EditorialTurnStage.Augury);
        Equal(10, augury.Observations);
        Equal(10, augury.Duration!.Samples);
        Equal(7.5, augury.Duration.MedianMilliseconds);
        Equal(3d, augury.Duration.MinimumMilliseconds);
        Equal(12d, augury.Duration.MaximumMilliseconds);
        Equal(5, augury.Outcomes.Single(o => o.Status == EditorialTurnStageStatus.Failed).Count);
        var scry = snapshot.StageSummaries.Single(s => s.Stage == EditorialTurnStage.Scry);
        True(scry.Duration is null);
        Equal(10, scry.Outcomes.Single(o => o.Status == EditorialTurnStageStatus.Skipped).Count);
        var calls = augury.Calls;
        Equal(10, calls.Count);
        Equal(5, calls.InputTokens.Samples);
        Equal(40m, calls.InputTokens.Total!.Value);
        Equal(10, calls.OutputTokens.Samples);
        Equal(0m, calls.OutputTokens.Total!.Value);
        Equal(0, calls.CachedTokens.Samples);
        True(calls.CachedTokens.Total is null);
        Equal(10, snapshot.CallSummary.Count);
        return Task.CompletedTask;
    }

    internal static async Task MetricsInterrupted()
    {
        var prior = Environment.GetEnvironmentVariable("SCRYER_EDITORIAL_METRICS");
        try
        {
            Environment.SetEnvironmentVariable("SCRYER_EDITORIAL_METRICS", "1");
            var runner = new EditorialRunner(Fixtures.Basic(), new Generator());
            runner.PacketUpdated += _ => throw new InvalidOperationException("private exception");
            try { await runner.RunAsync("private query"); throw new Exception("expected failure"); }
            catch (InvalidOperationException) { }
            var snapshot = runner.Metrics;
            True(snapshot.RecentCompletedTurns.IsEmpty);
            var interrupted = snapshot.RecentTurns.Single();
            Equal(interrupted, runner.Packets.Single().Metrics!);
            Equal(EditorialMetricTurnCompletion.Interrupted, interrupted.Completion);
            True(interrupted.Outcome is null && snapshot.TurnDuration is null);
            True(!JsonSerializer.Serialize(snapshot).Contains("private"));
            var exported = runner.ExportSnapshot.Packets.Single();
            Equal("private query", exported.GetProperty("Query").GetString());
            Equal("Interrupted", exported.GetProperty("Metrics").GetProperty("Completion").GetString());
        }
        finally { Environment.SetEnvironmentVariable("SCRYER_EDITORIAL_METRICS", prior); }
    }

    internal static async Task MetricsUsage()
    {
        var prior = Environment.GetEnvironmentVariable("SCRYER_EDITORIAL_METRICS");
        try
        {
            Environment.SetEnvironmentVariable("SCRYER_EDITORIAL_METRICS", "1");
            var runner = new EditorialRunner(Fixtures.Basic(), new Generator
            {
                Select = (_, _) =>
                {
                    using var json = JsonDocument.Parse("""{"prompt_tokens":23,"completion_tokens":4,"cost":0.25}""");
                    EditorialUsage.Capture(json.RootElement, true);
                    return Task.FromResult(new SelectionProposal([], Judgment.Unknown, Judgment.Unknown));
                }
            });
            await runner.RunAsync("fixture");
            var call = runner.Metrics.RecentCompletedTurns.Single().Calls.Single(c => c.Stage == EditorialTurnStage.Augury);
            Equal(23L, call.InputTokens!.Value);
            Equal(4L, call.OutputTokens!.Value);
            Equal(0.25m, call.ReportedCost!.Value);
            True(call.CachedTokens is null && call.ReasoningTokens is null);
        }
        finally { Environment.SetEnvironmentVariable("SCRYER_EDITORIAL_METRICS", prior); }
    }

    internal static async Task UsageInvalidElement()
    {
        var prior = Environment.GetEnvironmentVariable("SCRYER_EDITORIAL_METRICS");
        try
        {
            Environment.SetEnvironmentVariable("SCRYER_EDITORIAL_METRICS", "1");
            var runner = new EditorialRunner(Fixtures.Basic(), new Generator
            {
                Select = (_, _) =>
                {
                    var json = JsonDocument.Parse("""{"prompt_tokens":23}""");
                    var disposed = json.RootElement;
                    json.Dispose();
                    EditorialUsage.Capture(disposed, true);
                    return Task.FromResult(new SelectionProposal([], Judgment.Unknown, Judgment.Unknown));
                }
            });
            await runner.RunAsync("fixture");
            var call = runner.Metrics.RecentCompletedTurns.Single().Calls.Single(c => c.Stage == EditorialTurnStage.Augury);
            Equal(EditorialTurnStageStatus.Succeeded, call.Outcome);
            True(call.InputTokens is null);
        }
        finally { Environment.SetEnvironmentVariable("SCRYER_EDITORIAL_METRICS", prior); }
    }

    internal static async Task MetricsIdentity()
    {
        var prior = Environment.GetEnvironmentVariable("SCRYER_EDITORIAL_METRICS");
        var usage = Environment.GetEnvironmentVariable("SCRYER_EDITORIAL_USAGE");
        var error = Console.Error;
        using var capture = new StringWriter();
        using var handler = new RejectingHandler();
        using var client = new HttpClient(handler);
        try
        {
            Environment.SetEnvironmentVariable("SCRYER_EDITORIAL_METRICS", "1");
            Environment.SetEnvironmentVariable("SCRYER_EDITORIAL_USAGE", null);
            Console.SetError(capture);
            var provider = new OpenRouterEditorialProvider(client, "synthetic-key", "vendor/fixture");
            var runner = new EditorialRunner(Fixtures.Basic(), new EditorialGuardedGeneration(() => provider, () => { }));
            await runner.RunAsync("private query");
            var call = runner.Metrics.RecentCompletedTurns.Single().Calls.Single();
            Equal("openrouter", call.Provider);
            Equal("vendor/fixture", call.Model);
            True(call.InputTokens is null && call.ReportedCost is null);
            Equal("", capture.ToString());
            True(!JsonSerializer.Serialize(runner.Metrics).Contains("synthetic-key"));
        }
        finally
        {
            Console.SetError(error);
            Environment.SetEnvironmentVariable("SCRYER_EDITORIAL_USAGE", usage);
            Environment.SetEnvironmentVariable("SCRYER_EDITORIAL_METRICS", prior);
        }
    }

    internal static async Task MetricsRolling()
    {
        var prior = Environment.GetEnvironmentVariable("SCRYER_EDITORIAL_METRICS");
        try
        {
            Environment.SetEnvironmentVariable("SCRYER_EDITORIAL_METRICS", null);
            var runner = new EditorialRunner(Fixtures.Basic(), new IncrementalGenerator());
            var opening = runner.Initialize("Opening.");
            True(opening.Metrics is null);
            for (var i = 0; i < 12; i++)
            {
                var packet = await runner.RunAsync("private synthetic query");
                True(packet.Metrics is not null);
                Equal(packet.Metrics!, runner.Packets[^1].Metrics!);
            }
            var snapshot = runner.Metrics;
            Equal(1, runner.Packets[1].Metrics!.Turn);
            Equal(runner.Packets[^1].Metrics!, snapshot.RecentTurns[^1]);
            True(snapshot.Enabled);
            Equal(10, snapshot.RecentCompletedTurns.Length);
            Equal(3, snapshot.RecentCompletedTurns[0].Turn);
            Equal(12, snapshot.RecentCompletedTurns[^1].Turn);
            Equal(10, snapshot.TurnDuration!.Samples);
            True(snapshot.TurnDuration.MinimumMilliseconds <= snapshot.TurnDuration.MedianMilliseconds &&
                 snapshot.TurnDuration.MedianMilliseconds <= snapshot.TurnDuration.MaximumMilliseconds);
            True(snapshot.FirstProvisional is { Samples: > 0 });
            True(snapshot.RecentCompletedTurns.All(t => t.Stages.Length == 7 && t.Calls.Length > 0));
            True(snapshot.RecentCompletedTurns.SelectMany(t => t.Calls).All(c => c.InputTokens is null && c.Provider is null));
            True(!JsonSerializer.Serialize(snapshot).Contains("private synthetic query"));
            var old = snapshot;
            await runner.RunAsync("another private query");
            Equal(3, old.RecentCompletedTurns[0].Turn);
            Equal(4, runner.Metrics.RecentCompletedTurns[0].Turn);
        }
        finally { Environment.SetEnvironmentVariable("SCRYER_EDITORIAL_METRICS", prior); }
    }

    internal static async Task MetricsFailures()
    {
        var prior = Environment.GetEnvironmentVariable("SCRYER_EDITORIAL_METRICS");
        try
        {
            Environment.SetEnvironmentVariable("SCRYER_EDITORIAL_METRICS", null);
            var failed = new EditorialRunner(Fixtures.Basic(), new Generator
            {
                Select = (_, _) => Task.FromException<SelectionProposal>(new Exception("SECRET"))
            });
            await failed.RunAsync("private");
            var turn = failed.Metrics.RecentCompletedTurns.Single();
            Equal(EditorialTurnStageStatus.Failed, turn.Calls.Single().Outcome);
            True(turn.Stages.Any(s => s.Status == EditorialTurnStageStatus.Skipped));
            True(!JsonSerializer.Serialize(turn).Contains("SECRET"));
            using var cts = new CancellationTokenSource();
            var cancelled = new EditorialRunner(Fixtures.Basic(), new Generator
            {
                Select = (_, token) => { cts.Cancel(); return Task.FromCanceled<SelectionProposal>(token); }
            });
            await cancelled.RunAsync("private", cts.Token);
            turn = cancelled.Metrics.RecentCompletedTurns.Single();
            Equal(EditorialTurnStageStatus.Cancelled, turn.Calls.Single().Outcome);
            True(turn.Stages.Any(s => s.Status == EditorialTurnStageStatus.Cancelled));
        }
        finally { Environment.SetEnvironmentVariable("SCRYER_EDITORIAL_METRICS", prior); }
    }

    internal static async Task UsageIdentity()
    {
        var previous = Environment.GetEnvironmentVariable("SCRYER_EDITORIAL_USAGE");
        var error = Console.Error;
        using var capture = new StringWriter();
        using var handler = new RejectingHandler();
        using var client = new HttpClient(handler);
        try
        {
            Console.SetError(capture);
            Environment.SetEnvironmentVariable("SCRYER_EDITORIAL_USAGE", "1");
            IEditorialJsonProvider[] providers =
            [
                new ChatGptEditorialProvider(client, "synthetic-token", "fixture-model"),
                new OpenRouterEditorialProvider(client, "synthetic-key", "vendor/fixture-v2"),
                new OpenRouterEditorialProvider(client, "synthetic-key", "unsafe?model")
            ];
            foreach (var provider in providers)
            {
                var runner = new EditorialRunner(Fixtures.Basic(),
                    new EditorialGuardedGeneration(() => provider, () => { }));
                await runner.RunAsync("private synthetic query");
            }
            var lines = capture.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
            Equal(3, lines.Length);
            string?[] expectedProvider = ["chatgpt", "openrouter", "openrouter"];
            string?[] expectedModel = ["fixture-model", "vendor/fixture-v2", null];
            for (var i = 0; i < lines.Length; i++)
            {
                using var json = JsonDocument.Parse(lines[i]["[editorial-usage] ".Length..]);
                Equal(expectedProvider[i], json.RootElement.GetProperty("Provider").GetString());
                Equal(expectedModel[i], json.RootElement.GetProperty("Model").GetString());
                Equal((int)StageStatus.Failed, json.RootElement.GetProperty("Outcome").GetInt32());
            }
            Equal(3, handler.Calls);
            True(!capture.ToString().Contains("synthetic-token") && !capture.ToString().Contains("synthetic-key") &&
                !capture.ToString().Contains("private synthetic query") && !capture.ToString().Contains("unsafe?model"));
        }
        finally { Console.SetError(error); Environment.SetEnvironmentVariable("SCRYER_EDITORIAL_USAGE", previous); }
    }

    internal static async Task UsageCalls()
    {
        var prior = Environment.GetEnvironmentVariable("SCRYER_EDITORIAL_USAGE");
        var error = Console.Error;
        using var capture = new StringWriter();
        try
        {
            Console.SetError(capture);
            Environment.SetEnvironmentVariable("SCRYER_EDITORIAL_USAGE", null);
            await new EditorialRunner(Fixtures.Basic(), new Generator()).RunAsync("private query");
            Equal("", capture.ToString());
            Environment.SetEnvironmentVariable("SCRYER_EDITORIAL_USAGE", "1");
            var failed = new Generator { Select = (_, _) => Task.FromException<SelectionProposal>(new Exception("SECRET")) };
            await new EditorialRunner(Fixtures.Basic(), failed).RunAsync("private query");
            using var cts = new CancellationTokenSource();
            var cancelled = new Generator { Select = (_, token) =>
            {
                cts.Cancel();
                return Task.FromCanceled<SelectionProposal>(token);
            }};
            await new EditorialRunner(Fixtures.Basic(), cancelled).RunAsync("private query", cts.Token);
            var lines = capture.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
            Equal(2, lines.Length);
            for (var i = 0; i < lines.Length; i++)
            {
                True(lines[i].StartsWith("[editorial-usage] "));
                using var json = JsonDocument.Parse(lines[i]["[editorial-usage] ".Length..]);
                var root = json.RootElement;
                Equal(1, root.GetProperty("Turn").GetInt32());
                Equal(1, root.GetProperty("Call").GetInt32());
                Equal((int)EditorialStage.Augury, root.GetProperty("Stage").GetInt32());
                Equal((int)(i == 0 ? StageStatus.Failed : StageStatus.Cancelled), root.GetProperty("Outcome").GetInt32());
                True(root.GetProperty("InputTokens").ValueKind == JsonValueKind.Null);
                True(root.GetProperty("Provider").ValueKind == JsonValueKind.Null);
                True(root.GetProperty("Model").ValueKind == JsonValueKind.Null);
                True(root.GetProperty("DurationMilliseconds").GetDouble() >= 0);
            }
            True(!capture.ToString().Contains("private query") && !capture.ToString().Contains("SECRET"));
        }
        finally { Console.SetError(error); Environment.SetEnvironmentVariable("SCRYER_EDITORIAL_USAGE", prior); }
    }

    internal static async Task TimingEvents()
    {
        var events = new List<EditorialTimingEvent>();
        var packet = await new EditorialRunner(Fixtures.Basic(), new IncrementalGenerator(), timing: events.Add)
            .RunAsync("private synthetic query");
        Equal(TurnStatus.Completed, packet.Status);
        Equal(7, events.Count(e => e.Event == "stage_start"));
        Equal(7, events.Count(e => e.Event == "stage_end"));
        True(events.Any(e => e.Event == "model_start" && e.Stage == EditorialStage.Augury));
        True(events.Any(e => e.Event == "model_end" && e.Outcome == StageStatus.Succeeded));
        Equal(1, events.Count(e => e.Event == "first_displayable_fragment" && e.Stage == EditorialStage.Scry));
        True(events.All(e => e.ElapsedMilliseconds >= 0));
        True(!JsonSerializer.Serialize(events).Contains("private synthetic query"));
    }

    internal static async Task TimingSkippedCancelled()
    {
        var events = new List<EditorialTimingEvent>();
        var source = Fixtures.Basic();
        source.Find = (_, _) => [];
        await new EditorialRunner(source, new Generator(), timing: events.Add).RunAsync("fixture");
        True(events.Any(e => e.Event == "stage_end" && e.Outcome == StageStatus.Skipped));
        True(events.Any(e => e.Event == "model_start" && e.Stage == EditorialStage.NullReading));
        events.Clear();
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await new EditorialRunner(Fixtures.Basic(), new Generator(), timing: events.Add).RunAsync("fixture", cts.Token);
        Equal(7, events.Count(e => e.Event == "stage_end" && e.Outcome == StageStatus.Cancelled));
        True(!events.Any(e => e.Event == "stage_start" || e.Event == "model_start"));
    }

    internal static async Task TimingFailure()
    {
        var packet = await new EditorialRunner(Fixtures.Basic(), new Generator(),
            timing: _ => throw new InvalidOperationException()).RunAsync("fixture");
        Equal(TurnStatus.Completed, packet.Status);
    }

    internal static async Task TimingOptIn()
    {
        var previous = Environment.GetEnvironmentVariable("SCRYER_EDITORIAL_TIMING");
        var error = Console.Error;
        using var capture = new StringWriter();
        try
        {
            Console.SetError(capture);
            Environment.SetEnvironmentVariable("SCRYER_EDITORIAL_TIMING", null);
            await new EditorialRunner(Fixtures.Basic(), new Generator()).RunAsync("private fixture");
            Equal("", capture.ToString());
            Environment.SetEnvironmentVariable("SCRYER_EDITORIAL_TIMING", "1");
            await new EditorialRunner(Fixtures.Basic(), new Generator()).RunAsync("private fixture");
            var lines = capture.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
            True(lines.Length > 0);
            foreach (var line in lines)
            {
                True(line.StartsWith("[editorial-timing] "));
                using var json = JsonDocument.Parse(line["[editorial-timing] ".Length..]);
                Sequence(new[] { "Event", "Stage", "Outcome", "ElapsedMilliseconds" },
                    json.RootElement.EnumerateObject().Select(p => p.Name));
            }
            True(!capture.ToString().Contains("private fixture"));
        }
        finally
        {
            Console.SetError(error);
            Environment.SetEnvironmentVariable("SCRYER_EDITORIAL_TIMING", previous);
        }
    }

    internal static async Task TimingModelCancellation()
    {
        var events = new List<EditorialTimingEvent>();
        using var cts = new CancellationTokenSource();
        var generator = new Generator { Select = (_, token) =>
        {
            cts.Cancel();
            return Task.FromCanceled<SelectionProposal>(token);
        }};
        var packet = await new EditorialRunner(Fixtures.Basic(), generator, timing: events.Add).RunAsync("fixture", cts.Token);
        Equal(TurnStatus.Cancelled, packet.Status);
        True(events.Any(e => e.Event == "model_end" && e.Stage == EditorialStage.Augury && e.Outcome == StageStatus.Cancelled));
        True(events.Any(e => e.Event == "stage_end" && e.Stage == EditorialStage.Scry && e.Outcome == StageStatus.Cancelled));
    }

    internal static async Task Order()
    {
        var source = Fixtures.Basic();
        var generator = new Generator
        {
            Select = (_, _) => Task.FromResult(new SelectionProposal(["e1"], Judgment.True, Judgment.Unknown) { QuestionType = EditorialQuestionType.Interpretive })
        };
        EditorialRunner? runner = null;
        var observed = new List<EditorialStage>();
        source.Find = (_, _) =>
        {
            observed.Add(Running(runner!));
            return [Fixtures.Key("A", 1)];
        };
        generator.Before = _ => observed.Add(Running(runner!));
        runner = new(source, generator);
        var packet = await runner.RunAsync("synthetic question");
        Equal(TurnStatus.Completed, packet.Status);
        Sequence(Enum.GetValues<EditorialStage>(), packet.Stages.Select(s => s.Stage));
        True(packet.Stages.Where(s => s.Stage != EditorialStage.NullReading).All(s => s.Status == StageStatus.Succeeded));
        Equal(StageStatus.Skipped, Outcome(packet, EditorialStage.NullReading).Status);
        Sequence(new[] { EditorialStage.Dowsing, EditorialStage.Augury, EditorialStage.Scry,
            EditorialStage.Apocrypha, EditorialStage.Speculate }, observed);
        Sequence(new[] { EditorialStage.Scry, EditorialStage.Apocrypha, EditorialStage.Speculate },
            packet.Responses.Select(r => r.Mode));
        Equal("ranked_adjacent", Outcome(packet, EditorialStage.Oracle).Reason);
    }

    internal static async Task Empty()
    {
        var source = Fixtures.Basic();
        source.Find = (_, _) => [];
        var generator = new Generator();
        var packet = await new EditorialRunner(source, generator).RunAsync("empty");
        Equal(TurnStatus.Completed, packet.Status);
        Equal(1, generator.Calls.Count);
        Equal(EditorialStage.NullReading, generator.Calls[0].Stage);
        Equal("no_offers", generator.Calls[0].Request.NullReason);
        True(generator.Calls[0].Request.Evidence.IsEmpty);
        Equal(EditorialResponseOrigin.NullReading, packet.Responses.Single().Origin);
        Equal(StageStatus.Succeeded, Outcome(packet, EditorialStage.NullReading).Status);
        Equal("no_offers", Outcome(packet, EditorialStage.Dowsing).Reason);
        Equal("no_offers", Outcome(packet, EditorialStage.Augury).Reason);
        Equal("no_selected_evidence", Outcome(packet, EditorialStage.Scry).Reason);
        Equal(Judgment.Unknown, packet.Sufficient);
        Equal(Judgment.False, packet.EffectiveSufficiency);
        Equal("no_direct_research", Outcome(packet, EditorialStage.Speculate).Reason);
        Equal("no_research_graph", Outcome(packet, EditorialStage.Oracle).Reason);

        generator = new() { Select = (_, _) => Task.FromResult(new SelectionProposal([], Judgment.Unknown, Judgment.Unknown)) };
        packet = await new EditorialRunner(Fixtures.Basic(), generator).RunAsync("select none");
        Equal(2, generator.Calls.Count);
        Equal(EditorialStage.NullReading, generator.Calls[1].Stage);
        Equal("empty_selection", generator.Calls[1].Request.NullReason);
        True(generator.Calls[1].Request.Evidence.IsEmpty);
        Equal("empty_selection", Outcome(packet, EditorialStage.Augury).Reason);
        True(packet.Selected.IsEmpty && packet.Direct.Nodes.IsEmpty && packet.Adjacent.Nodes.IsEmpty);
        Equal("no_direct_research", Outcome(packet, EditorialStage.Speculate).Reason);
    }

    internal static async Task NullReadingBoundary()
    {
        var source = Fixtures.Basic();
        var generator = new Generator();
        EditorialRunner? runner = null;
        generator.Before = stage =>
        {
            if (stage == EditorialStage.NullReading)
                True(Outcome(runner!.Packets[^1], EditorialStage.Oracle).Status == StageStatus.Succeeded);
        };
        runner = new EditorialRunner(source, generator);
        await runner.RunAsync("first synthetic question");
        generator.Select = (_, _) => Task.FromResult(new SelectionProposal([], Judgment.Unknown, Judgment.Unknown));
        var packet = await runner.RunAsync("second synthetic question");
        Equal(TurnStatus.Completed, packet.Status);
        var request = generator.Calls.Last().Request;
        Equal("empty_selection", request.NullReason);
        True(request.ResearchTitles.Contains("Title A — Section"));
        Sequence(EditorialTopicDisplay.Suggestions(source.Graph, packet), request.OracleLabels);
        Equal("first synthetic question", request.History.Single().Query);
        var wire = EditorialJsonProtocol.CreateRequest(EditorialStage.NullReading, request, new EditorialPolicy());
        True(wire.Instructions.Contains("currently-available echoes"));
        True(!wire.InputJson.Contains("question_type") && !wire.InputJson.Contains("evidence_state") &&
             !wire.InputJson.Contains("Synthetic source body") && !wire.InputJson.Contains("ConnectedCore") &&
             !wire.InputJson.Contains("fixture-package"));
        True(!wire.ResponseSchemaJson.Contains("question_type") && !wire.ResponseSchemaJson.Contains("evidence_state"));
        foreach (var json in new[] { """{"text":"Answer.","citations":["e1"]}""",
                     """{"text":"Answer.","citations":[],"evidence_state":"weak"}""" })
        {
            try
            {
                EditorialJsonProtocol.ParseAnswer(EditorialStage.NullReading, json, request, new());
                throw new InvalidOperationException("Invalid null response accepted.");
            }
            catch (EditorialException error) { Equal(EditorialFailure.InvalidProposal, error.Failure); }
        }
        foreach (var error in new[] { EditorialFailure.Provider, EditorialFailure.Recovery })
        {
            var empty = Fixtures.Basic();
            empty.Find = (_, _) => [];
            var failing = new Generator { Compose = (_, _, _) => throw new EditorialException(error) };
            var result = await new EditorialRunner(empty, failing).RunAsync("failure");
            Equal(TurnStatus.Failed, result.Status);
            Equal(StageStatus.Failed, Outcome(result, EditorialStage.NullReading).Status);
            True(result.Responses.IsEmpty);
        }
        var invalidSource = Fixtures.Basic();
        invalidSource.Find = (_, _) => [];
        var invalid = new Generator { Compose = (_, _, _) => Task.FromResult(new AnswerProposal("Invalid citation.", ["e1"])) };
        var rejected = await new EditorialRunner(invalidSource, invalid).RunAsync("invalid");
        Equal("invalid_proposal", Outcome(rejected, EditorialStage.NullReading).Reason);
        True(rejected.Responses.IsEmpty);
        using var cts = new CancellationTokenSource();
        var cancel = new Generator { Compose = (_, _, _) =>
        {
            cts.Cancel();
            return Task.FromResult(new AnswerProposal("Late answer.", []));
        }};
        var cancelled = await new EditorialRunner(invalidSource, cancel).RunAsync("cancel", cts.Token);
        Equal(TurnStatus.Cancelled, cancelled.Status);
        True(cancelled.Responses.IsEmpty);
        var healthy = true;
        var provider = new WireProvider("fixture:model")
        {
            Generate = (_, _) =>
            {
                healthy = false;
                return Task.FromResult("""{"text":"Late answer.","citations":[]}""");
            }
        };
        var guarded = new EditorialGuardedGeneration(() => provider, () =>
        {
            if (!healthy) throw new InvalidOperationException("synthetic recovery");
        });
        var guardedRunner = new EditorialRunner(invalidSource, guarded);
        var recovery = await guardedRunner.RunAsync("guarded");
        True(guardedRunner.RecoveryRequired && recovery.Responses.IsEmpty);
        Equal("recovery_required", Outcome(recovery, EditorialStage.NullReading).Reason);
        var boundedSource = Fixtures.Basic();
        boundedSource.Find = (_, _) => [];
        var boundedGenerator = new Generator();
        var bounded = new EditorialRunner(boundedSource, boundedGenerator, new EditorialPolicy { MaxContext = 800 });
        for (var i = 0; i < 4; i++)
            Equal(TurnStatus.Completed, (await bounded.RunAsync(new string((char)('a' + i), 300))).Status);
        var boundedRequest = boundedGenerator.Calls.Last().Request;
        Equal(1, boundedRequest.History.Length);
        Equal(new string('c', 300), boundedRequest.History[0].Query);
    }

    internal static async Task Judgments()
    {
        foreach (var state in new[] { EditorialEvidenceState.Weak, EditorialEvidenceState.Partial, EditorialEvidenceState.Strong })
        {
            var generator = new Generator
            {
                Select = (_, _) => Task.FromResult(new SelectionProposal(["e1"], Judgment.Unknown, Judgment.Unknown) { QuestionType = EditorialQuestionType.Determinate }),
                Compose = (_, request, _) => Task.FromResult(new AnswerProposal("An original synthetic answer.",
                    [request.Evidence[0].Handle]) { EvidenceState = state })
            };
            var packet = await new EditorialRunner(Fixtures.Basic(), generator).RunAsync("evidence state");
            Equal(state, packet.EvidenceState);
            Equal(state != EditorialEvidenceState.Weak ? StageStatus.Succeeded : StageStatus.Skipped,
                Outcome(packet, EditorialStage.Apocrypha).Status);
        }
        foreach (var value in new[] { -1, 3, int.MaxValue })
        {
            foreach (var selection in new[]
            {
                new SelectionProposal(["e1"], (Judgment)value, Judgment.Unknown),
                new SelectionProposal(["e1"], Judgment.Unknown, (Judgment)value)
            })
                await BadSelection(selection, "augury_selection_shape");
            await BadAnswer(new("Synthetic answer.", ["e1"], (Judgment)value));
            await BadAnswer(new("Synthetic answer.", ["e1"], Judgment.Unknown, (Judgment)value));
        }
    }

    internal static async Task Selections()
    {
        foreach (var (selection, reason) in new (SelectionProposal?, string)[]
        {
            (null, "augury_selection_shape"), (new(default, Judgment.Unknown, Judgment.Unknown), "augury_selection_shape"),
            (new(["e1", "e1"], Judgment.Unknown, Judgment.Unknown), "augury_selection_scope"),
            (new(["e2"], Judgment.Unknown, Judgment.Unknown), "augury_selection_scope"),
            (new(["E1"], Judgment.Unknown, Judgment.Unknown), "augury_selection_scope"),
            (new([""], Judgment.Unknown, Judgment.Unknown), "augury_selection_scope"),
            (new([null!], Judgment.Unknown, Judgment.Unknown), "augury_selection_scope")
        })
            await BadSelection(selection, reason);
        var source = Fixtures.Basic();
        source.Find = (_, _) => [Fixtures.Key("A", 1), Fixtures.Key("B", 1)];
        var generator = new Generator
        {
            Select = (_, _) => Task.FromResult(new SelectionProposal(["e1", "e2"], Judgment.Unknown, Judgment.Unknown) { QuestionType = EditorialQuestionType.Determinate })
        };
        var packet = await new EditorialRunner(source, generator, new() { MaxSelected = 1 }).RunAsync("bounded");
        Equal("augury_selection_scope", Outcome(packet, EditorialStage.Augury).Reason);
        True(packet.Selected.IsEmpty);
    }

    internal static async Task Answers()
    {
        foreach (var answer in new AnswerProposal?[]
        {
            null, new("", []), new(" \t\n", []), new("Answer.", default),
            new("Answer.", ["e2"]), new("Answer.", ["e1", "e1"]),
            new("Answer.", [null!]), new("Answer.", ["E1"]),
            new("unsafe\u001b[31m", []), new("unsafe\u200b", []),
            new("unsafe\rreturn", []), new("unsafe\u2028line", []),
            new("unsafe\u2029paragraph", []), new("unsafe\ud800", []),
            new(new string('x', 1001), []),
            new("Copied: " + Fixtures.Body(Fixtures.Key("A", 1)), ["e1"])
        })
            await BadAnswer(answer);
        var generator = new Generator
        {
            Compose = (_, _, _) => Task.FromResult(new AnswerProposal("Valid \U0001F642\r\nline\tend", []) { EvidenceState = EditorialEvidenceState.Weak })
        };
        var packet = await new EditorialRunner(Fixtures.Basic(), generator).RunAsync("valid");
        Equal(StageStatus.Succeeded, Outcome(packet, EditorialStage.Scry).Status);
        Equal(2, packet.Responses.Length);
    }

    internal static Task Speculation()
    {
        var policy = new EditorialPolicy();
        foreach (var question in Enum.GetValues<EditorialQuestionType>())
        foreach (var state in Enum.GetValues<EditorialEvidenceState>())
        {
            var packet = new EditorialPacket(1, "fixture", "fixture-package", policy)
            {
                QuestionType = question, EvidenceState = state
            };
            var expected = state == EditorialEvidenceState.None ? (false, "no_direct_research")
                : question == EditorialQuestionType.Interpretive ? (true, "interpretive")
                : state == EditorialEvidenceState.Partial ? (true, "determinate_partial")
                : (false, "no_positive_speculation_signal");
            Equal(expected, policy.Speculation(packet, true));
            Equal(expected, policy.Speculation(packet, true));
            Equal((false, "no_direct_research"), policy.Speculation(packet, false));
        }
        return Task.CompletedTask;
    }

    internal static async Task MultipleTurns()
    {
        var source = Fixtures.Basic();
        source.Find = (query, _) => query == "first" ? [Fixtures.Key("A", 1)] : [Fixtures.Key("B", 1)];
        var generator = new Generator
        {
            Select = (_, _) => Task.FromResult(new SelectionProposal(["e1"], Judgment.True, Judgment.Unknown) { QuestionType = EditorialQuestionType.Interpretive })
        };
        var runner = new EditorialRunner(source, generator);
        var first = await runner.RunAsync("first");
        var frozen = JsonSerializer.Serialize(first);
        var second = await runner.RunAsync("second");
        foreach (var projection in second.Projections)
        {
            Equal(1, projection.Request.History.Length);
            Equal("first", projection.Request.History[0].Query);
            Sequence(first.Responses, projection.Request.History[0].Responses);
            var preceding = second.Responses.Where(r => r.Mode < projection.Stage).ToArray();
            Sequence(preceding, projection.Request.ResponsePrefix);
            Equal("second", projection.Request.Query);
            True(projection.Sources.All(s => s.Source.Package == source.PackageId));
            Sequence(projection.Sources.Select(s => s.Handle), projection.Request.Evidence.Select(e => e.Handle));
        }
        var speculation = second.Projections.Single(p => p.Stage == EditorialStage.Speculate);
        Sequence(new[] { Fixtures.Key("B", 1) }, speculation.Sources.Select(s => s.Source));
        True(!speculation.Sources.Any(s => s.Source.Article == "C"), "adjacent-only C must not enter speculation");
        Sequence(new[] { Fixtures.Key("A", 1), Fixtures.Key("B", 1) }, runner.Research.DirectSections);
        var a = runner.Research.Nodes.Single(n => n.Source == Fixtures.Key("A", 1));
        Sequence(new[] { new ResearchContribution(1, "direct"), new ResearchContribution(2, "adjacent") }, a.Contributions);
        var edge = runner.Research.Edges.Single(e => e.Identity == "AB");
        Sequence(new[] { new ResearchContribution(1, "adjacent"), new ResearchContribution(2, "adjacent") }, edge.Contributions);
        Equal(frozen, JsonSerializer.Serialize(first));
        Equal(2, runner.Chat.Length);
        Sequence(second.Responses, runner.Chat[1].Responses);
        // The model-facing contract has no local keys, graph, eligibility or record metadata.
        Sequence(new[] { "Query", "History", "ResponsePrefix", "Evidence", "NullReason", "ResearchTitles", "OracleLabels" },
            typeof(EditorialRequest).GetProperties().Select(p => p.Name));
        Sequence(new[] { "Handle", "Title", "Heading", "Text", "Aliases" },
            typeof(OfferedEvidence).GetProperties().Select(p => p.Name));
    }

    internal static async Task CitedResearch()
    {
        var source = Fixtures.Basic();
        source.Find = (_, _) => [Fixtures.Key("A", 1), Fixtures.Key("B", 1)];
        var generator = new Generator
        {
            Select = (_, _) => Task.FromResult(new SelectionProposal(["e1", "e2"], Judgment.Unknown, Judgment.Unknown)
                { QuestionType = EditorialQuestionType.Interpretive }),
            Compose = (stage, request, _) =>
            {
                var target = stage switch { EditorialStage.Scry => "Title A", EditorialStage.Apocrypha => "Title C", _ => "Title B" };
                var handle = request.Evidence.Single(e => e.Title == target).Handle;
                return Task.FromResult(new AnswerProposal("Synthetic cited response.", [handle])
                    { EvidenceState = stage == EditorialStage.Scry ? EditorialEvidenceState.Strong : EditorialEvidenceState.None });
            }
        };
        var runner = new EditorialRunner(source, generator);
        var packet = await runner.RunAsync("cited research");
        Equal(TurnStatus.Completed, packet.Status);
        Sequence(new[] { Fixtures.Key("A", 1), Fixtures.Key("B", 1), Fixtures.Key("C", 1) }, runner.Research.DirectSections);

        generator.Compose = (stage, _, _) => Task.FromResult(new AnswerProposal("No citations.", [])
            { EvidenceState = stage == EditorialStage.Scry ? EditorialEvidenceState.Strong : EditorialEvidenceState.None });
        var uncited = new EditorialRunner(source, generator);
        var empty = await uncited.RunAsync("uncited selection");
        Equal(TurnStatus.Completed, empty.Status);
        Equal(StageStatus.Succeeded, Outcome(empty, EditorialStage.Speculate).Status);
        True(uncited.Research.Graph.Nodes.IsEmpty);
        Equal("no_research_graph", Outcome(empty, EditorialStage.Oracle).Reason);

        generator.Compose = (stage, request, _) => Task.FromResult(new AnswerProposal("Only one citation.",
            stage == EditorialStage.Scry ? [request.Evidence[0].Handle] : [])
            { EvidenceState = stage == EditorialStage.Scry ? EditorialEvidenceState.Strong : EditorialEvidenceState.None });
        var selective = new EditorialRunner(source, generator);
        await selective.RunAsync("selected but uncited");
        Sequence(new[] { Fixtures.Key("A", 1) }, selective.Research.DirectSections);
        source.Find = (_, _) => [];
        generator.Select = (request, _) => Task.FromResult(new SelectionProposal(
            request.Evidence.Take(2).Select(e => e.Handle).ToImmutableArray(), Judgment.Unknown, Judgment.Unknown)
            { QuestionType = EditorialQuestionType.Interpretive });
        await selective.RunAsync("prior candidates");
        var prior = generator.Calls.Last(c => c.Stage == EditorialStage.Augury).Request;
        Sequence(new[] { "Title A" }, prior.Evidence.Select(e => e.Title));
        generator.Select = (_, _) => Task.FromResult(new SelectionProposal([], Judgment.Unknown, Judgment.Unknown));
        await selective.RunAsync("empty follow up");
        var nullRequest = generator.Calls.Last(c => c.Stage == EditorialStage.NullReading).Request;
        True(nullRequest.ResearchTitles.Any(t => t.Contains("Title A", StringComparison.Ordinal)));
        True(nullRequest.ResearchTitles.All(t => !t.Contains("Title B", StringComparison.Ordinal)));

        source.Find = (_, _) => [Fixtures.Key("A", 1), Fixtures.Key("B", 1)];
        generator.Select = (request, _) => Task.FromResult(new SelectionProposal(
            request.Evidence.Take(2).Select(e => e.Handle).ToImmutableArray(), Judgment.Unknown, Judgment.Unknown)
            { QuestionType = EditorialQuestionType.Interpretive });
        generator.Compose = (stage, request, _) => stage == EditorialStage.Scry
            ? Task.FromResult(Generator.Answer(request))
            : Task.FromResult(new AnswerProposal("Invalid draft.", ["invalid"]));
        var partial = new EditorialRunner(source, generator);
        var failed = await partial.RunAsync("later failure");
        Equal(TurnStatus.Partial, failed.Status);
        Sequence(new[] { Fixtures.Key("A", 1) }, partial.Research.DirectSections);
    }

    internal static async Task Window()
    {
        var source = Fixtures.Create(Enumerable.Range(1, 12).Select(i => ($"N{i:00}", ApocryphaPermission.Denied)));
        source.Find = (query, _) => [Fixtures.Key(query, 1)];
        var generator = new Generator();
        var runner = new EditorialRunner(source, generator);
        for (var i = 1; i <= 12; i++) await runner.RunAsync($"N{i:00}");
        Equal(12, runner.Packets.Length);
        Sequence(Enumerable.Range(3, 10), runner.Recent.Select(p => p.Turn));
        Sequence(Enumerable.Range(3, 10), runner.Chat.Select(p => p.Turn));
        var final = runner.Packets[^1];
        Sequence(Enumerable.Range(3, 9), final.Projections[0].Request.History.Select(h => h.Turn));
        Sequence(Enumerable.Range(3, 10).Select(i => Fixtures.Key($"N{i:00}", 1)), runner.Research.DirectSections);
        True(runner.Research.Nodes.All(n => n.Contributions.All(c => c.Turn >= 3)));
        var one = new EditorialRunner(source, new Generator(), new() { RecentPackets = 1 });
        await one.RunAsync("N01");
        var packet = await one.RunAsync("N02");
        True(packet.Projections.All(p => p.Request.History.IsEmpty));
        Sequence(new[] { Fixtures.Key("N02", 1) }, one.Research.DirectSections);
    }

    internal static async Task Snapshots()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<SelectionProposal>(TaskCreationOptions.RunContinuationsAsynchronously);
        var generator = new Generator
        {
            Select = (_, _) => { entered.SetResult(); return release.Task; }
        };
        var runner = new EditorialRunner(Fixtures.Basic(), generator);
        var pending = runner.RunAsync("snapshot");
        await entered.Task;
        var running = runner.Packets;
        var recent = runner.Recent;
        var chat = runner.Chat;
        var research = runner.Research;
        var before = JsonSerializer.Serialize(running);
        Equal(TurnStatus.Running, running[0].Status);
        Equal(StageStatus.Running, Outcome(running[0], EditorialStage.Augury).Status);
        release.SetResult(new(["e1"], Judgment.Unknown, Judgment.Unknown) { QuestionType = EditorialQuestionType.Interpretive });
        var terminal = await pending;
        Equal(before, JsonSerializer.Serialize(running));
        Equal(TurnStatus.Running, recent[0].Status);
        True(chat[0].Responses.IsEmpty && research.Graph.Nodes.IsEmpty);
        Equal(TurnStatus.Completed, terminal.Status);
        True(!ReferenceEquals(running[0], terminal));
        var saved = JsonSerializer.Serialize(terminal);
        generator.Select = (_, _) => Task.FromResult(new SelectionProposal([], Judgment.Unknown, Judgment.Unknown));
        await runner.RunAsync("later");
        Equal(saved, JsonSerializer.Serialize(terminal));
    }

    internal static async Task Apocrypha()
    {
        var source = Fixtures.Create(new[]
        {
            ("A", ApocryphaPermission.Allowed), ("B", ApocryphaPermission.Allowed),
            ("C", ApocryphaPermission.Allowed), ("D", ApocryphaPermission.Denied),
            ("M", ApocryphaPermission.Missing), ("I", ApocryphaPermission.Invalid)
        }, ("AB", "A", "B", null), ("AC-tainted", "A", "C", "D"),
            ("AD", "A", "D", null), ("AM", "A", "M", null), ("AI", "A", "I", null));
        var runner = new EditorialRunner(source, new Generator());
        var packet = await runner.RunAsync("permissions");
        var projection = packet.Projections.Single(p => p.Stage == EditorialStage.Apocrypha);
        Sequence(new[] { "A", "B" }, projection.Sources.Select(p => p.Source.Article));
        var filtered = source.Graph.Filter(n => n.Apocrypha == ApocryphaPermission.Allowed);
        True(filtered.Edges.Any(e => e.Identity == "AB"));
        True(!filtered.Edges.Any(e => e.Identity is "AC-tainted" or "AD" or "AM" or "AI"));
        True(!filtered.Nodes.Any(n => n.Key.Article is "D" or "M" or "I"));
        True(packet.Adjacent.Nodes.Any(n => n.Key.Article == "D"), "local research retains denied evidence");
        foreach (var permission in new[] { ApocryphaPermission.Missing, ApocryphaPermission.Denied, ApocryphaPermission.Invalid })
        {
            source = Fixtures.Create(new[] { ("A", permission), ("B", ApocryphaPermission.Allowed) },
                ("AB", "A", "B", null));
            packet = await new EditorialRunner(source, new Generator()).RunAsync("denied core");
            Equal("eligible_connectivity_below_threshold", Outcome(packet, EditorialStage.Apocrypha).Reason);
        }
        source = Fixtures.Basic();
        source.Graph = source.Graph with
        {
            Nodes = source.Graph.Nodes.Select(n => n.Key == Fixtures.Key("A", 1)
                ? n with { Apocrypha = ApocryphaPermission.Denied } : n).ToImmutableArray()
        };
        Throws<EditorialException>(() => new EditorialRunner(source, new Generator()));
    }

    internal static async Task ApocryphaGates()
    {
        foreach (var state in new[] { EditorialEvidenceState.Weak })
        {
            var generator = new Generator
            {
                Compose = (_, _, _) => Task.FromResult(new AnswerProposal("Synthetic answer.", ["e1"]) { EvidenceState = state })
            };
            var packet = await new EditorialRunner(Fixtures.Basic(), generator).RunAsync("gate");
            Equal("requires_partial_or_strong_scry", Outcome(packet, EditorialStage.Apocrypha).Reason);
            True(!generator.Calls.Any(c => c.Stage == EditorialStage.Apocrypha));
        }
        var limited = await new EditorialRunner(Fixtures.Basic(), new Generator(), new() { MaxItems = 1 }).RunAsync("fit");
        Equal("eligible_bodies_do_not_fit", Outcome(limited, EditorialStage.Apocrypha).Reason);
        var projection = limited.Projections.Single(p => p.Stage == EditorialStage.Apocrypha);
        True(projection.Omitted.Contains(Fixtures.Key("B", 1)));
        var threshold = await new EditorialRunner(Fixtures.Basic(), new Generator(),
            new() { MinAdjacentArticles = 3 }).RunAsync("threshold");
        Equal("eligible_connectivity_below_threshold", Outcome(threshold, EditorialStage.Apocrypha).Reason);
    }

    internal static async Task Budgets()
    {
        var source = Fixtures.Basic();
        source.Find = (_, _) => [Fixtures.Key("A", 1), Fixtures.Key("B", 1), Fixtures.Key("C", 1)];
        var packet = await new EditorialRunner(source, new Generator(),
            new() { MaxItems = 1, MaxBody = 12 }).RunAsync("body");
        var projection = packet.Projections[0];
        Equal(3, projection.Sources.Length);
        Equal(12, projection.Sources[0].Text.Length);
        True(projection.Sources[0].Truncated);
        True(projection.Sources.Skip(1).All(s => s.Text == ""));
        True(source.Resolutions.All(r => r.Bound <= 12));

        source = Fixtures.Basic();
        source.Find = (_, _) => [Fixtures.Key("A", 1), Fixtures.Key("B", 1)];
        packet = await new EditorialRunner(source, new Generator(), new() { MaxContext = 35 }).RunAsync("q");
        projection = packet.Projections[0];
        Equal(1, projection.Sources.Length);
        True(projection.Sources[0].Truncated);
        Sequence(new[] { Fixtures.Key("B", 1) }, projection.Omitted);
        Equal(35, 1 + projection.Request.Evidence.Sum(e => e.Handle.Length + e.Title.Length + e.Heading.Length + e.Text.Length));

        source = Fixtures.Basic();
        var generator = new Generator();
        packet = await new EditorialRunner(source, generator, new() { MaxContext = 1 }).RunAsync("q");
        Equal("context_budget", Outcome(packet, EditorialStage.Augury).Reason);
        Equal(0, source.Resolutions.Count);
        Equal(0, generator.Calls.Count);
        packet = await new EditorialRunner(Fixtures.Basic(), new Generator(),
            new() { MaxContext = 1 }).RunAsync("long");
        Equal("context_budget", Outcome(packet, EditorialStage.Augury).Reason);

        var runner = new EditorialRunner(Fixtures.Basic(), new Generator(), new() { MaxContext = 60 });
        var first = await runner.RunAsync("q");
        Equal(1, first.Responses.Length);
        Equal("context_budget", Outcome(first, EditorialStage.Apocrypha).Reason);
        var second = await runner.RunAsync("q");
        Equal("context_budget", Outcome(second, EditorialStage.Augury).Reason);
    }

    internal static async Task Failures()
    {
        foreach (var (failure, reason) in new[]
        {
            (EditorialFailure.Provider, "provider_failure"), (EditorialFailure.Safety, "safety_failure"),
            (EditorialFailure.Recovery, "recovery_required"), (EditorialFailure.Adapter, "adapter_failure"),
            (EditorialFailure.MissingSource, "unresolved_source"), (EditorialFailure.ContextBudget, "context_budget")
        })
        {
            var generator = new Generator
            {
                Select = (_, _) => Task.FromResult(new SelectionProposal(["e1"], Judgment.True, Judgment.True) { QuestionType = EditorialQuestionType.Interpretive }),
                Compose = (stage, request, _) => stage == EditorialStage.Apocrypha
                    ? Task.FromException<AnswerProposal>(new EditorialException(failure))
                    : Task.FromResult(Generator.Answer(request))
            };
            var runner = new EditorialRunner(Fixtures.Basic(), generator);
            var packet = await runner.RunAsync("failure");
            Equal(TurnStatus.Partial, packet.Status);
            Equal(reason, Outcome(packet, EditorialStage.Apocrypha).Reason);
            Equal(1, packet.Responses.Length);
            Equal(EditorialStage.Scry, packet.Responses[0].Mode);
            Equal(3, generator.Calls.Count);
            Equal(StageStatus.Skipped, Outcome(packet, EditorialStage.Speculate).Status);
            Equal(StageStatus.Succeeded, Outcome(packet, EditorialStage.Oracle).Status);
            Equal(failure == EditorialFailure.Recovery, runner.RecoveryRequired);
            var count = generator.Calls.Count;
            generator.Compose = (_, request, _) => Task.FromResult(Generator.Answer(request));
            var next = await runner.RunAsync("next");
            if (failure == EditorialFailure.Recovery)
            {
                Equal(count, generator.Calls.Count);
                Equal(TurnStatus.Failed, next.Status);
                Equal("recovery_required", Outcome(next, EditorialStage.Augury).Reason);
                Equal(StageStatus.Succeeded, Outcome(next, EditorialStage.Dowsing).Status);
            }
            else
            {
                Equal(TurnStatus.Completed, next.Status);
                True(generator.Calls.Count > count);
            }
            Equal(1, packet.Responses.Length);
        }
        foreach (var error in new Exception[] { new Exception("secret-provider-text"), new OperationCanceledException("secret-provider-text") })
        {
            var generator = new Generator { Select = (_, _) => Task.FromException<SelectionProposal>(error) };
            var packet = await new EditorialRunner(Fixtures.Basic(), generator).RunAsync("adapter");
            Equal(TurnStatus.Failed, packet.Status);
            Equal("adapter_failure", Outcome(packet, EditorialStage.Augury).Reason);
            Equal(1, generator.Calls.Count);
            True(!JsonSerializer.Serialize(packet).Contains("secret-provider-text", StringComparison.Ordinal));
        }
    }

    internal static async Task Cancellation()
    {
        using var cancellation = new CancellationTokenSource();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<AnswerProposal>(TaskCreationOptions.RunContinuationsAsynchronously);
        var generator = new Generator
        {
            Compose = (stage, request, _) =>
            {
                if (stage != EditorialStage.Apocrypha) return Task.FromResult(Generator.Answer(request));
                entered.SetResult();
                return release.Task;
            }
        };
        var runner = new EditorialRunner(Fixtures.Basic(), generator);
        var task = runner.RunAsync("cancel late", cancellation.Token);
        await entered.Task;
        var before = runner.Packets[0];
        cancellation.Cancel();
        release.SetResult(new("Late result must be discarded.", ["e1"]));
        var packet = await task;
        Equal(TurnStatus.Cancelled, packet.Status);
        Sequence(before.Responses, packet.Responses);
        Equal(1, packet.Responses.Length);
        True(packet.Stages.Where(s => s.Stage >= EditorialStage.Apocrypha).All(s => s.Status == StageStatus.Cancelled));
        True(!JsonSerializer.Serialize(packet).Contains("Late result", StringComparison.Ordinal));
        generator.Compose = (_, request, _) => Task.FromResult(Generator.Answer(request));
        Equal(TurnStatus.Completed, (await runner.RunAsync("after cancellation")).Status);
    }

    internal static async Task SelectionCancellation()
    {
        using var cancellation = new CancellationTokenSource();
        var generator = new Generator
        {
            Select = (_, _) =>
            {
                cancellation.Cancel();
                return Task.FromResult(new SelectionProposal(["e1"], Judgment.True, Judgment.True) { QuestionType = EditorialQuestionType.Interpretive });
            }
        };
        var packet = await new EditorialRunner(Fixtures.Basic(), generator).RunAsync("late selection", cancellation.Token);
        Equal(TurnStatus.Cancelled, packet.Status);
        True(packet.Selected.IsEmpty && packet.Responses.IsEmpty && packet.Direct.Nodes.IsEmpty);
        Equal(1, generator.Calls.Count);
        var source = Fixtures.Basic();
        source.Find = (_, _) => throw new Exception("Search must not run.");
        generator = new();
        packet = await new EditorialRunner(source, generator).RunAsync("pre cancelled", cancellation.Token);
        True(packet.Stages.All(s => s.Status == StageStatus.Cancelled));
        Equal(0, generator.Calls.Count);
    }

    internal static async Task Busy()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<SelectionProposal>(TaskCreationOptions.RunContinuationsAsynchronously);
        EditorialRunner? runner = null;
        var generator = new Generator
        {
            Select = async (_, _) =>
            {
                await ThrowsAsync<InvalidOperationException>(() => runner!.RunAsync("reentrant"));
                entered.SetResult();
                return await release.Task;
            }
        };
        runner = new(Fixtures.Basic(), generator);
        var first = runner.RunAsync("first");
        await entered.Task;
        await ThrowsAsync<InvalidOperationException>(() => runner.RunAsync("concurrent"));
        Equal(1, runner.Packets.Length);
        release.SetResult(new(["e1"], Judgment.Unknown, Judgment.Unknown) { QuestionType = EditorialQuestionType.Interpretive });
        Equal(TurnStatus.Completed, (await first).Status);
        generator.Select = (_, _) => Task.FromResult(new SelectionProposal([], Judgment.Unknown, Judgment.Unknown));
        Equal(2, (await runner.RunAsync("released")).Turn);
    }

    // EDITORIAL-SYNTHETIC / editorial-turn-experiment: cancellation stops remaining
    // work, validated selection remains research, and recovery latches across turns.
    internal static async Task ResolutionCancellation()
    {
        using var cancellation = new CancellationTokenSource();
        var source = Fixtures.Basic();
        source.Find = (_, _) => [Fixtures.Key("A", 1), Fixtures.Key("B", 1)];
        source.ReadBody = (key, _) =>
        {
            cancellation.Cancel();
            return new(Fixtures.Body(key), false);
        };
        var generator = new Generator();
        var packet = await new EditorialRunner(source, generator).RunAsync("cancel resolution", cancellation.Token);
        Equal(TurnStatus.Cancelled, packet.Status);
        Equal(1, source.Resolutions.Count);
        Equal(0, generator.Calls.Count);
        True(packet.Projections.IsEmpty && packet.Selected.IsEmpty && packet.Responses.IsEmpty);
        True(packet.Stages.Where(s => s.Stage >= EditorialStage.Augury).All(s => s.Status == StageStatus.Cancelled));
    }

    internal static async Task FailedResearch()
    {
        var source = Fixtures.Basic();
        var generator = new Generator
        {
            Compose = (_, _, _) => Task.FromResult(new AnswerProposal("Rejected synthetic draft.", ["unknown"]))
        };
        var runner = new EditorialRunner(source, generator);
        var first = await runner.RunAsync("failed factual");
        Equal("invalid_proposal", Outcome(first, EditorialStage.Scry).Reason);
        True(runner.Research.DirectSections.IsEmpty);
        True(runner.Chat.Single().Responses.IsEmpty);
        source.Find = (_, _) => [Fixtures.Key("B", 1)];
        generator.Select = (_, _) => Task.FromResult(new SelectionProposal(["e1"], Judgment.True, Judgment.Unknown) { QuestionType = EditorialQuestionType.Interpretive });
        generator.Compose = (_, request, _) => Task.FromResult(Generator.Answer(request));
        var second = await runner.RunAsync("follow up");
        Equal(TurnStatus.Completed, second.Status);
        var projection = second.Projections.Single(p => p.Stage == EditorialStage.Speculate);
        Sequence(new[] { Fixtures.Key("B", 1) }, projection.Sources.Select(s => s.Source));
        True(projection.Request.History.Single().Responses.IsEmpty);
        True(!JsonSerializer.Serialize(second).Contains("Rejected synthetic draft.", StringComparison.Ordinal));
    }

    internal static async Task RecoveryCancellation()
    {
        using var cancellation = new CancellationTokenSource();
        var generator = new Generator
        {
            Compose = (stage, request, _) =>
            {
                if (stage != EditorialStage.Apocrypha) return Task.FromResult(Generator.Answer(request));
                cancellation.Cancel();
                throw new EditorialException(EditorialFailure.Recovery);
            }
        };
        var runner = new EditorialRunner(Fixtures.Basic(), generator);
        var packet = await runner.RunAsync("ambiguous cancelled operation", cancellation.Token);
        Equal(TurnStatus.Partial, packet.Status);
        Equal("recovery_required", Outcome(packet, EditorialStage.Apocrypha).Reason);
        Equal(1, packet.Responses.Length);
        True(runner.RecoveryRequired);
        var count = generator.Calls.Count;
        Equal(TurnStatus.Failed, (await runner.RunAsync("later")).Status);
        Equal(count, generator.Calls.Count);
    }

    internal static Task Oracle()
    {
        var names = new[] { "A", "B", "C", "D", "E", "F", "G", "H", "I" };
        var links = new[]
        {
            ("AC", "A", "C", (string?)null), ("AD", "A", "D", (string?)null),
            ("AE", "A", "E", (string?)null), ("AF", "A", "F", (string?)null),
            ("AG", "A", "G", (string?)null), ("AH", "A", "H", (string?)null),
            ("BC", "B", "C", (string?)null), ("BI", "B", "I", (string?)null),
            ("AC-duplicate-relation", "C", "A", (string?)null), ("AA-self", "A", "A", (string?)null)
        };
        var source = Fixtures.Create(names.Select(n => (n, ApocryphaPermission.Allowed)), links);
        var research = new EditorialResearch(source.Graph,
            new[] { "A", "B" }.Select(n => new NodeProvenance(Fixtures.Key(n, 1),
                [new ResearchContribution(1, "direct")])).ToImmutableArray(),
            [], [Fixtures.Key("A", 1), Fixtures.Key("B", 1)]);
        var policy = new EditorialPolicy();
        var suggestions = policy.RankOracle(source.Graph, research);
        Sequence(new[] { "C", "I", "D", "E", "F" }, suggestions.Select(s => s.Article.Article));
        Sequence(new[] { 2, 1, 1, 1, 1 }, suggestions.Select(s => s.ConnectedCore));
        Sequence(new[] { "2/3", "1/2", "1/6", "1/6", "1/6" }, suggestions.Select(s => s.InverseDegree));
        var reversed = new SourceGraph(source.Graph.Nodes.Reverse().ToImmutableArray(), source.Graph.Edges.Reverse().ToImmutableArray());
        Sequence(suggestions, policy.RankOracle(reversed, research with { Graph = reversed }));
        Equal(2, (policy with { OracleLimit = 2 }).RankOracle(source.Graph, research).Length);
        True(policy.RankOracle(source.Graph, research with { DirectSections = [] }).IsEmpty);
        return Task.CompletedTask;
    }

    internal static async Task OracleRecency()
    {
        var names = new[] { "A", "B", "C", "D", "New", "Shared", "Old", "Other" };
        var links = new[]
        {
            ("a-old", "A", "Old", (string?)null), ("b-old", "B", "Old", (string?)null),
            ("a-shared", "A", "Shared", (string?)null), ("c-shared", "C", "Shared", (string?)null),
            ("c-new", "C", "New", (string?)null), ("d-new", "D", "New", (string?)null),
            ("c-other", "C", "Other", (string?)null)
        };
        var source = Fixtures.Create(names.Select(n => (n, ApocryphaPermission.Allowed)), links);
        source.Find = (query, _) => query switch
        {
            "old" => [Fixtures.Key("A", 1), Fixtures.Key("B", 1)],
            "new" => [Fixtures.Key("C", 1), Fixtures.Key("D", 1)],
            _ => []
        };
        var generator = new Generator { Select = (request, _) => Task.FromResult(
            new SelectionProposal(request.Evidence.Where(e => e.Text.Length > 0).Select(e => e.Handle).ToImmutableArray(), Judgment.Unknown, Judgment.Unknown)
            { QuestionType = request.Evidence.Any(e => e.Text.Length > 0) ? EditorialQuestionType.Interpretive : null }),
            Compose = (stage, request, _) => Task.FromResult(new AnswerProposal("Synthetic answer.",
                stage == EditorialStage.Scry ? request.Evidence.Select(e => e.Handle).ToImmutableArray() : [])
                { EvidenceState = stage == EditorialStage.Scry ? EditorialEvidenceState.Strong : EditorialEvidenceState.None }) };
        var runner = new EditorialRunner(source, generator);
        await runner.RunAsync("old");
        var latest = await runner.RunAsync("new");
        Sequence(new[] { "New", "Other", "Shared", "Old" }, latest.Suggestions.Select(s => s.Article.Article));
        Sequence(new[] { 2, 1, 1, 2 }, latest.Suggestions.Select(s => s.ConnectedCore));
        var empty = await runner.RunAsync("empty");
        Sequence(latest.Suggestions, empty.Suggestions);
    }

    internal static async Task Sources()
    {
        foreach (var offers in new ImmutableArray<SourceKey>[]
        {
            default, [Fixtures.Key("A", 1), Fixtures.Key("A", 1)],
            [Fixtures.Key("A")], [Fixtures.Key("missing", 1)],
            [new("foreign-package", "A", 1)]
        })
        {
            var source = Fixtures.Basic();
            source.Find = (_, _) => offers;
            var generator = new Generator();
            var packet = await new EditorialRunner(source, generator).RunAsync("bad search");
            Equal("unresolved_source", Outcome(packet, EditorialStage.Dowsing).Reason);
            Equal(0, generator.Calls.Count);
        }
        var missingMembership = Fixtures.Basic();
        missingMembership.Graph = missingMembership.Graph with
        {
            Edges = missingMembership.Graph.Edges.Where(e => e.Identity != "member-A").ToImmutableArray()
        };
        Throws<EditorialException>(() => new EditorialRunner(missingMembership, new Generator()));
        foreach (var body in new[] { "", "\u001bunsafe" })
        {
            var source = Fixtures.Basic();
            source.ReadBody = (_, _) => new(body, false);
            var generator = new Generator();
            var packet = await new EditorialRunner(source, generator).RunAsync("bad body");
            Equal("unresolved_source", Outcome(packet, EditorialStage.Augury).Reason);
            Equal(0, generator.Calls.Count);
        }
    }

    internal static async Task Inputs()
    {
        foreach (var policy in new[]
        {
            new EditorialPolicy { RecentPackets = 0 }, new() { OracleLimit = 6 }, new() { MaxBody = 0 },
            new() { MaxSelected = 21 }, new() { Version = "" }, new() { MaxContext = -1 }
        })
            Throws<ArgumentException>(() => new EditorialRunner(Fixtures.Basic(), new Generator(), policy));
        var runner = new EditorialRunner(Fixtures.Basic(), new Generator());
        foreach (var query in new[] { "", "  ", "\u001b", "\ud800", new string('q', 501) })
            await ThrowsAsync<ArgumentException>(() => runner.RunAsync(query));
        True(runner.Packets.IsEmpty);
    }

    internal static async Task ContextTransfer()
    {
        var generation = new SwitchableGeneration("openrouter:fixture-a");
        var runner = new EditorialRunner(Fixtures.Basic(), generation);
        var first = await runner.RunAsync("first provider question");
        Equal("openrouter:fixture-a", first.ProviderSelection);
        generation.SelectionIdentity = "chatgpt:fixture-b";
        var callsBeforeRefusal = generation.Calls;
        try { await runner.RunAsync("second provider question"); throw new InvalidOperationException("Expected transfer confirmation."); }
        catch (EditorialException e) { Equal(EditorialFailure.ContextTransferRequired, e.Failure); }
        Equal(1, runner.Packets.Length); // refusal is before packet or provider work
        Equal(callsBeforeRefusal, generation.Calls);

        var second = await runner.RunAsync("second provider question", confirmContextTransfer: true);
        Equal("chatgpt:fixture-b", second.ProviderSelection);
        True(second.ContextTransferConfirmed);
        Sequence(["openrouter:fixture-a"], second.ContextTransferFrom);
        True(generation.HistoryRequests.Last().Any(h => h.Query == "first provider question"));

        generation.SelectionIdentity = "chatgpt:fixture-c";
        try { await runner.RunAsync("third provider question"); throw new InvalidOperationException("Expected transfer confirmation."); }
        catch (EditorialException e) { Equal(EditorialFailure.ContextTransferRequired, e.Failure); }
        var third = await runner.RunAsync("third provider question", confirmContextTransfer: true);
        Sequence(["openrouter:fixture-a", "chatgpt:fixture-b"], third.ContextTransferFrom);

        generation.SelectionIdentity = "chatgpt:fixture-c";
        try { await runner.RunAsync("unnecessary confirmation", confirmContextTransfer: true); throw new InvalidOperationException("Expected invalid confirmation."); }
        catch (EditorialException e) { Equal(EditorialFailure.InvalidProposal, e.Failure); }

        var changesMidCall = new SwitchableGeneration("openrouter:fixture-a");
        var changingRunner = new EditorialRunner(Fixtures.Basic(), changesMidCall);
        changesMidCall.BeforeSelection = () => changesMidCall.SelectionIdentity = "chatgpt:changed-mid-turn";
        var interrupted = await changingRunner.RunAsync("provider changed while working");
        Equal(TurnStatus.Failed, interrupted.Status);
        Equal("provider_failure", Outcome(interrupted, EditorialStage.Augury).Reason);
        True(interrupted.Selected.IsEmpty && interrupted.Responses.IsEmpty);
    }

    internal static Task CliOpeningLimit()
    {
        var output = new StringWriter();
        var command = new CliEditorialTurnCommand(Fixtures.Basic, () => null, () => { },
            new StringReader(""), output);
        Throws<ArgumentException>(() => command.Initialize(new string('x', EditorialRunner.MaxStaticOpening + 1)));
        Equal("", output.ToString());
        return Task.CompletedTask;
    }

    internal static Task CliOpening()
    {
        var calls = 0;
        var selections = 0;
        var health = 0;
        var provider = new WireProvider("openrouter:fixture-a")
        {
            Generate = (wire, _) => { calls++; return Task.FromResult(wire.InputJson.Contains("\"task\":\"augury\"") ?
                """{"handles":[],"question_type":null}""" : """{"text":"No echo answered.","citations":[]}"""); }
        };
        var output = new StringWriter();
        var command = new CliEditorialTurnCommand(Fixtures.Basic, () => { selections++; return provider; },
            () => health++, new StringReader("y\n"), output);
        var opening = $"Awaiting query{Environment.NewLine}What would you like to know?";
        command.Initialize(opening);
        True(output.ToString().Contains("Editorial turn 0: static opening"));
        True(output.ToString().Contains(opening));
        True(!output.ToString().Contains("static_opening"));
        Equal(0, selections);
        Equal(0, health);
        Equal(0, calls);
        command.Execute("first question");
        Equal(2, calls);
        True(output.ToString().Contains("Editorial turn 1:"));
        True(output.ToString().Contains("Allow editorial turns to this provider/model"));
        True(!output.ToString().Contains("Transfer that context?"));
        return Task.CompletedTask;
    }

    internal static Task CliNullReading()
    {
        var provider = new WireProvider("fixture:model");
        var source = Fixtures.Basic();
        source.Find = (_, _) => [];
        var output = new StringWriter();
        var command = new CliEditorialTurnCommand(() => source, () => provider, () => { }, new StringReader("y\n"), output);
        command.Execute("no evidence");
        True(output.ToString().Contains("Augury: Skipped (no_offers)") &&
            output.ToString().Contains("[Null Reading]") && !output.ToString().Contains("[Scry]"));

        output = new StringWriter();
        command = new CliEditorialTurnCommand(Fixtures.Basic, () => provider, () => { }, new StringReader("y\n"), output);
        command.Execute("none selected");
        True(output.ToString().Contains("Augury: Succeeded (empty_selection)") &&
            output.ToString().Contains("[Null Reading]") && !output.ToString().Contains("[Scry]"));

        provider.Generate = (_, _) => throw new EditorialException(EditorialFailure.Provider);
        output = new StringWriter();
        command = new CliEditorialTurnCommand(Fixtures.Basic, () => provider, () => { }, new StringReader("y\n"), output);
        command.Execute("failure");
        True(output.ToString().Contains("Augury: Failed (provider_failure)") &&
            output.ToString().Contains("Scry: Skipped (upstream_failure)") && !output.ToString().Contains("[Null Reading]"));

        provider.Generate = (wire, _) => Task.FromResult(wire.InputJson.Contains("\"task\":\"augury\"")
            ? """{"handles":["e1"],"question_type":"determinate"}"""
            : """{"text":"Synthetic answer.","citations":["e1"],"evidence_state":"weak"}""");
        output = new StringWriter();
        command = new CliEditorialTurnCommand(Fixtures.Basic, () => provider, () => { }, new StringReader("y\n"), output);
        command.Execute("generated");
        True(output.ToString().Contains("[Scry]") && !output.ToString().Contains("[Null Reading]"));
        return Task.CompletedTask;
    }

    internal static Task CliConsent()
    {
        var selected = new WireProvider("openrouter:fixture-a");
        var calls = 0;
        var sourceCreates = 0;
        selected.Generate = (wire, _) => { calls++; return Task.FromResult(wire.InputJson.Contains("\"task\":\"augury\"") ?
            """{"handles":[],"question_type":null}""" : """{"text":"No echo answered.","citations":[]}"""); };
        var commandOutput = new StringWriter();
        var command = new CliEditorialTurnCommand(() => { sourceCreates++; return Fixtures.Basic(); }, () => selected, () => { },
            new StringReader("n\ny\ny\nn\ny\n"), commandOutput);
        command.Execute("synthetic question");
        Equal(0, calls);
        Equal(0, sourceCreates);
        command.Execute("synthetic question");
        Equal(2, calls);
        Equal(1, sourceCreates);
        True(commandOutput.ToString().Contains("bounded selected package excerpts"));
        command.Execute("another synthetic question");
        Equal(4, calls);

        selected = new WireProvider("chatgpt:fixture-b")
        {
            Generate = (wire, _) => { calls++; return Task.FromResult(wire.InputJson.Contains("\"task\":\"augury\"") ?
                """{"handles":[],"question_type":null}""" : """{"text":"No echo answered.","citations":[]}"""); }
        };
        command.Execute("next synthetic question");
        Equal(4, calls);
        command.Execute("next synthetic question");
        Equal(6, calls);
        True(commandOutput.ToString().Contains("Recent packet chat context will also be sent"));
        return Task.CompletedTask;
    }

    internal static Task CliDiagnostic()
    {
        var provider = new WireProvider("chatgpt:fixture-model")
        {
            Generate = (_, _) => Task.FromException<string>(
                new EditorialException(EditorialFailure.Provider, "chatgpt_http_400_invalid_request",
                    "req_fixture-123456"))
        };
        var output = new StringWriter();
        var command = new CliEditorialTurnCommand(Fixtures.Basic, () => provider, () => { },
            new StringReader("y\n"), output);
        command.Execute("synthetic failure question");
        True(output.ToString().Contains("Augury: Failed (chatgpt_http_400_invalid_request; request_id=req_fixture-123456)"));
        True(!output.ToString().Contains("SECRET"));

        var invalidProvider = new WireProvider("chatgpt:fixture-model")
        {
            Generate = (_, _) => Task.FromResult("""{"handles":[],"question_type":"SECRET"}""")
        };
        var invalidOutput = new StringWriter();
        var invalidCommand = new CliEditorialTurnCommand(Fixtures.Basic, () => invalidProvider, () => { },
            new StringReader("y\n"), invalidOutput);
        invalidCommand.Execute("synthetic invalid proposal");
        True(invalidOutput.ToString().Contains("Augury: Failed (augury_question_type)"));
        True(!invalidOutput.ToString().Contains("SECRET"));
        return Task.CompletedTask;
    }

    internal static async Task BoundTransfer()
    {
        var source = Fixtures.Basic();
        var searches = 0;
        source.Find = (_, _) => { searches++; return [Fixtures.Key("A", 1)]; };
        var generation = new SwitchableGeneration("provider:a");
        var runner = new EditorialRunner(source, generation);
        await runner.RunWithBoundTransferAsync("first", null);
        generation.SelectionIdentity = "provider:b";
        var searchCount = searches;
        var callCount = generation.Calls;
        foreach (var proposal in new[]
        {
            new EditorialContextTransfer(Guid.NewGuid(), ["provider:wrong"], "provider:b"),
            new EditorialContextTransfer(Guid.NewGuid(), ["provider:a"], "provider:wrong")
        })
        {
            try
            {
                await runner.RunWithBoundTransferAsync("follow-up", proposal);
                throw new InvalidOperationException("Expected identity mismatch.");
            }
            catch (EditorialException error) { Equal(EditorialFailure.ContextTransferRequired, error.Failure); }
            Equal(1, runner.Packets.Length);
            Equal(searchCount, searches);
            Equal(callCount, generation.Calls);
        }
        var approved = new EditorialContextTransfer(Guid.NewGuid(), ["provider:a"], "provider:b");
        var result = await runner.RunWithBoundTransferAsync("follow-up", approved);
        True(result.ContextTransferConfirmed);
        Sequence(["provider:a"], result.ContextTransferFrom);
        try
        {
            await runner.RunWithBoundTransferAsync("replay", approved);
            throw new InvalidOperationException("Expected stale confirmation.");
        }
        catch (EditorialException error) { Equal(EditorialFailure.ContextTransferRequired, error.Failure); }
    }

    internal static Task TopicLabels()
    {
        var source = Fixtures.Basic();
        var projection = new EditorialProjection(EditorialStage.Scry,
            new EditorialRequest("question", [], [], []),
            [new ProjectedSource("e1", Fixtures.Key("A", 1), "fixture", false)], []);
        var otherProjection = new EditorialProjection(EditorialStage.Speculate,
            new EditorialRequest("question", [], [], []),
            [new ProjectedSource("e1", Fixtures.Key("B", 1), "fixture", false)], []);
        var packet = new EditorialPacket(1, "question", source.PackageId, new EditorialPolicy())
        {
            Projections = [projection, otherProjection],
            Suggestions = [new OracleSuggestion(Fixtures.Key("B"), 1, "1")]
        };
        var scry = EditorialTopicDisplay.Citations(source.Graph, packet,
            new EditorialResponse(EditorialStage.Scry, "answer", ["e1"]));
        var speculate = EditorialTopicDisplay.Citations(source.Graph, packet,
            new EditorialResponse(EditorialStage.Speculate, "answer", ["e1"]));
        True(scry.Single() != speculate.Single(), "stage-local e1 must resolve independently");
        var resolved = EditorialTopicDisplay.StructuredCitations(source.Graph, packet,
            new EditorialResponse(EditorialStage.Scry, "answer", ["e1"])).Single();
        Equal("Title A", resolved.ArticleTitle);
        Equal("Section", resolved.SubsectionTitle);
        var oracle = EditorialTopicDisplay.Suggestions(source.Graph, packet);
        True(oracle.Single() == EditorialTopicDisplay.Label(source.Graph, Fixtures.Key("B")));
        True(!scry.Single().Contains("fixture-package") && !oracle.Single().Contains("fixture-package"));
        Equal("Source unavailable", EditorialTopicDisplay.Label(source.Graph, Fixtures.Key("missing")));
        var missing = EditorialTopicDisplay.Citations(source.Graph, packet,
            new EditorialResponse(EditorialStage.Scry, "answer", ["e2"]));
        Equal("Source unavailable", missing.Single());
        var missingStructured = EditorialTopicDisplay.StructuredCitations(source.Graph, packet,
            new EditorialResponse(EditorialStage.Scry, "answer", ["e2"])).Single();
        Equal("Source unavailable", missingStructured.Label);
        True(missingStructured.SubsectionTitle is null);
        True(missingStructured.ArticleTitle is null);
        var collisionGraph = source.Graph with
        {
            Nodes = source.Graph.Nodes.Select(n => n.Key == Fixtures.Key("A", 1)
                ? n with { Title = "Source unavailable", Heading = "" } : n).ToImmutableArray()
        };
        var collision = EditorialTopicDisplay.StructuredCitations(collisionGraph, packet,
            new EditorialResponse(EditorialStage.Scry, "answer", ["e1"])).Single();
        Equal("Source unavailable", collision.Label);
        Equal("Source unavailable", collision.SubsectionTitle);
        Equal("Source unavailable", collision.ArticleTitle);
        var original = source.Graph.Nodes.Single(n => n.Key == Fixtures.Key("B"));
        var unsafeGraph = source.Graph with
        {
            Nodes = source.Graph.Nodes.Select(n => n.Key == original.Key ? n with { Title = "bad\u001btitle" } : n).ToImmutableArray()
        };
        Equal("Source unavailable", EditorialTopicDisplay.Label(unsafeGraph, original.Key));
        var unsafeSectionGraph = source.Graph with
        {
            Nodes = source.Graph.Nodes.Select(n => n.Key == Fixtures.Key("A", 1)
                ? n with { Heading = "bad\u001bheading" } : n).ToImmutableArray()
        };
        True(EditorialTopicDisplay.StructuredCitations(unsafeSectionGraph, packet,
            new EditorialResponse(EditorialStage.Scry, "answer", ["e1"])).Single().ArticleTitle is null);
        var separatorGraph = source.Graph with
        {
            Nodes = source.Graph.Nodes.Select(n => n.Key == Fixtures.Key("A", 1)
                ? n with { Title = "Article — title", Heading = "Section — heading" } : n).ToImmutableArray()
        };
        var separated = EditorialTopicDisplay.StructuredCitations(separatorGraph, packet,
            new EditorialResponse(EditorialStage.Scry, "answer", ["e1"])).Single();
        Equal("Article — title", separated.ArticleTitle);
        Equal("Section — heading", separated.SubsectionTitle);
        var duplicateGraph = source.Graph with { Nodes = source.Graph.Nodes.Add(original) };
        Equal("Source unavailable", EditorialTopicDisplay.Label(duplicateGraph, original.Key));
        var ambiguousProjection = packet with { Projections = [projection, projection] };
        True(EditorialTopicDisplay.StructuredCitations(source.Graph, ambiguousProjection,
            new EditorialResponse(EditorialStage.Scry, "answer", ["e1"])).Single().ArticleTitle is null);
        var ambiguousHandle = packet with { Projections = [projection with { Sources = projection.Sources.Add(projection.Sources[0]) }] };
        True(EditorialTopicDisplay.StructuredCitations(source.Graph, ambiguousHandle,
            new EditorialResponse(EditorialStage.Scry, "answer", ["e1"])).Single().ArticleTitle is null);
        var ambiguousNode = source.Graph with { Nodes = source.Graph.Nodes.Add(source.Graph.Nodes.Single(n => n.Key == Fixtures.Key("A", 1))) };
        True(EditorialTopicDisplay.StructuredCitations(ambiguousNode, packet,
            new EditorialResponse(EditorialStage.Scry, "answer", ["e1"])).Single().ArticleTitle is null);
        var sameTitleGraph = source.Graph with
        {
            Nodes = source.Graph.Nodes.Select(n => n.Key == original.Key ? n with { Title = "Title A" } : n).ToImmutableArray()
        };
        var duplicateTitles = packet with
        {
            Suggestions = [new OracleSuggestion(Fixtures.Key("A"), 1, "1"), new OracleSuggestion(Fixtures.Key("B"), 1, "1")]
        };
        Sequence(new[] { "Title A", "Title A" }, EditorialTopicDisplay.Suggestions(sameTitleGraph, duplicateTitles));
        var multilineGraph = source.Graph with
        {
            Nodes = source.Graph.Nodes.Select(n => n.Key == original.Key ? n with { Title = "Title\nB" } : n).ToImmutableArray()
        };
        Equal("Title B", EditorialTopicDisplay.Label(multilineGraph, original.Key));
        return Task.CompletedTask;
    }

    internal static Task CliTopics()
    {
        var calls = 0;
        var provider = new WireProvider("chatgpt:fixture-model")
        {
            Generate = (request, _) =>
            {
                calls++;
                using var input = JsonDocument.Parse(request.InputJson);
                return Task.FromResult(input.RootElement.GetProperty("task").GetString() switch
                {
                    "augury" => """{"handles":["e1"],"question_type":"determinate"}""",
                    "scry" => """{"text":"Synthetic answer.","citations":["e1"],"evidence_state":"weak"}""",
                    _ => throw new InvalidOperationException("Unexpected synthetic stage")
                });
            }
        };
        var output = new StringWriter();
        var command = new CliEditorialTurnCommand(Fixtures.Basic, () => provider, () => { },
            new StringReader("n\ny\n"), output);
        command.Execute("denied");
        Equal(0, calls);
        True(!output.ToString().Contains("Oracle suggestions"));
        command.Execute("synthetic question");
        Equal(2, calls);
        True(output.ToString().Contains("Sources: Title A — Section"));
        True(output.ToString().Contains("Oracle suggestions (read-only):"));
        True(output.ToString().Contains("    Title B"));
        True(output.ToString().Contains("    Title C"));
        True(!output.ToString().Contains("fixture-package"));
        return Task.CompletedTask;
    }

    private static async Task BadSelection(SelectionProposal? selection, string reason)
    {
        var generator = new Generator { Select = (_, _) => Task.FromResult(selection!) };
        var packet = await new EditorialRunner(Fixtures.Basic(), generator).RunAsync("invalid selection");
        Equal(TurnStatus.Failed, packet.Status);
        Equal(reason, Outcome(packet, EditorialStage.Augury).Reason);
        True(packet.Selected.IsEmpty && packet.Responses.IsEmpty);
        Equal(1, generator.Calls.Count);
    }

    private static async Task BadAnswer(AnswerProposal? answer)
    {
        var generator = new Generator { Compose = (_, _, _) => Task.FromResult(answer!) };
        var packet = await new EditorialRunner(Fixtures.Basic(), generator).RunAsync("invalid answer");
        Equal(TurnStatus.Failed, packet.Status);
        Equal("invalid_proposal", Outcome(packet, EditorialStage.Scry).Reason);
        True(packet.Responses.IsEmpty);
        Equal(Judgment.Unknown, packet.Sufficient);
        Equal(Judgment.Unknown, packet.Interpretation);
        Equal(2, generator.Calls.Count);
    }

    private static EditorialStage Running(EditorialRunner runner) =>
        runner.Packets[^1].Stages.Single(s => s.Status == StageStatus.Running).Stage;
    private static StageOutcome Outcome(EditorialPacket packet, EditorialStage stage) => packet.Stages.Single(s => s.Stage == stage);
    private static void True(bool condition, string message = "Assertion failed")
    {
        if (!condition) throw new InvalidOperationException(message);
    }
    private static void Equal<T>(T expected, T actual) =>
        True(EqualityComparer<T>.Default.Equals(expected, actual), $"Expected {expected}; got {actual}.");
    private static void Sequence<T>(IEnumerable<T> expected, IEnumerable<T> actual)
    {
        var a = expected.ToArray();
        var b = actual.ToArray();
        True(a.SequenceEqual(b), $"Expected [{string.Join(", ", a)}]; got [{string.Join(", ", b)}].");
    }
    private static void Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}.");
    }
    private static async Task ThrowsAsync<T>(Func<Task> action) where T : Exception
    {
        try { await action(); }
        catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}.");
    }
}

sealed class MemorySources(SourceGraph graph) : IEditorialSources, IEditorialStartingResearch
{
    public ImmutableArray<SourceKey> StartingResearch { get; set; } = [];
    public string PackageId => "fixture-package";
    public SourceGraph Graph { get; set; } = graph;
    internal Func<string, int, ImmutableArray<SourceKey>> Find { get; set; } = (_, _) => [Fixtures.Key("A", 1)];
    internal Func<SourceKey, int, ResolvedSource>? ReadBody { get; set; }
    internal List<(SourceKey Source, int Bound)> Resolutions { get; } = [];
    public ImmutableArray<SourceKey> Search(string query, int limit) => Find(query, limit);
    public ResolvedSource Resolve(SourceKey section, int maxCharacters)
    {
        Resolutions.Add((section, maxCharacters));
        if (ReadBody is not null) return ReadBody(section, maxCharacters);
        var text = Fixtures.Body(section);
        return new(text[..Math.Min(text.Length, maxCharacters)], text.Length > maxCharacters);
    }
}

sealed class Generator : IEditorialGeneration
{
    internal List<(EditorialStage Stage, EditorialRequest Request)> Calls { get; } = [];
    internal Action<EditorialStage>? Before { get; set; }
    internal Func<EditorialRequest, CancellationToken, Task<SelectionProposal>> Select { get; set; } =
        (_, _) => Task.FromResult(new SelectionProposal(["e1"], Judgment.Unknown, Judgment.Unknown) { QuestionType = EditorialQuestionType.Interpretive });
    internal Func<EditorialStage, EditorialRequest, CancellationToken, Task<AnswerProposal>> Compose { get; set; } =
        (stage, request, _) => Task.FromResult(stage == EditorialStage.NullReading ?
            new AnswerProposal("Synthetic null reading.", []) : Answer(request));
    internal static AnswerProposal Answer(EditorialRequest request) =>
        new("This is an original synthetic response for the offline fixture.", request.Evidence.IsEmpty ? [] : [request.Evidence[0].Handle], Judgment.True, Judgment.Unknown) { EvidenceState = EditorialEvidenceState.Strong };
    public Task<SelectionProposal> SelectAsync(EditorialRequest request, CancellationToken cancellationToken)
    {
        Calls.Add((EditorialStage.Augury, request));
        Before?.Invoke(EditorialStage.Augury);
        return Select(request, cancellationToken);
    }
    public Task<AnswerProposal> ComposeAsync(EditorialStage stage, EditorialRequest request, CancellationToken cancellationToken)
    {
        Calls.Add((stage, request));
        Before?.Invoke(stage);
        return Compose(stage, request, cancellationToken);
    }
}

sealed class RejectingHandler : HttpMessageHandler
{
    public int Calls { get; private set; }
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Calls++;
        throw new HttpRequestException("synthetic transport failure");
    }
}

sealed class IncrementalGenerator : IIncrementalEditorialGeneration
{
    private readonly Generator inner = new();
    public Task<SelectionProposal> SelectAsync(EditorialRequest request, CancellationToken token) => inner.SelectAsync(request, token);
    public Task<AnswerProposal> ComposeAsync(EditorialStage stage, EditorialRequest request, CancellationToken token) =>
        inner.ComposeAsync(stage, request, token);
    public Task<AnswerProposal> ComposeIncrementallyAsync(EditorialStage stage, EditorialRequest request,
        Action<string> onText, CancellationToken token)
    {
        onText("Synthetic ");
        onText("fragment");
        return inner.ComposeAsync(stage, request, token);
    }
}

sealed class SwitchableGeneration(string identity) : IEditorialGeneration, IEditorialSelectionIdentity
{
    private readonly Generator inner = new();
    public string SelectionIdentity { get; set; } = identity;
    public int Calls => inner.Calls.Count;
    public List<ImmutableArray<EditorialChat>> HistoryRequests { get; } = [];
    public Action? BeforeSelection { get; set; }
    public Task<SelectionProposal> SelectAsync(EditorialRequest request, CancellationToken cancellationToken)
    {
        HistoryRequests.Add(request.History);
        BeforeSelection?.Invoke();
        return inner.SelectAsync(request, cancellationToken);
    }
    public Task<AnswerProposal> ComposeAsync(EditorialStage stage, EditorialRequest request, CancellationToken cancellationToken)
    {
        HistoryRequests.Add(request.History);
        return inner.ComposeAsync(stage, request, cancellationToken);
    }
}

sealed class WireProvider(string identity) : IEditorialJsonProvider, IEditorialSelectionIdentity
{
    public string? SelectionIdentity { get; } = identity;
    public Func<EditorialWireRequest, CancellationToken, Task<string>> Generate { get; set; } =
        (wire, _) => Task.FromResult(wire.InputJson.Contains("\"task\":\"augury\"") ?
            """{"handles":[],"question_type":null}""" : """{"text":"No echo answered.","citations":[]}""");
    public Task<string> GenerateAsync(EditorialWireRequest request, CancellationToken cancellationToken) =>
        Generate(request, cancellationToken);
}

static class Fixtures
{
    internal static SourceKey Key(string article, long? section = null) => new("fixture-package", article, section);
    internal static string Body(SourceKey key) =>
        $"Synthetic source body for article {key.Article}, section {key.Section}; invented evidence with no canon or provider access.";
    internal static MemorySources Basic() => Create(
        new[] { ("A", ApocryphaPermission.Allowed), ("B", ApocryphaPermission.Allowed), ("C", ApocryphaPermission.Allowed) },
        ("AB", "A", "B", null), ("AC", "A", "C", null), ("BC", "B", "C", null));
    internal static MemorySources Create(IEnumerable<(string Article, ApocryphaPermission Permission)> articles,
        params (string Id, string Subject, string Object, string? Provenance)[] links)
    {
        var nodes = ImmutableArray.CreateBuilder<SourceNode>();
        var edges = ImmutableArray.CreateBuilder<SourceEdge>();
        foreach (var (article, permission) in articles)
        {
            // Deliberately colliding authored labels never define identity.
            nodes.Add(new(Key(article), "duplicate-record-label", $"Title {article}", "", permission));
            nodes.Add(new(Key(article, 1), "duplicate-record-label", $"Title {article}", "Section", permission));
            edges.Add(new($"member-{article}", Key(article), Key(article, 1), "membership", "fixture", [], true));
        }
        foreach (var (id, subject, obj, provenance) in links)
            edges.Add(new(id, Key(subject), Key(obj), "synthetic-link", "fixture",
                provenance is null ? [] : [Key(provenance, 1)]));
        return new(new(nodes.ToImmutable(), edges.ToImmutable()));
    }
}
