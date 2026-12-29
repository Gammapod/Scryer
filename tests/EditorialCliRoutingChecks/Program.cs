using ScourStore;
using Scryer;

static void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
    Console.WriteLine("PASS " + message);
}

var output = new StringWriter();
var parser = new RecordingParser();
var lookup = new RecordingLookup();
var editorial = new List<string>();
var records = RecordStore.FromPlaintext([new("a", "public.log", "log", "north", "exact\nbody\n")]).CreateSession();
var shell = new Shell(output, parser, lookup, records: records, editorialTurn: editorial.Add, editorialCli: true);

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
