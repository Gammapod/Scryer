using Scryer;

// Named invariants: direct commands bypass parsing; inferred commands are traced;
// lookup receives only the task; failures return control; speculation needs a subject.
var checks = 0;
void Check(bool condition, string name)
{
    checks++;
    if (!condition) throw new Exception($"FAIL: {name}");
    Console.WriteLine($"PASS: {name}");
}

var output = new StringWriter();
var parser = new RecordingParser();
var lookup = new RecordingLookup();
var shell = new Shell(output, parser, lookup);
shell.Execute("help");
Check(parser.Calls == 0 && output.ToString().Contains("> help"), "direct help bypasses parser");
output.GetStringBuilder().Clear();
shell.Execute("hellp");
Check(parser.Calls == 1 && output.ToString().Contains("> parse \"hellp\"") &&
    output.ToString().Contains("  > help"), "inferred command is nested");
output.GetStringBuilder().Clear();
shell.Execute("what is a lipend");
Check(lookup.Task == "what is a lipend" && output.ToString().Contains("  > scry"),
    "lookup receives validated inquiry");
var profileShell = new Shell(new StringWriter(), parser, lookup);
profileShell.Execute("scry lipend");
var shallowSelected = !lookup.Deep;
profileShell.Execute("scry --deep lipend");
Check(shallowSelected && lookup.Deep, "SW-01 direct and deep command profiles");
output.GetStringBuilder().Clear();
shell.Execute("scry --bad foo");
Check(output.ToString().Contains("Unknown option") && parser.Calls == 2,
    "invalid explicit option is not reinterpreted");
output.GetStringBuilder().Clear();
shell.Execute("nonsense");
Check(output.ToString().Contains("Could not determine"), "indeterminate input returns control");
output.GetStringBuilder().Clear();
shell.Execute("speculate");
Check(output.ToString().Contains("Noncanonical") && output.ToString().Contains("what is a lipend"),
    "speculation uses active inquiry and is labeled");
output.GetStringBuilder().Clear();
new Shell(output, parser, lookup).Execute("speculate");
Check(output.ToString().Contains("No active inquiry"), "speculation requires active inquiry");
Check(!shell.Execute("exit"), "exit ends session");
output.GetStringBuilder().Clear();
var unavailable = new Shell(output, new OpenRouterParser("", new HttpClient(new FakeHandler())), lookup);
unavailable.Execute("hellp");
Check(output.ToString().Contains("OPENROUTER_API_KEY"), "missing provider key returns actionable error");
var handler = new FakeHandler();
var live = new OpenRouterParser("test-key", new HttpClient(handler));
var proposed = live.Parse("hellp");
Check(proposed?.Name == "help" && handler.Body.Contains("openrouter/free") &&
    handler.Body.Contains("hellp") && !handler.Body.Contains("past transcript"),
    "provider receives current input and free-only routing");
output.GetStringBuilder().Clear();
new Shell(output, live, lookup).Execute("hellp");
Check(output.ToString().Contains("  > help"), "provider proposal runs through dispatcher");
var fixtureDir = Path.Combine("tests", "fixtures", "knowledge");
var exampleCorpus = VaultCompiler.Compile("Contents");
Check(exampleCorpus.Documents.Count == 2 && exampleCorpus.Warnings.Count == 0 &&
    exampleCorpus.Sections.Any(s => s.Aliases.Contains("Lipend")) &&
    exampleCorpus.Sections.Any(s => s.Links.Contains("Lipends")),
    "example corpus compiles with aliases and authored links");
var cliTestDir = Path.Combine(Path.GetTempPath(), $"scryer-cli-{Guid.NewGuid():N}");
Directory.CreateDirectory(cliTestDir);
try
{
    var cliVault = Path.Combine(cliTestDir, "vault");
    Directory.CreateDirectory(cliVault);
    File.WriteAllText(Path.Combine(cliVault, "one.md"), "# Star\nA quasar.");
    var cliPackage = Path.Combine(cliTestDir, "test.sqlite");
    var compileCli = CliProcess.Run("--compile-vault", cliVault, cliPackage);
    Check(compileCli.ExitCode == 0 && compileCli.Output.Contains("INCLUDED: one.md") &&
        !compileCli.Output.Contains("SCRY >") && File.Exists(cliPackage),
        "CLI-01 vault compilation runs without starting an interactive session");
    var inspectCli = CliProcess.Run("--inspect-sqlite", cliPackage, "quasar");
    Check(inspectCli.ExitCode == 0 && inspectCli.Output.Contains("one.md") &&
        !inspectCli.Output.Contains("A quasar") && !inspectCli.Output.Contains("SCRY >"),
        "CLI-02 SQLite inspection reports matching metadata without raw text or a shell");
    var badCli = CliProcess.Run("--inspect-sqlite", Path.Combine(cliTestDir, "missing.sqlite"), "quasar");
    Check(badCli.ExitCode != 0 && badCli.Error.Contains("package") && !badCli.Output.Contains("SCRY >"),
        "CLI-03 missing package fails inspection without starting a shell");
    var legacyInspect = CliProcess.Run("--inspect-search", "lipend");
    Check(legacyInspect.ExitCode != 0 && !legacyInspect.Output.Contains("SCRY >"),
        "CLI-04 retired in-memory inspection does not start a shell");
    var legacyCompile = CliProcess.Run("--compile-sqlite", Path.Combine(cliTestDir, "legacy.sqlite"));
    Check(legacyCompile.ExitCode != 0 && !File.Exists(Path.Combine(cliTestDir, "legacy.sqlite")),
        "CLI-06 retired selected-section compiler does not create a package");
    var interactiveCli = CliProcess.Run("--vault", cliVault);
    Check(interactiveCli.ExitCode == 0 && interactiveCli.Output.Contains("Compiled 1 Markdown files") &&
        interactiveCli.Output.Contains("SCRY >"),
        "CLI-05 interactive options still start the shell with a compiled vault");
    var localCli = CliProcess.Run("--vault", cliVault, "--ollama-decision", "tev1:0.8b");
    Check(localCli.ExitCode == 0 && localCli.Output.Contains("Intent parser: local Ollama (tev1:0.8b)") &&
        localCli.Output.Contains("scry composition still uses OpenRouter"),
        "CLI-07 Ollama selection is explicit and independent of composition");
    var cloudCli = CliProcess.Run("--ollama-decision", "clef:cloud");
    Check(cloudCli.ExitCode != 0 && !cloudCli.Output.Contains("SCRY >"),
        "CLI-08 local decision option rejects Ollama cloud models");
}
finally { Directory.Delete(cliTestDir, true); }
var fixtureCompilation = VaultCompiler.Compile(fixtureDir);
Check(fixtureCompilation.Documents.Count == 3 && fixtureCompilation.Warnings.Count >= 2,
    "vault compiler retains files with missing and duplicate IDs and reports them");
Check(fixtureCompilation.Sections.Any(s => s.Links.Contains("Field") && s.Aliases.Contains("Lipends")),
    "vault compiler retains aliases and authored links");
var lipendSections = new KnowledgeSection[] {
    new("test.moth", "Coastal Wildlife", "Lantern Moths (Lipends)", "Lipends visit lanterns.", "moth.md", ["Lipends"], []),
    new("test.field", "Coastal Meadow", "Overview", "Lipends shelter in grasses.", "field.md", [], [])
};
var lipendCorpus = new VaultCompilation([], lipendSections, []);
var composer = new RecordingComposer();
var realLookup = new ScryLookup(new ScriptedKnowledgeSearch(lipendSections), composer);
var trace = new List<string>();
var answer = realLookup.Lookup("what is a lipend", false, trace.Add);
Check(answer == "A concise answer." && composer.Inquiry == "what is a lipend" &&
    composer.Evidence.Count > 0 && composer.Evidence.Count <= 3 &&
    trace.Count == 4 && trace[0] == "state=search" &&
    trace[1].StartsWith("state=assess candidates=") &&
    trace[2].StartsWith("state=compose prompt=scry-shallow") &&
    trace[3] == "state=validate" &&
    !trace.Any(line => composer.Evidence.Any(item => line.Contains(item.Text))),
    "F-04 K-05 K-13: shallow composition receives bounded selected evidence");
composer.Calls = 0;
trace.Clear();
answer = realLookup.Lookup("what is a dragon", false, trace.Add);
Check(composer.Calls == 0 && answer.Contains("experimental corpus"),
    "F-07 K-13: no match does not invoke composition or claim nonexistence");
Check(trace.Count == 2 && trace[0] == "state=search" &&
    trace[1].StartsWith("state=assess candidates=0"),
    "SW-05 no-match trace");
trace.Clear();
realLookup.Lookup("what is a lipend", true, trace.Add);
var deepOnMany = composer.Deep && trace.Any(t => t.Contains("prompt=scry-deep"));
trace.Clear();
realLookup.Lookup("what is a lantern moth", false, trace.Add);
Check(deepOnMany && !composer.Deep && trace.Any(t => t.Contains("prompt=scry-shallow")),
    "SW-01 profile is independent of matches");
var rejectedCompilation = new ScryLookup(new FailingKnowledgeSearch(), composer);
trace.Clear();
var failedCompilation = false;
try { rejectedCompilation.Lookup("lipend", false, trace.Add); }
catch (ScryException) { failedCompilation = true; }
Check(failedCompilation && trace.Count == 0, "SW-02 search validation failure stops workflow");
var contractSearch = new RecordingKnowledgeSearch(lipendSections[0]);
var contractComposer = new RecordingComposer();
new ScryLookup(contractSearch, contractComposer).Lookup("contract inquiry", false);
Check(contractSearch.Inquiry == "contract inquiry" && contractComposer.Evidence.Count == 1 &&
    contractComposer.Evidence[0] == new CompositionEvidence(lipendSections[0].Title, lipendSections[0].Heading, lipendSections[0].Text),
    "SW-09 workflow consumes knowledge search through an implementation-independent contract");
var secretSection = new KnowledgeSection("PRIVATE_RECORD_ID", "Public title", "Public heading", "Permitted evidence text.",
    "PRIVATE_SOURCE_PATH", ["PRIVATE_ALIAS"], ["PRIVATE_LINK"], "PRIVATE_FRONTMATTER");
var evidenceBoundaryComposer = new RecordingComposer();
new ScryLookup(new SensitiveKnowledgeSearch(secretSection), evidenceBoundaryComposer).Lookup("public inquiry", false);
Check(evidenceBoundaryComposer.Evidence.SequenceEqual([new CompositionEvidence("Public title", "Public heading", "Permitted evidence text.")]) &&
    typeof(CompositionEvidence).GetProperties().Select(p => p.Name).Order().SequenceEqual(new[] { "Heading", "Text", "Title" }),
    "EVID-01 composer receives only projected evidence fields");
composer.Reply = composer.Evidence[0].Text;
answer = realLookup.Lookup("what is a lipend", false, _ => { });
Check(!answer.Contains(composer.Reply) && answer.Contains("could not"),
    "K-10: reject direct complete evidence reproduction");
output.GetStringBuilder().Clear();
var failureShell = new Shell(output, parser, new ScryLookup(new ScriptedKnowledgeSearch(lipendSections), new FailingComposer()));
var returnedControl = failureShell.Execute("scry lipend");
failureShell.Execute("help");
Check(returnedControl && output.ToString().Contains("unavailable") &&
    output.ToString().Contains("> help") && !output.ToString().Contains("state=validate") &&
    !output.ToString().Contains(lipendSections[0].Text),
    "SW-06 provider failure returns control");
var compositionHandler = new CompositionHandler();
var openRouterComposer = new OpenRouterComposer("test-key", new HttpClient(compositionHandler));
var directEvidence = new CompositionEvidence(lipendSections[0].Title, lipendSections[0].Heading, lipendSections[0].Text);
Check(openRouterComposer.Compose("what is a lipend", false, [directEvidence]) == "A moth." &&
    compositionHandler.Body.Contains("openrouter/free") && compositionHandler.Body.Contains("what is a lipend") &&
    !compositionHandler.Body.Contains("past transcript"),
    "A-07 K-05: composition sends bounded task and evidence via free router");
using (var requestJson = System.Text.Json.JsonDocument.Parse(compositionHandler.Body))
{
    var instructions = requestJson.RootElement.GetProperty("messages")[0].GetProperty("content").GetString()!;
    Check(instructions.Contains(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "prompts", "scry-shallow.md"))) &&
        instructions.Contains(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "prompts", "contract.md"))) &&
        !instructions.Contains(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "prompts", "scry-deep.md"))),
    "shallow composition selects its prompt");
}
openRouterComposer.Compose("lipend", true, [directEvidence]);
using (var requestJson = System.Text.Json.JsonDocument.Parse(compositionHandler.Body))
{
    var instructions = requestJson.RootElement.GetProperty("messages")[0].GetProperty("content").GetString()!;
    Check(instructions.Contains(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "prompts", "scry-deep.md"))) &&
        instructions.Contains(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "prompts", "contract.md"))) &&
        !instructions.Contains(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "prompts", "scry-shallow.md"))),
    "deep composition selects its prompt");
}
compositionHandler.Response = """{"choices":[{"message":{"content":"{\"entry\":\"bad\",\"evidence_ids\":[99]}"}}]}""";
var invalidRejected = false;
try { openRouterComposer.Compose("lipend", false, [directEvidence]); }
catch (ScryException) { invalidRejected = true; }
Check(invalidRejected, "V-17: fabricated evidence identifiers rejected");
var diagnostics = new StringWriter();
compositionHandler.Response = """{"model":"test/model","choices":[{"finish_reason":"length","message":{"content":null}}]}""";
var diagnosticComposer = new OpenRouterComposer("secret-key", new HttpClient(compositionHandler), diagnostics);
string? truncatedError = null;
try { diagnosticComposer.Compose("lipend", false, [directEvidence]); }
catch (ScryException e) { truncatedError = e.Message; }
Check(diagnostics.ToString().Contains("\"finish_reason\":\"length\"") &&
    truncatedError is not null && truncatedError.Contains("token limit") &&
    !diagnostics.ToString().Contains("secret-key"),
    "truncated model response reports token limit with opt-in diagnostics");
Check(compositionHandler.Body.Contains("\"max_tokens\":2048"),
    "composition allows room for model reasoning and final output");
var defaultDiagnostics = new StringWriter();
var oldError = Console.Error;
Console.SetError(defaultDiagnostics);
try { openRouterComposer.Compose("lipend", false, [directEvidence]); }
catch (ScryException) { }
finally { Console.SetError(oldError); }
Check(defaultDiagnostics.ToString().Length == 0, "provider response is not logged by default");
var evidenceHandler = new CompositionHandler();
new ScryLookup(new SensitiveKnowledgeSearch(secretSection),
    new OpenRouterComposer("test-key", new HttpClient(evidenceHandler))).Lookup("public inquiry", false);
using (var requestJson = System.Text.Json.JsonDocument.Parse(evidenceHandler.Body))
using (var taskJson = System.Text.Json.JsonDocument.Parse(requestJson.RootElement.GetProperty("messages")[1].GetProperty("content").GetString()!))
{
    var item = taskJson.RootElement.GetProperty("evidence")[0];
    Check(item.EnumerateObject().Select(p => p.Name).Order().SequenceEqual(new[] { "heading", "id", "text", "title" }) &&
        item.GetProperty("title").GetString() == "Public title" &&
        item.GetProperty("heading").GetString() == "Public heading" &&
        item.GetProperty("text").GetString() == "Permitted evidence text." &&
        !evidenceHandler.Body.Contains("PRIVATE_") && !evidenceHandler.Body.Contains("987654321"),
        "EVID-01 serialized composition excludes retrieval-only metadata");
}
var packagePath = Path.Combine(Path.GetTempPath(), $"scryer-test-{Guid.NewGuid():N}.sqlite");
try
{
    SqliteKnowledgePackage.Create(packagePath, lipendCorpus);
    var sqliteHits = SqliteKnowledgePackage.Search(packagePath, "what is a lipend?");
    Check(sqliteHits.Count > 0 && sqliteHits.Any(h => h.Heading == "Lantern Moths (Lipends)"),
        "SQLite package indexes selected headings and handles plural terms");
    Check(SqliteKnowledgePackage.Search(packagePath, "zxqnonexistent").Count == 0 &&
        SqliteKnowledgePackage.Search(packagePath, "what is a").Count == 0,
        "SQLite search handles no matches and stop words");
    Check(SqliteKnowledgePackage.Search(packagePath, "\"*()").Count == 0 &&
        SqliteKnowledgePackage.Search(packagePath, "\"lipend*").Count > 0,
        "SQLite search handles FTS punctuation as ordinary input");
    var refusedOverwrite = false;
    try { SqliteKnowledgePackage.Create(packagePath, lipendCorpus); }
    catch (IOException) { refusedOverwrite = true; }
    Check(refusedOverwrite && SqliteKnowledgePackage.Search(packagePath, "lipend").Count > 0,
        "SQLite compilation never overwrites a package");
    Check(SqliteKnowledgePackage.Search(packagePath, "lanterns").Any(h => h.Heading == "Lantern Moths (Lipends)"),
        "SQLite search finds distinctive body terms");
}
finally
{
    if (File.Exists(packagePath)) File.Delete(packagePath);
}
var vaultDir = Path.Combine(Path.GetTempPath(), $"scryer-vault-{Guid.NewGuid():N}");
Directory.CreateDirectory(vaultDir);
try
{
    Directory.CreateDirectory(Path.Combine(vaultDir, "nested"));
    var note = "---\nid: sample.one\naliases: [Star Folk]\ntags: [celestial]\n---\nPreamble word.\n# Galaxy\n```md\n# Not a heading\n```\n## Stars\nAstronomical zebras.\n";
    File.WriteAllText(Path.Combine(vaultDir, "nested", "one.md"), note);
    File.WriteAllText(Path.Combine(vaultDir, "no-id.MD"), "Plain unheaded quasar.");
    File.WriteAllText(Path.Combine(vaultDir, "bad.md"), "---\nid: [broken\n---\n# Broken\nUnusual nebula.");
    File.WriteAllText(Path.Combine(vaultDir, "duplicate.md"), "---\nid: sample.one\n---\n# Duplicate\nA star.");
    File.WriteAllText(Path.Combine(vaultDir, "ignored.txt"), "Not Markdown");
    var vault = VaultCompiler.Compile(vaultDir);
    Check(vault.Documents.Count == 4 && vault.Documents.Single(d => d.Path == "nested/one.md").Markdown == note,
        "vault compiler includes nested Markdown and preserves complete source");
    Check(vault.Warnings.Any(w => w.Contains("duplicate id")) &&
        vault.Warnings.Any(w => w.Contains("invalid YAML")) &&
        vault.Warnings.Any(w => w.Contains("provisional path")),
        "vault compiler reports duplicate, malformed and missing IDs without dropping files");
    Check(!vault.Sections.Any(s => s.Heading.Contains("Not a heading")) &&
        vault.Sections.Any(s => s.Heading == "(preamble)" && s.Text.Contains("Preamble word")),
        "vault compiler preserves preambles and ignores headings in fenced code");
    var dbPath = Path.Combine(vaultDir, "package.sqlite");
    SqliteKnowledgePackage.Create(dbPath, vault);
    Check(SqliteKnowledgePackage.Search(dbPath, "quasar").Count > 0 &&
        SqliteKnowledgePackage.Search(dbPath, "zebras").Count > 0 &&
        SqliteKnowledgePackage.Search(dbPath, "celestial").Count > 0,
        "vault package searches unheaded text, sections and frontmatter");
    var aliasHits = SqliteKnowledgePackage.Search(dbPath, "zebras Star Folk");
    Check(aliasHits.Any(h => h.Heading == "Stars") && !aliasHits.Any(h => h.Heading == "Galaxy"),
        "SQLite filters alias-only sibling sections when a section directly matches");
    Check(SqliteKnowledgePackage.Search(dbPath, "what are they like quasar").All(h => h.Path == "no-id.MD"),
        "SQLite ignores common question words when ranking candidates");
    Check(SqliteKnowledgePackage.Search(dbPath, "celestial").Count > 0,
        "SQLite falls back to searchable frontmatter when no content matches");
    using var db = new Microsoft.Data.Sqlite.SqliteConnection(
        new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = dbPath, Pooling = false }.ToString());
    db.Open();
    using var cmd = db.CreateCommand();
    cmd.CommandText = "SELECT markdown FROM documents WHERE source_path = 'nested/one.md'";
    Check((string?)cmd.ExecuteScalar() == note, "vault package retains the original Markdown and frontmatter");
    var packageComposer = new RecordingComposer();
    var packageLookup = new ScryLookup(new SqliteKnowledgeSearch(dbPath), packageComposer);
    var packageTrace = new List<string>();
    var packageAnswer = packageLookup.Lookup("astronomical zebras", true, packageTrace.Add);
    Check(packageAnswer == "A concise answer." && packageComposer.Deep &&
        packageComposer.Evidence.Count is > 0 and <= 3 &&
        packageComposer.Evidence[0].Text.Contains("Astronomical zebras") &&
        !packageTrace.Any(t => t.Contains("Astronomical zebras")),
        "SW-07 SQLite scry composes from ranked bounded package evidence");
    packageComposer.Calls = 0;
    packageAnswer = packageLookup.Lookup("zxqnonexistent", false);
    Check(packageComposer.Calls == 0 && packageAnswer.Contains("No matching"),
        "SW-07 SQLite no-match skips composition");
    var missingOutput = new StringWriter();
    var missingShell = new Shell(missingOutput, parser, new ScryLookup(new SqliteKnowledgeSearch(dbPath + ".missing"), packageComposer));
    Check(missingShell.Execute("scry anything") && missingShell.Execute("help") &&
        missingOutput.ToString().Contains("package") && packageComposer.Calls == 0,
        "SW-08 missing package returns control without composition");
    var invalidPath = Path.Combine(vaultDir, "invalid.sqlite");
    File.WriteAllText(invalidPath, "not a database");
    var invalidOutput = new StringWriter();
    new Shell(invalidOutput, parser, new ScryLookup(new SqliteKnowledgeSearch(invalidPath), packageComposer)).Execute("scry what is a");
    Check(invalidOutput.ToString().Contains("package") && packageComposer.Calls == 0,
        "SW-08 incompatible package fails even for stopword-only inquiry");
}
finally
{
    Directory.Delete(vaultDir, true);
}
var terminalCapture = new StringWriter();
var logCapture = new StringWriter();
var logWriter = new SessionLogWriter(terminalCapture, logCapture);
logWriter.Write("SCRY > ");
logWriter.RecordInput("scry quasar");
logWriter.WriteLine("> scry quasar");
Check(terminalCapture.ToString() == $"SCRY > > scry quasar{Environment.NewLine}" &&
    logCapture.ToString() == $"SCRY > scry quasar{Environment.NewLine}> scry quasar{Environment.NewLine}",
    "session log records user input and shell output without echoing input twice");
var hostedOutput = new StringWriter();
var hostedParser = new RecordingParser();
var hostedLookup = new RecordingLookup();
new InteractiveSession(new StringReader("help\nscry lipend\nexit\nhelp\n"), hostedOutput,
    new Shell(hostedOutput, hostedParser, hostedLookup)).Run();
Check(hostedParser.Calls == 0 && hostedLookup.Task == "lipend" &&
    hostedOutput.ToString().Split("Commands:").Length == 2,
    "HOST-01 interactive host routes explicit commands and stops at exit");
var leaseRoot = Path.Combine(Path.GetTempPath(), $"scryer-lease-{Guid.NewGuid():N}");
Directory.CreateDirectory(leaseRoot);
try
{
    var leaseVault = Path.Combine(leaseRoot, "vault");
    Directory.CreateDirectory(leaseVault);
    File.WriteAllText(Path.Combine(leaseVault, "note.md"), "# Star\nA quasar.");
    string leasePath;
    using (var lease = KnowledgePackageLease.Compile(leaseVault, leaseRoot))
    {
        leasePath = lease.Path;
        Check(File.Exists(leasePath) && SqliteKnowledgePackage.Search(leasePath, "quasar").Count > 0,
            "HOST-02 compiled session package is searchable");
    }
    Check(!File.Exists(leasePath), "HOST-02 owned session package is removed on disposal");
    var existingPackage = Path.Combine(leaseRoot, "existing.sqlite");
    File.WriteAllText(existingPackage, "preserve");
    using (KnowledgePackageLease.UseExisting(existingPackage)) { }
    Check(File.ReadAllText(existingPackage) == "preserve", "HOST-03 external packages are never deleted");
}
finally { Directory.Delete(leaseRoot, true); }
var decisionHandler = new DecisionHandler();
var decisionParser = new OpenRouterDecisionParser("test-key", new HttpClient(decisionHandler), "example/model:free");
var decisionRequest = decisionParser.Parse("What is a Lipend?");
Check(decisionRequest == new CommandRequest("scry", "What is a Lipend?") &&
    decisionHandler.Uri == "https://openrouter.ai/api/alpha/decisions" &&
    decisionHandler.Body.Contains("\"type\":\"choice\"") && decisionHandler.Body.Contains("example/model:free"),
    "DP-01 decision selects intent and preserves inquiry without inventing arguments");
decisionHandler.Response = """{"answers":{"intent":{"type":"refusal"}}}""";
Check(decisionParser.Parse("anything") is null, "DP-02 refusal does not dispatch");
decisionHandler.Response = """{"answers":{"intent":{"type":"choice","choice":"exit"}}}""";
Check(decisionParser.Parse("anything") is null, "DP-02 unrecognized decision does not dispatch");
var paidRejected = false;
try { _ = new OpenRouterDecisionParser("test-key", new HttpClient(decisionHandler), "example/paid"); }
catch (ArgumentException) { paidRejected = true; }
Check(paidRejected, "DP-03 experimental decision adapter rejects paid models");
decisionHandler.Response = """{"answers":{"intent":{"type":"choice","choice":"scry"}}}""";
Check(decisionParser.Parse("--deep lipend")?.Argument == "\"--deep lipend\"",
    "DP-01 decision output cannot turn an inquiry into a shell option");
decisionHandler.Response = "{}";
var invalidDecision = false;
try { decisionParser.Parse("anything"); }
catch (ParserUnavailableException) { invalidDecision = true; }
Check(invalidDecision, "DP-02 malformed decision response returns a safe parser error");
var ollamaHandler = new DecisionHandler();
var localParser = new OllamaDecisionParser(new HttpClient(ollamaHandler), "tev1:0.8b");
Check(localParser.Parse("What is a Lipend?") == new CommandRequest("scry", "What is a Lipend?") &&
    ollamaHandler.Uri == "http://127.0.0.1:11434/v1/systemone" &&
    ollamaHandler.Body.Contains("\"model\":\"tev1:0.8b\"") && localParser.LastModel == "tev1:0.8b",
    "OL-01 local decision selects intent and preserves inquiry");
Check(localParser.Parse("--deep lipend")?.Argument == "\"--deep lipend\"",
    "OL-02 decision inquiry cannot become a shell option");
ollamaHandler.Response = """{"answers":{"intent":{"type":"choice","choice":"exit"}}}""";
Check(localParser.Parse("anything") is null, "OL-03 unsupported decision is not dispatched");
ollamaHandler.Response = """{"answers":{"intent":{"type":"refusal"}}}""";
Check(localParser.Parse("anything") is null, "OL-03 decision refusal is not dispatched");
ollamaHandler.Response = "{}";
var invalidLocalDecision = false;
try { localParser.Parse("anything"); } catch (ParserUnavailableException) { invalidLocalDecision = true; }
Check(invalidLocalDecision, "OL-04 malformed decision returns a safe error");
ollamaHandler.StatusCode = System.Net.HttpStatusCode.NotFound;
var missingLocalModel = false;
try { localParser.Parse("anything"); }
catch (ParserUnavailableException e) { missingLocalModel = e.Message.Contains("model or API not found"); }
Check(missingLocalModel, "OL-04 missing Ollama model or API returns actionable error");
var unavailableLocal = new Shell(new StringWriter(), new OllamaDecisionParser(
    new HttpClient(new UnavailableHandler()), "tev1:0.8b"), new StubLookup());
Check(unavailableLocal.Execute("what is a lipend") && unavailableLocal.Execute("help"),
    "OL-04 unavailable Ollama returns control without remote fallback");
var modelTrace = new StringWriter();
new Shell(modelTrace, new ModelReportingParser(), new StubLookup()).Execute("anything");
Check(modelTrace.ToString().Contains("[model: test/adapter]"),
    "A-07 parser model trace works through an adapter-independent contract");
Console.WriteLine($"{checks} checks passed.");

static class CliProcess
{
    public static (int ExitCode, string Output, string Error) Run(params string[] arguments)
    {
        var info = new System.Diagnostics.ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            UseShellExecute = false
        };
        info.ArgumentList.Add(typeof(Shell).Assembly.Location);
        foreach (var argument in arguments) info.ArgumentList.Add(argument);
        using var process = System.Diagnostics.Process.Start(info)!;
        process.StandardInput.Close();
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        process.WaitForExit();
        return (process.ExitCode, output.GetAwaiter().GetResult(), error.GetAwaiter().GetResult());
    }
}

sealed class RecordingParser : IIntentParser
{
    public int Calls { get; private set; }
    public CommandRequest? Parse(string input)
    {
        Calls++;
        return input switch
        {
            "hellp" => new("help", ""),
            "what is a lipend" => new("scry", input),
            _ => null
        };
    }
}

sealed class RecordingLookup : ILookup
{
    public string? Task { get; private set; }
    public bool Deep { get; private set; }
    public string Lookup(string inquiry, bool deep)
    {
        Task = inquiry;
        Deep = deep;
        return "[Test lookup]";
    }
}

sealed class RecordingKnowledgeSearch(KnowledgeSection section) : IKnowledgeSearch
{
    public string? Inquiry { get; private set; }
    public IReadOnlyList<SearchHit> Search(string inquiry)
    {
        Inquiry = inquiry;
        return [new(section, 1, [])];
    }
}

sealed class SensitiveKnowledgeSearch(KnowledgeSection section) : IKnowledgeSearch
{
    public IReadOnlyList<SearchHit> Search(string inquiry) => [new(section, 987654321, ["PRIVATE_REASON"])];
}

sealed class ScriptedKnowledgeSearch(IReadOnlyList<KnowledgeSection> sections) : IKnowledgeSearch
{
    public IReadOnlyList<SearchHit> Search(string inquiry)
    {
        if (inquiry.Contains("dragon", StringComparison.OrdinalIgnoreCase)) return [];
        var matches = inquiry.Contains("lantern", StringComparison.OrdinalIgnoreCase) ? sections.Take(1) : sections;
        return matches.Select(s => new SearchHit(s, 1, [])).ToArray();
    }
}

sealed class FailingKnowledgeSearch : IKnowledgeSearch
{
    public void Validate() => throw new ScryException("Knowledge compilation failed.");
    public IReadOnlyList<SearchHit> Search(string inquiry) => throw new InvalidOperationException();
}

sealed class FakeHandler : HttpMessageHandler
{
    public string Body { get; private set; } = "";
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        Body = await request.Content!.ReadAsStringAsync(token);
        return new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.OK)
        {
            Content = new StringContent("""{"model":"test/free","choices":[{"message":{"content":"{\"command\":\"help\",\"argument\":\"\"}"}}]}""")
        };
    }
}

sealed class RecordingComposer : IEntryComposer
{
    public string? Inquiry { get; private set; }
    public bool Deep { get; private set; }
    public IReadOnlyList<CompositionEvidence> Evidence { get; private set; } = [];
    public int Calls { get; set; }
    public string Reply { get; set; } = "A concise answer.";
    public string Compose(string inquiry, bool deep, IReadOnlyList<CompositionEvidence> evidence)
    {
        Calls++;
        Inquiry = inquiry;
        Deep = deep;
        Evidence = evidence;
        return Reply;
    }
}

sealed class FailingComposer : IEntryComposer
{
    public string Compose(string inquiry, bool deep, IReadOnlyList<CompositionEvidence> evidence) =>
        throw new ScryException("Composition unavailable.");
}

sealed class CompositionHandler : HttpMessageHandler
{
    public string Body { get; private set; } = "";
    public string Response { get; set; } = """{"choices":[{"message":{"content":"{\"entry\":\"A moth.\",\"evidence_ids\":[1]}"}}]}""";
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        Body = await request.Content!.ReadAsStringAsync(token);
        return new(System.Net.HttpStatusCode.OK) { Content = new StringContent(Response) };
    }
}

sealed class DecisionHandler : HttpMessageHandler
{
    public string Body { get; private set; } = "";
    public string? Uri { get; private set; }
    public string Response { get; set; } = """{"answers":{"intent":{"type":"choice","choice":"scry"}}}""";
    public System.Net.HttpStatusCode StatusCode { get; set; } = System.Net.HttpStatusCode.OK;
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        Body = await request.Content!.ReadAsStringAsync(token);
        Uri = request.RequestUri?.ToString();
        return new(StatusCode) { Content = new StringContent(Response) };
    }
}

sealed class UnavailableHandler : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
        Task.FromException<HttpResponseMessage>(new HttpRequestException("unavailable"));
}

sealed class ModelReportingParser : IIntentParser, IParserModelInfo
{
    public string? LastModel => "test/adapter";
    public CommandRequest? Parse(string input) => new("help", "");
}
