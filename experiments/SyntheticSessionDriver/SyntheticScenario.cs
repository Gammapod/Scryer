using System.Text.Json;
using System.Text.Json.Serialization;
using Scryer;
using ScourStore;

// Shared test composition, not an application host or a provider.
public sealed class SyntheticScenario : IDisposable
{
    private readonly ManualResetEventSlim release = new();
    private readonly ManualResetEventSlim entered = new();
    private readonly JsonSerializerOptions json = new() { Converters = { new JsonStringEnumConverter() } };
    private Task<bool>? running;
    public IInquirySession Session { get; }

    public SyntheticScenario()
    {
        var display = new ProvisionalDisplay(TextWriter.Null);
        display.SetEnabled("synthetic", true);
        var records = RecordStore.FromPlaintext([
            new("sample-note", "Sample note", "letter", "Example", SyntheticDocument.Body)]).CreateSession();
        Session = new RunningInquirySession(sink => new Shell(TextWriter.Null, null,
            new GatedLookup(display, entered, release), records: records,
            provisionalDisplay: display, handoffUpdate: sink));
    }

    public void Release() => release.Set();

    public async Task RunAsync(TextReader input, TextWriter output, Func<InquirySnapshot, string?, Task<string>>? capture = null)
    {
        InquirySnapshot? lastSnapshot = null;
        async Task Report(string checkpoint)
        {
            using var view = Session.Attach();
            lastSnapshot = view.Initial;
            await output.WriteLineAsync(JsonSerializer.Serialize(new { checkpoint, snapshot = lastSnapshot }, json));
            await output.FlushAsync();
        }

        try
        {
            await Report("ready");
            string? line;
            while ((line = await input.ReadLineAsync()) is not null)
            {
                try
                {
                    switch (line)
                    {
                        case "start":
                            if (running is not null) throw new InvalidOperationException("Scenario already started.");
                            running = Session.SubmitInquiryAsync("synthetic inquiry");
                            if (!entered.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException("Fixture did not reach provisional output.");
                            await Report("running-provisional");
                            break;
                        case "finish":
                            if (running is null) throw new InvalidOperationException("Start first.");
                            release.Set();
                            if (!await running.WaitAsync(TimeSpan.FromSeconds(10))) throw new InvalidOperationException("Submission refused.");
                            await Report("final");
                            break;
                        case "scour":
                            if (!await Session.SubmitActionAsync(new(InquiryActionKind.Scour, "sample")))
                                throw new InvalidOperationException("Session busy.");
                            await Report("record-choice");
                            break;
                        case "open":
                            using (var view = Session.Attach())
                            {
                                var menu = view.Initial.RecordSearch?.MenuId ?? throw new InvalidOperationException("No active record choice.");
                                if (!await Session.SelectRecordAsync(menu, 1)) throw new InvalidOperationException("Session busy.");
                            }
                            await Report("record-open");
                            break;
                        case "snapshot": await Report("snapshot"); break;
                        case var command when command == "capture" || command.StartsWith("capture ", StringComparison.Ordinal):
                            if (capture is null) throw new InvalidOperationException("Capture unavailable in this host.");
                            if (lastSnapshot is null) throw new InvalidOperationException("No checkpoint available.");
                            var theme = command == "capture" ? null : command["capture ".Length..];
                            var path = await capture(lastSnapshot, theme);
                            await output.WriteLineAsync(JsonSerializer.Serialize(new { checkpoint = "capture", revision = lastSnapshot.Revision, theme, path }, json));
                            await output.FlushAsync();
                            break;
                        case "quit": return;
                        default: throw new InvalidOperationException("Expected start, finish, scour, open, snapshot, capture or quit.");
                    }
                }
                catch (Exception ex)
                {
                    await output.WriteLineAsync(JsonSerializer.Serialize(new { error = ex.Message }, json));
                    await output.FlushAsync();
                }
            }
        }
        finally
        {
            release.Set();
            if (running is not null)
                try { await running.WaitAsync(TimeSpan.FromSeconds(10)); } catch { /* exit cleanup */ }
        }
    }

    // Dispose after RunAsync completes; the UI host only releases on window close.
    public void Dispose() { release.Dispose(); entered.Dispose(); }

    private sealed class GatedLookup(ProvisionalDisplay display, ManualResetEventSlim entered, ManualResetEventSlim release) : IScryOutcomeLookup
    {
        public string Lookup(string inquiry) => throw new NotSupportedException();
        public ValidatedScryOutcome LookupOutcome(string inquiry, Action<string> trace, Action<string>? researchTrace = null)
        {
            trace("state=search");
            display.Write("synthetic", "Synthetic draft.");
            entered.Set();
            if (!release.Wait(TimeSpan.FromMinutes(2))) throw new TimeoutException("Synthetic gate timed out.");
            trace("state=validate valid=true");
            return new("Synthetic final answer.", true, true, false, []);
        }
    }
}

// Synthetic layout data only; no setting facts or external source material.
public static class SyntheticDocument
{
    public static string Body { get; } = string.Join("\n\n", Enumerable.Range(1, 32).Select(number =>
        $"SYNTHETIC TEST DOCUMENT — paragraph {number:D2}.\n" +
        "This sample text exists only to exercise document layout and scrolling. " +
        "It contains no setting information, source material, or provider output.")) + "\n";
}
