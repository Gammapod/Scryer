using System.Collections.Immutable;
using Scryer;
using Scryer.Editorial;

const string Selection = """{"handles":["e1"],"is_followup":false,"hypothetical":false}""";
const string Answer = """{"text":"Accepted bounded answer.","citations":["e1"],"sufficient":false,"interpretation":true}""";
var request = new EditorialRequest("fixture question", [], [], [new("e1", "Fixture", "", "A distinct source observation.")]);
var checks = 0;
void Assert(bool condition) { if (!condition) throw new Exception("Assertion failed."); }
async Task Reject(Func<Task> action, EditorialFailure failure)
{
    try { await action(); }
    catch (EditorialException e) when (e.Failure == failure)
    {
        Assert(e.InnerException is null && !e.ToString().Contains("SECRET"));
        return;
    }
    throw new Exception($"Expected {failure}.");
}
async Task Cancelled(Func<Task> action)
{
    try { await action(); }
    catch (OperationCanceledException) { return; }
    throw new Exception("Expected caller cancellation.");
}
async Task Test(string name, Func<Task> action)
{
    await action(); checks++; Console.WriteLine($"PASS {name}");
}

await Test("GUARD incremental answer decoder handles split escapes and fails closed", () =>
{
    const string json = """{"text":"A \"quote\" \\ \/ \n \t \uD83D\uDE00","citations":[]}""";
    var decoder = new EditorialAnswerStreamDecoder(1000);
    var output = "";
    for (var i = 1; i <= json.Length; i++)
        output += decoder.Append(json[..i]);
    Assert(output == "A \"quote\" \\ / \n \t 😀");

    var revised = new EditorialAnswerStreamDecoder(1000);
    Assert(revised.Append("""{"text":"A""") == "A");
    Assert(revised.Append("""{"text":"B""") == "");
    Assert(revised.Append("""{"text":"AB""") == "");

    foreach (var bad in new[] {
        """{"other":"secret","text":"exposed"}""",
        """{"text":"a\qsecret"}""",
        """{"text":"a\uDE00secret"}""",
        """{"text":"a\uD83Dsecret"}"""
    })
        Assert(new EditorialAnswerStreamDecoder(1000).Append(bad) == "");
    var unsafeText = new EditorialAnswerStreamDecoder(1000);
    Assert(unsafeText.Append("""{"text":"safe\u0001secret"}""") == "");
    Assert(new EditorialAnswerStreamDecoder(2).Append("""{"text":"long"}""") == "");
    return Task.CompletedTask;
});

await Test("GUARD validates requests before selection or provider access", async () =>
{
    var selections = 0;
    var health = 0;
    var provider = new Fake((_, _) => Task.FromResult(Selection));
    var guarded = new EditorialGuardedGeneration(() => { selections++; return provider; }, () => health++);
    await Reject(() => guarded.SelectAsync(request with { Query = "" }, default), EditorialFailure.InvalidProposal);
    await Reject(() => guarded.ComposeAsync(EditorialStage.Oracle, request, default), EditorialFailure.InvalidProposal);
    Assert(selections == 0 && health == 0 && provider.Calls == 0);
});
await Test("GUARD absent selection fails without fallback", async () =>
{
    var guarded = new EditorialGuardedGeneration(() => null, () => { });
    await Reject(() => guarded.SelectAsync(request, default), EditorialFailure.Provider);
    Assert(!guarded.RecoveryRequired);
});
await Test("GUARD checks health before and after awaited provider work", async () =>
{
    var pending = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
    var health = 0;
    using var cancel = new CancellationTokenSource();
    var provider = new Fake((wire, token) =>
    {
        Assert(token == cancel.Token && wire.InputJson.Contains("augury") && wire.ResponseSchemaJson.Contains("is_followup"));
        return pending.Task;
    });
    var guarded = new EditorialGuardedGeneration(() => provider, () => health++);
    var call = guarded.SelectAsync(request, cancel.Token);
    Assert(health == 1 && provider.Calls == 1 && !call.IsCompleted);
    pending.SetResult(Selection);
    Assert((await call).Handles.SequenceEqual(["e1"]) && health == 2);
    var answerProvider = new Fake((_, _) => Task.FromResult(Answer));
    var answerGuard = new EditorialGuardedGeneration(() => answerProvider, () => { });
    Assert((await answerGuard.ComposeAsync(EditorialStage.Scry, request, default)).Interpretation == Judgment.True);
});
await Test("GUARD health failures latch and block later calls", async () =>
{
    foreach (var failAt in new[] { 1, 2 })
    {
        var health = 0;
        var provider = new Fake((_, _) => Task.FromResult(Selection));
        var guarded = new EditorialGuardedGeneration(() => provider, () =>
        {
            if (++health == failAt) throw new IOException("SECRET health detail");
        });
        await Reject(() => guarded.SelectAsync(request, default), EditorialFailure.Recovery);
        var calls = provider.Calls;
        await Reject(() => guarded.SelectAsync(request, default), EditorialFailure.Recovery);
        Assert(guarded.RecoveryRequired && calls == (failAt == 1 ? 0 : 1) && provider.Calls == calls);
    }
});
await Test("GUARD post-call recovery overrides provider failure and cancellation", async () =>
{
    foreach (var cancellation in new[] { false, true })
    {
        using var cancel = new CancellationTokenSource();
        var unhealthy = false;
        var provider = new Fake((_, _) =>
        {
            unhealthy = true;
            if (cancellation) { cancel.Cancel(); throw new OperationCanceledException(cancel.Token); }
            throw new IOException("SECRET provider detail");
        });
        var guarded = new EditorialGuardedGeneration(() => provider, () =>
        {
            if (unhealthy) throw new IOException("SECRET health detail");
        });
        await Reject(() => guarded.SelectAsync(request, cancel.Token), EditorialFailure.Recovery);
        Assert(provider.Calls == 1 && guarded.RecoveryRequired);
    }
});
await Test("GUARD discards results after selection replacement without fallback", async () =>
{
    var replacement = new Fake((_, _) => Task.FromResult(Selection));
    IEditorialJsonProvider? selected = null;
    var original = new Fake((_, _) => { selected = replacement; return Task.FromResult(Selection); });
    selected = original;
    var guarded = new EditorialGuardedGeneration(() => selected, () => { });
    await Reject(() => guarded.SelectAsync(request, default), EditorialFailure.Provider);
    Assert(original.Calls == 1 && replacement.Calls == 0 && !guarded.RecoveryRequired);
});
await Test("GUARD sanitizes errors validates output and never retries", async () =>
{
    foreach (var failure in new[] { EditorialFailure.Safety, EditorialFailure.Recovery, EditorialFailure.Provider })
    {
        var health = 0;
        var provider = new Fake((_, _) => failure == EditorialFailure.Provider
            ? throw new IOException("SECRET provider detail")
            : throw new EditorialException(failure));
        var guarded = new EditorialGuardedGeneration(() => provider, () => health++);
        await Reject(() => guarded.SelectAsync(request, default), failure);
        Assert(provider.Calls == 1 && health >= 1);
        if (failure == EditorialFailure.Recovery)
        {
            await Reject(() => guarded.SelectAsync(request, default), failure);
            Assert(provider.Calls == 1 && guarded.RecoveryRequired);
        }
    }
    var invalid = new Fake((_, _) => Task.FromResult("""{"handles":["invented"],"is_followup":false,"hypothetical":null}"""));
    var validator = new EditorialGuardedGeneration(() => invalid, () => { });
    await Reject(() => validator.SelectAsync(request, default), EditorialFailure.InvalidProposal);
    Assert(invalid.Calls == 1);
});
await Test("GUARD caller cancellation prevents calls and discards late results", async () =>
{
    using var cancel = new CancellationTokenSource();
    var health = 0;
    var provider = new Fake((_, _) => { cancel.Cancel(); return Task.FromResult(Selection); });
    var guarded = new EditorialGuardedGeneration(() => provider, () => health++);
    await Cancelled(() => guarded.SelectAsync(request, cancel.Token));
    Assert(provider.Calls == 1 && health == 2 && !guarded.RecoveryRequired);
    await Cancelled(() => guarded.SelectAsync(request, cancel.Token));
    Assert(provider.Calls == 1);
});
await Test("GUARD asynchronous failures and cancellation remain sanitized", async () =>
{
    foreach (var mode in new[] { "fault", "unrequested-cancel", "caller-cancel" })
    {
        using var cancel = new CancellationTokenSource();
        var health = 0;
        var provider = new Fake((_, _) =>
        {
            if (mode == "caller-cancel") cancel.Cancel();
            return Task.FromException<string>(mode == "fault" ? new IOException("SECRET async failure") :
                new OperationCanceledException("SECRET cancellation detail", cancel.Token));
        });
        var guarded = new EditorialGuardedGeneration(() => provider, () => health++);
        if (mode == "caller-cancel")
        {
            try { await guarded.SelectAsync(request, cancel.Token); throw new Exception("Expected cancellation."); }
            catch (OperationCanceledException e)
            {
                Assert(e.CancellationToken == cancel.Token && e.InnerException is null && !e.ToString().Contains("SECRET"));
            }
        }
        else await Reject(() => guarded.SelectAsync(request, cancel.Token), EditorialFailure.Provider);
        Assert(health == 2 && provider.Calls == 1 && !guarded.RecoveryRequired);
    }
});
await Test("GUARD runner preserves accepted scry and latches recovery across turns", async () =>
{
    var calls = 0;
    var unhealthy = false;
    var provider = new Fake((_, _) =>
    {
        calls++;
        if (calls == 1) return Task.FromResult(Selection);
        if (calls == 2) return Task.FromResult(Answer);
        unhealthy = true;
        return Task.FromResult("""{"text":"Discard this late hypothesis.","citations":[]}""");
    });
    var guarded = new EditorialGuardedGeneration(() => provider, () =>
    {
        if (unhealthy) throw new IOException("SECRET recovery detail");
    });
    var runner = new EditorialRunner(new Sources(), guarded);
    var first = await runner.RunAsync("fixture");
    Assert(first.Status == TurnStatus.Partial && first.Responses.Length == 1 &&
        first.Responses[0].Mode == EditorialStage.Scry && runner.RecoveryRequired && guarded.RecoveryRequired);
    await runner.RunAsync("second");
    Assert(calls == 3 && runner.Packets.Length == 2);
});
Console.WriteLine($"{checks} editorial guard checks passed.");

sealed class Fake(Func<EditorialWireRequest, CancellationToken, Task<string>> generate) : IEditorialJsonProvider
{
    public int Calls;
    public Task<string> GenerateAsync(EditorialWireRequest request, CancellationToken cancellationToken)
    {
        Calls++;
        return generate(request, cancellationToken);
    }
}
sealed class Sources : IEditorialSources
{
    private static readonly SourceKey Article = new("fixture", "article");
    private static readonly SourceKey Section = new("fixture", "article", 1);
    public string PackageId => "fixture";
    public SourceGraph Graph => new(
        [new(Article, "article", "Fixture", "", ApocryphaPermission.Missing),
         new(Section, "article", "Fixture", "", ApocryphaPermission.Missing)],
        [new("member", Article, Section, "section", "fixture", [Article], true)]);
    public ImmutableArray<SourceKey> Search(string query, int limit) => [Section];
    public ResolvedSource Resolve(SourceKey section, int maxCharacters) => new("A distinct source observation.", false);
}
