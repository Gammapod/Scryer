using ScourStore;
using Scryer;
using Scryer.Editorial;

static void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
    Console.WriteLine("PASS " + message);
}

var output = new StringWriter();
var parser = new RecordingParser();
var lookup = new RecordingLookup();
var editorial = new List<string>();
var exports = 0;
var records = RecordStore.FromPlaintext([new("a", "public.log", "log", "north", "exact\nbody\n")]).CreateSession();
var shell = new Shell(output, parser, lookup, records: records, editorialTurn: editorial.Add, editorialCli: true,
    editorialExport: () => exports++);
shell.Execute("export");
Check(exports == 1 && editorial.Count == 0, "export routes locally without an inquiry");
var cancelledOutput = new StringWriter();
var cancelledExport = new CliEditorialTurnCommand(() => throw new Exception("source accessed"),
    () => throw new Exception("provider accessed"), () => throw new Exception("health accessed"),
    new StringReader("\n"), cancelledOutput);
cancelledExport.Export();
Check(cancelledOutput.ToString().Contains("cancelled") && !cancelledOutput.ToString().Contains("Export choice"),
    "single-scope export cancels without accessing sources or provider");
var disclosureOutput = new StringWriter();
var disclosureExport = new CliEditorialTurnCommand(() => throw new Exception("source accessed"),
    () => throw new Exception("provider accessed"), () => throw new Exception("health accessed"),
    new StringReader("\n"), disclosureOutput);
disclosureExport.Export();
var disclosure = disclosureOutput.ToString();
Check(disclosure.Contains("SENSITIVE") && disclosure.Contains("questions, answers") &&
    disclosure.Contains("secrets") && disclosure.Contains("not exact wire") &&
    disclosure.Contains("Direct and Adjacent graphs and the derived metrics report are omitted") &&
    disclosure.Contains("cancelled"), "packet export discloses sensitive content before path and cancellation writes nothing");

shell.Execute("  What is the lantern?  ");
shell.Execute("editorial_scry A second question");
shell.Execute("editorial_turn An alias question");
Check(editorial.SequenceEqual(["What is the lantern?", "A second question", "An alias question"]),
    "plain input, editorial_scry, and editorial_turn alias invoke editorial callback");
Check(parser.Calls == 0 && lookup.Calls == 0, "editorial inquiries bypass parser and legacy lookup");
shell.Execute("editorial_scry");
shell.Execute(new string('x', 501));
shell.Execute("bad\u0001question");
Check(editorial.Count == 3, "invalid editorial inquiries do not invoke callback");
var unavailableOutput = new StringWriter();
var unavailable = new Shell(unavailableOutput, parser, lookup, editorialCli: true);
unavailable.Execute("a question");
Check(unavailableOutput.ToString().Contains("unavailable", StringComparison.OrdinalIgnoreCase) &&
    parser.Calls == 0 && lookup.Calls == 0, "missing editorial callback fails closed");

output.GetStringBuilder().Clear();
shell.Execute("scour type:log");
Check(output.ToString().Contains("public.log") && !output.ToString().Contains("exact\nbody"),
    "scour remains a local metadata search");
output.GetStringBuilder().Clear();
shell.Execute("read a");
Check(output.ToString() == "exact\nbody\n" && records.IsOpen("a"), "read opens an offered record");
shell.Execute("scour type:log");
output.GetStringBuilder().Clear();
shell.Execute("1");
Check(output.ToString() == "exact\nbody\n", "scour numbered selection remains a local read");
Check(editorial.Count == 3 && parser.Calls == 0 && lookup.Calls == 0,
    "record commands bypass editorial callback, parser and lookup");

foreach (var command in new[] { "scry lantern", "speculate lantern", "apocrypha lantern", "oracle lantern", "preview-oracle" })
{
    output.GetStringBuilder().Clear();
    shell.Execute(command);
    var text = output.ToString();
    Check(!string.IsNullOrWhiteSpace(text) &&
        (text.Contains("editorial", StringComparison.OrdinalIgnoreCase) ||
         text.Contains("retired", StringComparison.OrdinalIgnoreCase) ||
         text.Contains("no longer", StringComparison.OrdinalIgnoreCase)),
        $"{command} gives local guidance");
    Check(editorial.Count == 3 && parser.Calls == 0 && lookup.Calls == 0,
        $"{command} does not invoke editorial, parser or legacy lookup");
}

output.GetStringBuilder().Clear();
shell.Execute("help");
var help = output.ToString();
Check(help.Contains("editorial_scry", StringComparison.OrdinalIgnoreCase) &&
    help.Contains("scour", StringComparison.OrdinalIgnoreCase) &&
    help.Contains("read", StringComparison.OrdinalIgnoreCase) &&
    !help.Contains("speculate", StringComparison.OrdinalIgnoreCase) &&
    !help.Contains("apocrypha", StringComparison.OrdinalIgnoreCase) &&
    !help.Contains("preview-oracle", StringComparison.OrdinalIgnoreCase),
    "editorial CLI help presents current commands rather than legacy operations");
Check(!shell.Execute("exit"), "exit ends the interactive session");

var legacyLookup = new RecordingLookup();
var legacyEditorial = new List<string>();
var legacy = new Shell(TextWriter.Null, null, legacyLookup, editorialTurn: legacyEditorial.Add);
legacy.Execute("legacy inquiry");
Check(legacyLookup.Calls == 1 && legacyEditorial.Count == 0, "editorial routing is opt-in for existing Shell consumers");

if (Environment.GetEnvironmentVariable("SCRYER_CLI_OFFLINE_HOST") is { Length: > 0 } host)
{
    var root = Path.Combine(Path.GetTempPath(), "scryer-cli-opening-" + Guid.NewGuid().ToString("N"));
    var vault = Path.Combine(root, "vault");
    Directory.CreateDirectory(vault);
    File.WriteAllText(Path.Combine(vault, "Synthetic.md"), "# Synthetic\nTest content.\n");
    var start = new System.Diagnostics.ProcessStartInfo("dotnet")
    {
        WorkingDirectory = root, RedirectStandardInput = true, RedirectStandardOutput = true,
        RedirectStandardError = true, UseShellExecute = false
    };
    foreach (var arg in new[] { host, root, "--vault", vault, "--session-log", "--dev-research-trace" })
        start.ArgumentList.Add(arg);
    start.Environment["SCRYER_DIAGNOSTICS"] = "1";
    using var process = System.Diagnostics.Process.Start(start) ?? throw new Exception("Could not start offline host.");
    process.StandardInput.WriteLine("exit");
    process.StandardInput.Close();
    var stdout = process.StandardOutput.ReadToEndAsync();
    var stderr = process.StandardError.ReadToEndAsync();
    process.WaitForExit();
    var text = stdout.GetAwaiter().GetResult();
    var error = stderr.GetAwaiter().GetResult();
    var log = File.ReadAllText(Path.Combine(root, "scryer-session.log"));
    Check(process.ExitCode == 0 && !error.Contains("OFFLINE TEST FAILURE"), "offline opening requires no provider request");
    foreach (var fragment in new[] { "Editorial turn 0: static opening", "[Scry]", "SCRYER",
                 "Compiled 1 Markdown files", "Aethernet:", "WARNING: development research trace",
                 "WARNING: composition diagnostics",
                 "Session logging enabled", "Awaiting query", InterfaceContext.Greeting })
        Check(text.Split(fragment, StringSplitOptions.None).Length == 2 && log.Contains(fragment),
            $"offline opening and log contain {fragment} exactly once in output");
    Check(text.IndexOf("[Scry]", StringComparison.Ordinal) < text.IndexOf("SCRYER", StringComparison.Ordinal)
        && text.IndexOf("SCRYER", StringComparison.Ordinal) < text.IndexOf(InterfaceContext.Greeting, StringComparison.Ordinal),
        "offline Scry contains the ordered full introduction");
    foreach (var warning in new[] { "WARNING: development research trace", "WARNING: composition diagnostics" })
        Check(error.Split(warning, StringSplitOptions.None).Length == 2,
            $"redirected stderr contains {warning} exactly once");
    var failedStart = new System.Diagnostics.ProcessStartInfo("dotnet")
    {
        WorkingDirectory = root, RedirectStandardInput = true, RedirectStandardOutput = true,
        RedirectStandardError = true, UseShellExecute = false
    };
    foreach (var arg in new[] { host, root, "--vault", Path.Combine(root, "missing") })
        failedStart.ArgumentList.Add(arg);
    using var failed = System.Diagnostics.Process.Start(failedStart) ?? throw new Exception("Could not start offline host.");
    failed.StandardInput.Close();
    var failedOutput = failed.StandardOutput.ReadToEndAsync();
    var failedError = failed.StandardError.ReadToEndAsync();
    failed.WaitForExit();
    Check(failed.ExitCode != 0 && failedOutput.GetAwaiter().GetResult().Contains("SCRYER") &&
        !failedOutput.Result.Contains("Editorial turn 0:") &&
        failedError.GetAwaiter().GetResult().Contains("Could not start Scryer:"),
        "startup failure displays buffered progress and safe error without a completed opening");
}

sealed class RecordingParser : IIntentParser
{
    public int Calls { get; private set; }
    public CommandRequest? Parse(string input) { Calls++; return new("scry", input); }
}

sealed class RecordingLookup : ILookup
{
    public int Calls { get; private set; }
    public string Lookup(string inquiry) { Calls++; return "legacy lookup"; }
}
