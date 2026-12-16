using System.Text;
using System.Text.Json.Nodes;
using System.Diagnostics;
using ScourStore;
using Scryer;

static void Check(bool value, string name)
{
    if (!value) throw new Exception(name);
    Console.WriteLine("PASS " + name);
}
static string Ids(RecordSession s, string q) => string.Join(",", s.Search(q).Records.Select(x => x.Id));

var path = Path.Combine(Path.GetTempPath(), "scour-" + Guid.NewGuid() + ".json");
try
{
    var fixtures = new List<RecordInput> {
        new("01", "blue.log", "log", "north", "Blue lantern in the rain.\r\n"),
        new("02", "signal.txt", "message", "south", "A blue lantern glows.\n", "tide"),
        new("03", "blueprint.log", "log", "north", "Red lantern; blueprints remain.\n"),
        new("04", "empty.log", "log", "west", "")
    };
    fixtures.AddRange(Enumerable.Range(10, 13).Select(i => new RecordInput(i.ToString(), $"batch{i}.log", "log", "north", "common token\n")));
    RecordStore.Write(path, fixtures);
    Check(!File.ReadAllText(path).Contains("A blue lantern glows"), "encrypted body not plaintext on disk");
    var store = RecordStore.Load(path);
    var s = store.CreateSession();
    Check(s.Open("01") is null && !s.IsOpen("01"), "open requires offered id");
    Check(Ids(s, "blue") == "01,03", "prefix and hidden encrypted body");
    Check(Ids(s, "\"blue lantern\"") == "01", "phrase");
    Check(Ids(s, "blue AND lantern -red") == "01", "conjunction exclusion");
    Check(Ids(s, "type:message from:south") == "02", "fields offer encrypted record");
    Check(s.Open("02", "wrong") is null && !s.IsOpen("02"), "wrong key fails");
    Check(s.Open("02", "tide") == "A blue lantern glows.\n" && s.IsOpen("02"), "decrypt and open");
    Check(Ids(s, "\"blue lantern\"") == "01,02", "opened body becomes searchable");
    Check(!store.CreateSession().IsOpen("02") && Ids(store.CreateSession(), "\"blue lantern\"") == "01", "session isolation");
    Check(s.Open("01") == "Blue lantern in the rain.\r\n", "exact payload preserved");
    Ids(s, "empty");
    Check(s.Open("04") == "", "empty payload");
    var page = s.Search("common");
    Check(page.Records.Count == 10 && page.More && s.Open("20") is null, "cap and not offered");
    Check(Ids(s, "*.log blue") == "01,03", "extension");
    var json = JsonNode.Parse(File.ReadAllText(path))!;
    json["Records"]![1]!["Name"] = "tampered.txt";
    File.WriteAllText(path, json.ToJsonString());
    var tampered = RecordStore.Load(path).CreateSession();
    tampered.Search("type:message");
    Check(tampered.Open("02", "tide") is null && !tampered.IsOpen("02"), "authenticated metadata rejects tampering");
    foreach (var invalid in new[] { "", "-blue", "blue OR red", "blue AND", "type:", "\"\"", "foo*", "blue\\x" })
    {
        try { s.Search(invalid); throw new Exception("accepted " + invalid); }
        catch (ArgumentException) { }
    }
    Check(true, "invalid syntax");
    var ranking = new[] {
        new RecordInput("p", "blueprint.txt", "note", "x", ""),
        new RecordInput("b", "other.txt", "note", "x", "blue"),
        new RecordInput("m", "other.txt", "blue", "x", ""),
        new RecordInput("n", "blue.txt", "note", "x", ""),
        new RecordInput("a", "blue.txt", "note", "x", "")
    };
    RecordStore.Write(path, ranking);
    var r = RecordStore.Load(path).CreateSession();
    Check(Ids(r, "blue blue") == "a,n,m,b,p", "ranking and deduplication");
    try
    {
        RecordStore.Write(path, [ranking[0], ranking[0]]);
        throw new Exception("accepted duplicate ID");
    }
    catch (InvalidDataException) { }
    Check(true, "duplicate IDs rejected");
    foreach (var bad in new[] {
        new RecordInput("bad id", "safe", "log", "x", "body"),
        new RecordInput("bad", "unsafe\u001bname", "log", "x", "body")
    })
    {
        try { RecordStore.Write(path, [bad]); throw new Exception("accepted unsafe metadata"); }
        catch (InvalidDataException) { }
    }
    Check(true, "unsafe metadata and inaccessible IDs rejected before offering");
    RecordStore.Write(path, [new("safe", "safe", "log", "x", "body")]);
    var unsafeJson = JsonNode.Parse(File.ReadAllText(path))!;
    unsafeJson["Records"]![0]!["Name"] = "bad\u001bname";
    File.WriteAllText(path, unsafeJson.ToJsonString());
    try { RecordStore.Load(path); throw new Exception("accepted unsafe loaded metadata"); }
    catch (InvalidDataException) { }
    Check(true, "unsafe disk metadata rejected before search or read");

    // Integration invariants: explicit local dispatch, exact output, opened-only
    // projection, and no terminal controls or key disclosure.
    RecordStore.Write(path, [
        new("a", "public.log", "log", "north", "exact\nbody\n"),
        new("b", "secret.log", "message", "south", "hidden text\n", "secret-key"),
        new("c", "unsafe.log", "log", "north", "bad\u001b[31m")
    ]);
    var integrated = RecordStore.Load(path);
    var session = integrated.CreateSession();
    var writer = new StringWriter();
    var shell = new Shell(writer, null, new StubLookup(), records: session);
    shell.Execute("read a");
    Check(writer.ToString().Contains("unavailable"), "shell cannot read unoffered");
    writer.GetStringBuilder().Clear();
    shell.Execute("scour type:log");
    Check(writer.ToString().Contains("public.log") && !writer.ToString().Contains("exact"), "shell metadata only");
    writer.GetStringBuilder().Clear();
    shell.Execute("read a");
    Check(writer.ToString() == "exact\nbody\n", "shell exact payload output");
    Check(session.OpenedRecords().Count == 1 && session.OpenedRecords()[0].Payload == "exact\nbody\n",
        "projection includes only opened payloads");
    writer.GetStringBuilder().Clear();
    shell.Execute("read c");
    Check(!writer.ToString().Contains('\u001b') && !session.IsOpen("c"), "unsafe payload rejected before open");
    writer.GetStringBuilder().Clear();
    shell.Execute("scour type:message");
    shell.Execute("read b --decrypt wrong");
    Check(!session.IsOpen("b") && !writer.ToString().Contains("wrong"), "failed key is not echoed");
    writer.GetStringBuilder().Clear();
    shell.Execute("read b --decrypt secret-key");
    Check(writer.ToString() == "hidden text\n" && session.OpenedRecords().Count == 2, "decrypt and projection");
    Check(integrated.CreateSession().OpenedRecords().Count == 0, "projection session isolation");
    writer.GetStringBuilder().Clear();
    new Shell(writer, null, new StubLookup()).Execute("read a --decrypt secret-key");
    Check(!writer.ToString().Contains("secret-key"), "disabled records do not leak key");
    writer.GetStringBuilder().Clear();
    new Shell(writer, null, new RelatedRecordLookup(), colorRoll: () => 100).Execute("scry lantern");
    Check(writer.ToString().Contains("ordinary topic") && !writer.ToString().Contains("private record title"),
        "related topics exclude primary records");
    var previewPaths = new List<string[]>();
    var previewShell = new Shell(new StringWriter(), null, new RelatedRecordLookup(),
        colorRoll: () => 100, oraclePreview: (query, paths) => {
            previewPaths.Add(paths.ToArray());
            return OfflineOraclePacket.FromGraph(query, [], [new("o", "Galaxy.Orr")], []);
        }, oracle: new OfflineOracle());
    previewShell.Execute("scry lantern");
    previewShell.Execute("preview-oracle");
    previewShell.Execute("oracle");
    Check(previewPaths.Count == 2 && previewPaths.All(p => p.SequenceEqual(["anchor"])),
        "oracle and preview exclude primary record paths");
    var tempDir = Path.Combine(Path.GetTempPath(), "scour-cli-" + Guid.NewGuid());
    Directory.CreateDirectory(tempDir);
    try
    {
        var vault = Path.Combine(tempDir, "vault");
        Directory.CreateDirectory(vault);
        File.WriteAllText(Path.Combine(vault, "sample.md"), "# Sample\nSynthetic text.");
        var info = new ProcessStartInfo("dotnet") { WorkingDirectory = tempDir, RedirectStandardInput = true,
            RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        info.ArgumentList.Add(typeof(Shell).Assembly.Location);
        foreach (var arg in new[] { "--vault", vault, "--records", path, "--session-log" }) info.ArgumentList.Add(arg);
        using var process = Process.Start(info)!;
        process.StandardInput.Write("scour type:message\nread b --decrypt secret-key\nexit\n");
        process.StandardInput.Close();
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        process.WaitForExit();
        Check(process.ExitCode == 0 && stdout.Result.Contains("hidden text\n") && !stderr.Result.Contains("secret-key")
            && !File.ReadAllText(Path.Combine(tempDir, "scryer-session.log")).Contains("secret-key"),
            "startup loads records and redacts read input from log");
    }
    finally { Directory.Delete(tempDir, true); }
    Console.WriteLine("All synthetic offline checks passed.");
}
finally { File.Delete(path); }

sealed class RelatedRecordLookup : IScryOutcomeLookup, IEvidenceRelationships
{
    public string Lookup(string inquiry) => "answer";
    public ValidatedScryOutcome LookupOutcome(string inquiry, Action<string> trace, Action<string>? researchTrace = null) =>
        new("answer", true, true, false,
            [new(new("anchor", "", "text"), "anchor"),
             new LocalEvidence(new("private", "", "text"), "record") { IsPrimaryRecord = true }], false,
            [new(new KnowledgeSection("r", "private record title", "", "", "record", [], []) { IsPrimaryRecord = true }, 1, []),
             new(new KnowledgeSection("n", "ordinary topic", "", "", "ordinary", [], []), 1, [])]);
    public IReadOnlySet<string> RelatedPaths(IReadOnlyCollection<string> anchors, IReadOnlyCollection<string> candidates) =>
        candidates.ToHashSet(StringComparer.Ordinal);
}

sealed class OfflineOracle : IOracleComposer
{
    public string Oracle(OfflineOraclePacket.Packet packet) => "offline";
}
