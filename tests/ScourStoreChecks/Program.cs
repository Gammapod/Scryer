using System.Text;
using System.Text.Json.Nodes;
using System.Diagnostics;
using ScourStore;
using Scryer;
using Experimental = ScourStoreExperiment;

static void Check(bool value, string name)
{
    if (!value) throw new Exception(name);
    Console.WriteLine("PASS " + name);
}
static string IdsExperimental(Experimental.RecordSession s, string q) => string.Join(",", s.Search(q).Records.Select(x => x.Id));
static string Ids(RecordSession s, string q) => string.Join(",", s.Search(q).Records.Select(x => x.Id));

var path = Path.Combine(Path.GetTempPath(), "scour-" + Guid.NewGuid() + ".json");
try
{
    Check(typeof(RecordStore).GetMethod("Load") is null && typeof(RecordStore).GetMethod("Write") is null,
        "production record catalog exposes no JSON store loading or writing");
    var fixtures = new List<Experimental.RecordInput> {
        new("01", "blue.log", "log", "north", "Blue lantern in the rain.\r\n"),
        new("02", "signal.txt", "message", "south", "A blue lantern glows.\n", "tide"),
        new("03", "blueprint.log", "log", "north", "Red lantern; blueprints remain.\n"),
        new("04", "empty.log", "log", "west", "")
    };
    fixtures.AddRange(Enumerable.Range(10, 13).Select(i => new Experimental.RecordInput(i.ToString(), $"batch{i}.log", "log", "north", "common token\n")));
    Experimental.RecordStore.Write(path, fixtures);
    Check(!File.ReadAllText(path).Contains("A blue lantern glows"), "encrypted body not plaintext on disk");
    var store = Experimental.RecordStore.Load(path);
    var s = store.CreateSession();
    Check(s.Open("01") is null && !s.IsOpen("01"), "open requires offered id");
    Check(IdsExperimental(s, "blue") == "01,03", "prefix and hidden encrypted body");
    Check(IdsExperimental(s, "\"blue lantern\"") == "01", "phrase");
    Check(IdsExperimental(s, "blue AND lantern -red") == "01", "conjunction exclusion");
    Check(IdsExperimental(s, "type:message from:south") == "02", "fields offer encrypted record");
    Check(s.Open("02", "wrong") is null && !s.IsOpen("02"), "wrong key fails");
    Check(s.Open("02", "tide") == "A blue lantern glows.\n" && s.IsOpen("02"), "decrypt and open");
    Check(IdsExperimental(s, "\"blue lantern\"") == "01,02", "opened body becomes searchable");
    Check(!store.CreateSession().IsOpen("02") && IdsExperimental(store.CreateSession(), "\"blue lantern\"") == "01", "session isolation");
    Check(s.Open("01") == "Blue lantern in the rain.\r\n", "exact payload preserved");
    IdsExperimental(s, "empty");
    Check(s.Open("04") == "", "empty payload");
    var page = s.Search("common");
    Check(page.Records.Count == 10 && page.More && s.Open("20") is null, "cap and not offered");
    Check(IdsExperimental(s, "*.log blue") == "01,03", "extension");
    var json = JsonNode.Parse(File.ReadAllText(path))!;
    json["Records"]![1]!["Name"] = "tampered.txt";
    File.WriteAllText(path, json.ToJsonString());
    var tampered = Experimental.RecordStore.Load(path).CreateSession();
    tampered.Search("type:message");
    Check(tampered.Open("02", "tide") is null && !tampered.IsOpen("02"), "authenticated metadata rejects tampering");
    foreach (var invalid in new[] { "", "-blue", "blue OR red", "blue AND", "type:", "\"\"", "foo*", "blue\\x" })
    {
        try { s.Search(invalid); throw new Exception("accepted " + invalid); }
        catch (ArgumentException) { }
    }
    Check(true, "invalid syntax");
    var ranking = new[] {
        new Experimental.RecordInput("p", "blueprint.txt", "note", "x", ""),
        new Experimental.RecordInput("b", "other.txt", "note", "x", "blue"),
        new Experimental.RecordInput("m", "other.txt", "blue", "x", ""),
        new Experimental.RecordInput("n", "blue.txt", "note", "x", ""),
        new Experimental.RecordInput("a", "blue.txt", "note", "x", "")
    };
    Experimental.RecordStore.Write(path, ranking);
    var r = Experimental.RecordStore.Load(path).CreateSession();
    Check(IdsExperimental(r, "blue blue") == "a,n,m,b,p", "ranking and deduplication");
    try
    {
        Experimental.RecordStore.Write(path, [ranking[0], ranking[0]]);
        throw new Exception("accepted duplicate ID");
    }
    catch (InvalidDataException) { }
    Check(true, "duplicate IDs rejected");
    foreach (var bad in new[] {
        new Experimental.RecordInput("bad id", "safe", "log", "x", "body"),
        new Experimental.RecordInput("bad", "unsafe\u001bname", "log", "x", "body")
    })
    {
        try { Experimental.RecordStore.Write(path, [bad]); throw new Exception("accepted unsafe metadata"); }
        catch (InvalidDataException) { }
    }
    Check(true, "unsafe metadata and inaccessible IDs rejected before offering");
    Experimental.RecordStore.Write(path, [new("safe", "safe", "log", "x", "body")]);
    var unsafeJson = JsonNode.Parse(File.ReadAllText(path))!;
    unsafeJson["Records"]![0]!["Name"] = "bad\u001bname";
    File.WriteAllText(path, unsafeJson.ToJsonString());
    try { Experimental.RecordStore.Load(path); throw new Exception("accepted unsafe loaded metadata"); }
    catch (InvalidDataException) { }
    Check(true, "unsafe disk metadata rejected before search or read");

    // Integration invariants: explicit local dispatch, exact output, opened-only
    // projection, and no terminal controls or key disclosure.
    var integrated = RecordStore.FromPlaintext([
        new("a", "public.log", "log", "north", "exact\nbody\n"),
        new("b", "secret.log", "message", "south", "hidden text\n"),
        new("c", "unsafe.log", "log", "north", "bad\u001b[31m")
    ]);
    var session = integrated.CreateSession();
    var policySession = integrated.CreateSession();
    var policyOutput = new StringWriter();
    var policyShell = new Shell(policyOutput, null, new StubLookup(), records: policySession,
        scourPolicy: new ScourDisplayPolicy(1, [ScourColumn.Title, ScourColumn.Id]));
    policyShell.Execute("scour type:log");
    var policyText = policyOutput.ToString();
    Check(policyText.IndexOf("Title", StringComparison.Ordinal) < policyText.IndexOf("ID", StringComparison.Ordinal) &&
        !policyText.Contains("north") && !policyText.Contains("unsafe.log") && policyText.Contains("[more results omitted]") &&
        policySession.Open("c") is null, "scour policy controls columns order limit and offered IDs");
    policyOutput.GetStringBuilder().Clear();
    policyShell.Execute("1");
    Check(policyOutput.ToString() == "exact\nbody\n", "scour policy selection reads displayed row");
    foreach (var badLimit in new[] { 0, 101 })
    {
        try { _ = new ScourDisplayPolicy(badLimit, [ScourColumn.Id]); throw new Exception("accepted limit"); }
        catch (ArgumentOutOfRangeException) { }
    }
    foreach (var badColumns in new[] { Array.Empty<ScourColumn>(), new[] { ScourColumn.Id, ScourColumn.Id }, new[] { (ScourColumn)99 } })
    {
        try { _ = new ScourDisplayPolicy(1, badColumns); throw new Exception("accepted columns"); }
        catch (ArgumentException) { }
    }
    Check(true, "scour policy rejects invalid limits and columns");
    var menuSession = integrated.CreateSession();
    var menuOutput = new StringWriter();
    var menu = new Shell(menuOutput, null, new StubLookup(), records: menuSession);
    menu.Execute("scour type:log");
    Check(menuOutput.ToString().Contains("ID") && menuOutput.ToString().Contains("Title") &&
        menuOutput.ToString().Contains(" 1  a") && menuOutput.ToString().Contains(" 2  c") &&
        !menuOutput.ToString().Contains("exact\nbody"), "scour table numbers metadata without bodies");
    menuOutput.GetStringBuilder().Clear();
    menu.Execute("1");
    Check(menuOutput.ToString() == "exact\nbody\n" && menuSession.IsOpen("a"),
        "scour number performs exact read");
    menu.Execute("scour type:log");
    menuOutput.GetStringBuilder().Clear();
    menu.Execute("2");
    Check(menuOutput.ToString().Contains("[unavailable]") && !menuSession.IsOpen("c"),
        "scour number preserves read safety");
    menu.Execute("scour type:log");
    menuOutput.GetStringBuilder().Clear();
    menu.Execute("99");
    Check(menuOutput.ToString().Contains("Choose a record") && !menuOutput.ToString().Contains("Placeholder"),
        "scour invalid number returns control");
    menu.Execute("scour type:message");
    menu.Execute("help");
    menuOutput.GetStringBuilder().Clear();
    menu.Execute("1");
    Check(menuOutput.ToString().Contains("Placeholder") && !menuSession.IsOpen("b"),
        "scour menu expires after other input");
    menu.Execute("scour type:log");
    menu.Execute("scour type:message");
    menuOutput.GetStringBuilder().Clear();
    menu.Execute("1");
    Check(menuOutput.ToString() == "hidden text\n" && menuSession.IsOpen("b"),
        "new scour replaces numbered choices");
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
    shell.Execute("read b");
    Check(writer.ToString() == "hidden text\n" && session.OpenedRecords().Count == 2, "plaintext read and projection");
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
    Check(previewPaths.Count == 1 && previewPaths[0].SequenceEqual(["anchor"]),
        "legacy oracle excludes primary record paths and interactive preview requires graph projection");
    var oracleEvidence = new List<LocalEvidence[]>();
    var windowShell = new Shell(new StringWriter(), null, new StubLookup(), records: session,
        oraclePreview: (q, p) => OfflineOraclePacket.Scenario("fallback") with { Query = q },
        oracle: new OfflineOracle(), oracleGraph: (q, items) => {
            oracleEvidence.Add(items.ToArray());
            return OfflineOraclePacket.Scenario("fallback") with { Query = q };
        });
    windowShell.Execute("read a");
    windowShell.Execute("oracle");
    for (var i = 0; i < 9; i++) windowShell.Execute("help");
    windowShell.Execute("oracle");
    Check(oracleEvidence.Count == 2 && oracleEvidence[0].Any(e => e.Path == "\0record:a") &&
        oracleEvidence[1].All(e => e.Path != "\0record:a") && session.IsOpen("a"),
        "oracle read-only evidence expires after ten commands while access remains open");
    var tempDir = Path.Combine(Path.GetTempPath(), "scour-cli-" + Guid.NewGuid());
    Directory.CreateDirectory(tempDir);
    try
    {
        var searchVault = Path.Combine(tempDir, "search-vault");
        Directory.CreateDirectory(searchVault);
        var catalogFixtures = new List<RecordInput> {
            new("01", "blue.log", "log", "north", "Blue lantern in the rain.\n"),
            new("02", "signal.txt", "message", "south", "A blue lantern glows.\n"),
            new("03", "blueprint.log", "log", "north", "Red lantern; blueprints remain.\n"),
            new("p", "blueprint.txt", "note", "x", ""),
            new("b", "other.txt", "note", "x", "blue"),
            new("m", "other.txt", "blue", "x", ""),
            new("n", "blue.txt", "note", "x", ""),
            new("a", "blue.txt", "note", "x", "")
        };
        catalogFixtures.AddRange(Enumerable.Range(10, 13).Select(i =>
            new RecordInput(i.ToString(), $"batch{i}.log", "log", "north", "common token\n")));
        foreach (var fixture in catalogFixtures)
            File.WriteAllText(Path.Combine(searchVault, fixture.Id + ".md"),
                $"---\nscryer_kind: record\nid: {fixture.Id}\nname: {fixture.Name}\ntype: {fixture.Type}\nsender: {fixture.Sender}\n---\n{fixture.Payload}");
        var searchPackage = Path.Combine(tempDir, "search.sqlite");
        SqliteKnowledgePackage.Create(searchPackage, VaultCompiler.Compile(searchVault));
        var searchCatalog = VaultRecordCatalog.Load(searchPackage)!;
        var catalogSession = searchCatalog.CreateSession();
        Check(Ids(catalogSession, "\"blue lantern\"") == "01,02" &&
            Ids(catalogSession, "blue AND lantern -red") == "01,02" &&
            Ids(catalogSession, "type:message from:south") == "02" &&
            Ids(catalogSession, "*.log \"blue lantern\"") == "01",
            "production catalog phrase conjunction exclusion and field filters");
        Check(Ids(catalogSession, "blue blue") == "01,a,n,m,02,b,03,p",
            "production catalog ranking deduplicates terms and breaks ties by id");
        var limitedSession = searchCatalog.CreateSession();
        var limited = limitedSession.Search("common");
        Check(limited.Records.Count == 10 && limited.More && limitedSession.Open("20") is null &&
            limitedSession.Open(limited.Records[0].Id) == "common token\n",
            "production catalog cap offers only returned records");
        var independent = searchCatalog.CreateSession();
        Check(!independent.IsOpen(limited.Records[0].Id) && independent.Open(limited.Records[0].Id) is null &&
            limitedSession.IsOpen(limited.Records[0].Id), "production catalog offer and open state are session isolated");
        foreach (var invalid in new[] { "", "-blue", "blue OR red", "blue AND", "type:", "\"\"", "foo*", "blue\\x" })
        {
            try { catalogSession.Search(invalid); throw new Exception("production accepted " + invalid); }
            catch (ArgumentException) { }
        }
        Check(true, "production catalog rejects invalid search syntax");
        foreach (var bad in new[] {
            new RecordInput("bad id", "safe", "log", "x", "body"),
            new RecordInput("bad", "unsafe\u001bname", "log", "x", "body")
        })
        {
            try { RecordStore.FromPlaintext([bad]); throw new Exception("production accepted unsafe metadata"); }
            catch (InvalidDataException) { }
        }
        try
        {
            RecordStore.FromPlaintext([new("dup", "a", "log", "x", ""), new("dup", "b", "log", "x", "")]);
            throw new Exception("production accepted duplicate ID");
        }
        catch (InvalidDataException) { }
        Check(true, "production catalog rejects unsafe metadata and duplicate IDs");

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
        Check(process.ExitCode != 0 && !stdout.Result.Contains("hidden text") &&
            !stderr.Result.Contains("--records") && !File.Exists(Path.Combine(tempDir, "scryer-session.log")),
            "retired records option rejected before startup");

        File.WriteAllText(Path.Combine(vault, "record.md"),
            "---\nscryer_kind: record\nid: rec.one\nname: Synthetic letter\ntype: letter\nsender: North\n---\nExact payload\n");
        File.WriteAllText(Path.Combine(vault, "record-crlf.md"),
            "---\r\nscryer_kind: record\r\nid: rec.crlf\r\nname: CRLF note\r\ntype: note\r\nsender: North\r\n---\r\n\r\nline\r\n");
        File.WriteAllText(Path.Combine(vault, "invalid.md"),
            "---\nscryer_kind: record\nid: rec.invalid\nname: Invalid\ntype: letter\n---\nsecret invalid\n");
        File.WriteAllText(Path.Combine(vault, "protected.md"),
            "---\nscryer_kind: record\nid: rec.protected\nname: Protected\ntype: letter\nsender: North\npassword: test\n---\nsecret protected\n");
        var compiled = VaultCompiler.Compile(vault);
        Check(compiled.Warnings.Count(w => w.Contains("record metadata invalid")) == 2,
            "vault invalid and protected records warn");
        var packagePath = Path.Combine(tempDir, "catalog.sqlite");
        SqliteKnowledgePackage.Create(packagePath, compiled);
        var catalog = VaultRecordCatalog.Load(packagePath)!;
        var first = catalog.CreateSession();
        Check(catalog.Count == 2 && first.Open("rec.one") is null && first.OpenedRecords().Count == 0,
            "catalog requires offer and starts unopened");
        var catalogSearch = new RecordKnowledgeSearch(new SqliteKnowledgeSearch(packagePath),
            () => first.OpenedRecords().Select(r => new PrimaryRecordSource(r.Descriptor.Id,
                r.Descriptor.Name, r.Descriptor.Type, r.Payload)).ToArray());
        Check(catalogSearch.Search("payload").All(hit => !hit.Section.IsPrimaryRecord),
            "catalog unopened record excluded from dowsing candidates");
        var offer = first.Search("type:letter").Records.Single();
        Check(offer.Id == "rec.one" && offer.Name == "Synthetic letter" && offer.Type == "letter" &&
            offer.Sender == "North" && first.Open("rec.one") == "Exact payload\n",
            "catalog exact authored metadata and body");
        Check(catalogSearch.Search("payload").Any(hit => hit.Section.IsPrimaryRecord && hit.Section.Text == "Exact payload\n"),
            "catalog opened record enters dowsing as primary source");
        first.Search("type:note");
        Check(first.Open("rec.crlf") == "\r\nline\r\n", "catalog preserves CRLF and leading blank lines");
        var crlfOutput = new StringWriter();
        var crlfShell = new Shell(crlfOutput, null, new StubLookup(), records: catalog.CreateSession());
        crlfShell.Execute("scour type:note");
        crlfOutput.GetStringBuilder().Clear();
        crlfShell.Execute("read rec.crlf");
        Check(crlfOutput.ToString() == "\r\nline\r\n", "shell displays catalog CRLF without added characters");
        var bareCrSession = RecordStore.FromPlaintext([new("bare-cr", "note", "note", "North", "a\rb")]).CreateSession();
        var bareCrShell = new Shell(new StringWriter(), null, new StubLookup(), records: bareCrSession);
        bareCrShell.Execute("scour type:note");
        bareCrShell.Execute("read bare-cr");
        Check(!bareCrSession.IsOpen("bare-cr"), "shell rejects bare carriage return before open");
        Check(catalog.CreateSession().Open("rec.one") is null && catalog.CreateSession().OpenedRecords().Count == 0,
            "catalog new session isolated");
        Check(compiled.Documents.All(d => !d.Markdown.Contains("Exact payload")) &&
            compiled.Sections.All(s => !s.Text.Contains("Exact payload") && s.RecordId != "rec.one") &&
            (compiled.Relationships ?? []).All(e => e.SubjectId != "rec.one" && e.ObjectId != "rec.one"),
            "catalog record excluded from knowledge and graph");
        var host = new ProcessStartInfo("dotnet") { WorkingDirectory = tempDir, RedirectStandardInput = true,
            RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        host.ArgumentList.Add(typeof(Shell).Assembly.Location);
        host.ArgumentList.Add("--knowledge");
        host.ArgumentList.Add(packagePath);
        using var hostProcess = Process.Start(host)!;
        hostProcess.StandardInput.Write("read rec.one\nscour type:letter\nread rec.one\nexit\n");
        hostProcess.StandardInput.Close();
        var hostOut = hostProcess.StandardOutput.ReadToEndAsync();
        var hostErr = hostProcess.StandardError.ReadToEndAsync();
        hostProcess.WaitForExit();
        Check(hostProcess.ExitCode == 0 && hostOut.Result.Contains("unavailable") &&
            hostOut.Result.Contains("Synthetic letter") && hostOut.Result.Contains("Exact payload\n") &&
            !hostOut.Result.Contains("secret invalid") && !hostOut.Result.Contains("secret protected"),
            "host loads packaged catalog and reads only offered record");
        var vaultHost = new ProcessStartInfo("dotnet") { WorkingDirectory = tempDir, RedirectStandardInput = true,
            RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        vaultHost.ArgumentList.Add(typeof(Shell).Assembly.Location);
        vaultHost.ArgumentList.Add("--vault");
        vaultHost.ArgumentList.Add(vault);
        vaultHost.ArgumentList.Add("--session-log");
        using var vaultProcess = Process.Start(vaultHost)!;
        vaultProcess.StandardInput.Write("scour type:letter\nread rec.one\nexit\n");
        vaultProcess.StandardInput.Close();
        var vaultOut = vaultProcess.StandardOutput.ReadToEndAsync();
        var vaultErr = vaultProcess.StandardError.ReadToEndAsync();
        vaultProcess.WaitForExit();
        Check(vaultProcess.ExitCode == 0 && vaultOut.Result.Contains("Exact payload\n") && vaultErr.Result.Length == 0 &&
            !File.ReadAllText(Path.Combine(tempDir, "scryer-session.log")).Contains("read rec.one"),
            "host compiles vault records and redacts read input");
        var conflict = new ProcessStartInfo("dotnet") { WorkingDirectory = tempDir, RedirectStandardInput = true,
            RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        conflict.ArgumentList.Add(typeof(Shell).Assembly.Location);
        foreach (var arg in new[] { "--knowledge", packagePath, "--records", path }) conflict.ArgumentList.Add(arg);
        using var conflictProcess = Process.Start(conflict)!;
        conflictProcess.StandardInput.Close();
        var conflictOut = conflictProcess.StandardOutput.ReadToEndAsync();
        var conflictErr = conflictProcess.StandardError.ReadToEndAsync();
        conflictProcess.WaitForExit();
        Check(conflictProcess.ExitCode != 0 && !conflictErr.Result.Contains("--records") &&
            !conflictOut.Result.Contains("online"), "retired records option rejected with populated catalog");
        using (var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={packagePath};Pooling=False"))
        {
            db.Open();
            using var cmd = db.CreateCommand();
            cmd.CommandText = "INSERT INTO scryer_records VALUES ('REC.ONE','Duplicate','letter','North','body');";
            cmd.ExecuteNonQuery();
        }
        try { VaultRecordCatalog.Load(packagePath); throw new Exception("accepted ambiguous catalog IDs"); }
        catch (ScryException) { }
        Check(true, "catalog case-insensitive duplicate IDs fail closed");
        using (var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={packagePath};Pooling=False"))
        {
            db.Open();
            using var cmd = db.CreateCommand();
            cmd.CommandText = "DELETE FROM scryer_records WHERE id = 'REC.ONE';";
            cmd.ExecuteNonQuery();
        }
        using (var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={packagePath};Pooling=False"))
        {
            db.Open();
            using var cmd = db.CreateCommand();
            cmd.CommandText = "DROP TABLE scryer_records;";
            cmd.ExecuteNonQuery();
        }
        try { VaultRecordCatalog.Load(packagePath); throw new Exception("accepted incomplete catalog"); }
        catch (ScryException) { }
        Check(true, "incomplete catalog fails closed");
        using (var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={packagePath};Pooling=False"))
        {
            db.Open();
            using var cmd = db.CreateCommand();
            cmd.CommandText = "DROP TABLE scryer_record_catalog;";
            cmd.ExecuteNonQuery();
        }
        Check(VaultRecordCatalog.Load(packagePath) is null, "legacy v5 does not infer records from knowledge");
        foreach (var version in new[] { 1, 2, 3, 4 })
        {
            var legacyPath = Path.Combine(tempDir, $"legacy-{version}.sqlite");
            using (var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={legacyPath};Pooling=False"))
            {
                db.Open();
                using var cmd = db.CreateCommand();
                cmd.CommandText = $"PRAGMA user_version = {version}";
                cmd.ExecuteNonQuery();
            }
            Check(VaultRecordCatalog.Load(legacyPath) is null, $"legacy v{version} catalog lookup returns none");
        }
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
    public IReadOnlyList<SessionExchange> History { get; private set; } = [];
    public string Oracle(OfflineOraclePacket.Packet packet) => "offline";
    public string Oracle(OfflineOraclePacket.Packet packet, IReadOnlyList<SessionExchange> history)
    { History = history; return Oracle(packet); }
}
