using Scryer;
using System.Text.Json;

if (args.Length == 2 && args[0] == "--model")
{
    if (args[1] == "bad-start") { Console.WriteLine("{\"type\":\"ready\",\"extra\":1}"); return; }
    Console.WriteLine("{\"type\":\"ready\"}");
    while (Console.ReadLine() is { } input)
    {
        using var request = JsonDocument.Parse(input);
        if (request.RootElement.GetProperty("task").GetString() != "answer-coverage" ||
            request.RootElement.GetProperty("query").GetString() != "synthetic query" ||
            request.RootElement.GetProperty("answer").GetString() != "synthetic answer")
            return;
        Console.WriteLine(args[1] switch
        {
            "bad" => "{\"type\":\"decision\",\"choice\":\"sufficient\",\"choice\":\"insufficient\"}",
            "large" => new string('x', 5000),
            _ => "{\"type\":\"decision\",\"choice\":\"insufficient\"}"
        });
    }
    return;
}

void Check(bool value, string name)
{
    if (!value) throw new Exception(name);
    Console.WriteLine("PASS " + name);
}

var exe = Environment.ProcessPath!;
using (var worker = DecisionWorker.Start(exe, "ok"))
{
    Check(worker.Observe("synthetic query", "synthetic answer") == "insufficient" &&
        worker.Observe("synthetic query", "synthetic answer") == "insufficient", "worker reuses process and validates protocol");
}
foreach (var mode in new[] { "bad", "large" })
{
    using var worker = DecisionWorker.Start(exe, mode);
    try { worker.Observe("synthetic query", "synthetic answer"); throw new Exception("accepted invalid output"); }
    catch (ScryException) { }
    try { worker.Observe("synthetic query", "synthetic answer"); throw new Exception("worker not disabled"); }
    catch (ScryException) { }
    Check(true, "invalid response disables worker " + mode);
}
try { using var unused = DecisionWorker.Start(exe, "bad-start"); throw new Exception("accepted bad startup"); }
catch (ScryException) { Check(true, "invalid startup fails"); }

var observer = new FakeObserver();
var output = new StringWriter();
var lookup = new FakeLookup();
var shell = new Shell(output, null, lookup, answerCoverageObserver: observer);
shell.Execute("scry synthetic query");
Check(observer.Calls == 1 && observer.Query == "synthetic query" && observer.Answer == "synthetic answer" &&
    output.ToString().Contains("observation=insufficient"), "accepted response observed");
lookup.Accepted = false;
shell.Execute("scry synthetic query");
Check(observer.Calls == 1, "rejected response not observed");
lookup.Accepted = true;
observer.Fail = true;
shell.Execute("scry synthetic query");
Check(output.ToString().Contains("observation failed") && output.ToString().Contains("synthetic answer"), "observer failure preserves answer");

sealed class FakeLookup : IScryOutcomeLookup
{
    public bool Accepted = true;
    public string Lookup(string inquiry) => "synthetic answer";
    public ValidatedScryOutcome LookupOutcome(string inquiry, Action<string> trace, Action<string>? researchTrace = null) =>
        new("synthetic answer", Accepted, true, false, []);
}

sealed class FakeObserver : IAnswerCoverageObserver
{
    public int Calls;
    public string? Query, Answer;
    public bool Fail;
    public string Observe(string query, string answer)
    {
        Calls++; Query = query; Answer = answer;
        if (Fail) throw new InvalidOperationException();
        return "insufficient";
    }
}
