using System.Text.RegularExpressions;

namespace Scryer;

public sealed record CommandRequest(string Name, string Argument);

public interface IIntentParser
{
    CommandRequest? Parse(string input);
}

public interface IParserModelInfo
{
    string? LastModel { get; }
}

public interface ILookup
{
    string Lookup(string inquiry, bool deep);
}

// Deliberately limited stand-in for a future model adapter, not a general parser.
public sealed class ScriptedParser : IIntentParser
{
    public CommandRequest? Parse(string input)
    {
        if (input.Equals("hellp", StringComparison.OrdinalIgnoreCase))
            return new("help", "");
        var search = Regex.Match(input, @"^search\s+(.+)$", RegexOptions.IgnoreCase);
        if (search.Success)
            return new("scry", search.Groups[1].Value.Trim().Trim('"', '\''));
        if (Regex.IsMatch(input, @"^(what|who|where|why|how|when)\b", RegexOptions.IgnoreCase))
            return new("scry", input);
        return null;
    }
}

public sealed class StubLookup : ILookup
{
    public string Lookup(string inquiry, bool deep) =>
        "[Placeholder only: no canon has been retrieved or generated.]";
}

public sealed class Shell(TextWriter output, IIntentParser? parser, ILookup lookup, ISpeculation? speculation = null,
    Func<string, string, bool, string>? providerConnection = null, Action<string>? researchTrace = null)
{
    private readonly List<SessionExchange> history = [];
    private readonly List<IReadOnlyList<CompositionEvidence>> historyEvidence = [];

    public bool Execute(string input)
    {
        input = input.Trim();
        if (input.Length == 0) return true;
        var split = input.IndexOf(' ');
        var name = (split < 0 ? input : input[..split]).ToLowerInvariant();
        var args = split < 0 ? "" : input[(split + 1)..].Trim();
        if (name is "help" or "scry" or "speculate" or "exit" or "connect" or "disconnect")
            return Run(new(name, args), 0);

        if (parser is null)
            return Run(new("scry", input), 0, literalInquiry: true);

        Trace(0, $"parse {Quote(input)}");
        CommandRequest? request;
        try
        {
            request = parser.Parse(input);
        }
        catch (ParserUnavailableException e)
        {
            output.WriteLine(e.Message);
            return true;
        }
        if (parser is IParserModelInfo { LastModel: not null } live)
            output.WriteLine($"  [model: {live.LastModel}]");
        if (request is null)
        {
            output.WriteLine("Could not determine a command. Try help.");
            return true;
        }
        // Parser output is untrusted: only explicitly permitted public operations.
        if (request.Name is not ("help" or "scry" or "speculate"))
        {
            output.WriteLine("Could not determine a permitted command. Try help.");
            return true;
        }
        // Inferred speculation uses the original input as data, never as options.
        if (request.Name == "speculate")
            return Run(new("speculate", input), 1, inferredSpeculation: true);
        return Run(request, 1);
    }

    private bool Run(CommandRequest request, int depth, bool inferredSpeculation = false, bool literalInquiry = false)
    {
        var argument = request.Argument.Trim();
        Trace(depth, request.Name + (argument.Length == 0 ? "" : " " + argument));
        switch (request.Name)
        {
            case "help":
                if (argument.Length != 0) { output.WriteLine("Usage: help"); break; }
                output.WriteLine("Commands: help, scry [--deep] <inquiry> [--edge-walk [--select-starts]], scry --help, speculate [question] [--past-searches] [--new-search] [--start-label <label>], connect <openrouter|chatgpt>, disconnect <openrouter|chatgpt> [--forget], exit");
                break;
            case "connect":
            case "disconnect":
                var connectionArgs = argument.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (connectionArgs.Length is < 1 or > 2 ||
                    connectionArgs[0] is not ("openrouter" or "chatgpt") ||
                    (connectionArgs.Length == 2 && (request.Name != "disconnect" || connectionArgs[1] != "--forget")))
                    output.WriteLine($"Usage: {request.Name} <openrouter|chatgpt>" + (request.Name == "disconnect" ? " [--forget]" : ""));
                else
                    output.WriteLine(providerConnection?.Invoke(request.Name, connectionArgs[0], connectionArgs.Length == 2) ?? "Provider connection management is unavailable.");
                break;
            case "scry":
                if (!literalInquiry && argument == "--help")
                {
                    output.WriteLine("Usage: scry [--deep] <inquiry> [--edge-walk [--select-starts]]");
                    break;
                }
                var deep = false;
                var edgeWalk = false;
                var selectStarts = false;
                if (!literalInquiry && depth == 0 && argument.EndsWith(" --select-starts", StringComparison.Ordinal))
                {
                    selectStarts = true;
                    argument = argument[..^16].TrimEnd();
                }
                if (!literalInquiry && depth == 0 && argument.EndsWith(" --edge-walk", StringComparison.Ordinal))
                {
                    edgeWalk = true;
                    argument = argument[..^12].TrimEnd();
                }
                if (selectStarts && !edgeWalk)
                {
                    output.WriteLine("--select-starts requires --edge-walk. Try scry --help.");
                    break;
                }
                if (!literalInquiry && argument.StartsWith("--deep ", StringComparison.Ordinal))
                {
                    deep = true;
                    argument = argument[7..].Trim();
                    if (argument.StartsWith('-'))
                    {
                        output.WriteLine("Unknown option. Try scry --help.");
                        break;
                    }
                }
                else if (!literalInquiry && argument.StartsWith('-'))
                {
                    output.WriteLine("Unknown option. Try scry --help.");
                    break;
                }
                if (!literalInquiry) argument = argument.Trim('"', '\'');
                if (string.IsNullOrWhiteSpace(argument))
                {
                    output.WriteLine("An inquiry is required. Try scry --help.");
                    break;
                }
                Trace(depth + 1, $"lookup {Quote(argument)} profile={(deep ? "deep" : "shallow")}");
                string result;
                IReadOnlyList<CompositionEvidence> usedEvidence = [];
                try
                {
                    result = selectStarts
                        ? (lookup as IStartSelectionLookup ?? throw new ScryException("Starting selection is unavailable for this knowledge source."))
                            .LookupSelectedEdgeWalk(argument, deep, command => Trace(depth + 2, command), evidence => usedEvidence = evidence.ToArray(), researchTrace)
                        : edgeWalk
                        ? (lookup as IEdgeWalkLookup ?? throw new ScryException("Edge walk is unavailable for this knowledge source."))
                            .LookupEdgeWalk(argument, deep, command => Trace(depth + 2, command), evidence => usedEvidence = evidence.ToArray(), researchTrace)
                        : lookup is IEvidenceLookup evidenced
                        ? evidenced.Lookup(argument, deep, command => Trace(depth + 2, command), evidence => usedEvidence = evidence.ToArray())
                        : lookup is ITraceableLookup traced
                        ? traced.Lookup(argument, deep, command => Trace(depth + 2, command))
                        : lookup.Lookup(argument, deep);
                }
                catch (ScryException e)
                {
                    output.WriteLine(e.Message);
                    break;
                }
                history.Add(new("scry", argument, result));
                historyEvidence.Add(usedEvidence);
                output.WriteLine(result);
                break;
            case "speculate":
                var question = argument;
                var pastSearches = false;
                var newSearch = false;
                string? startLabel = null;
                if (!inferredSpeculation && !TrySpeculationArguments(argument, out question, out pastSearches, out newSearch, out startLabel))
                {
                    output.WriteLine("Usage: speculate [question] [--past-searches] [--new-search] [--start-label <label>] (new search requires a question).");
                    break;
                }
                if (newSearch && question.Length == 0)
                {
                    output.WriteLine("--new-search requires a speculation question.");
                    break;
                }
                if (history.Count == 0 && question.Length == 0)
                {
                    output.WriteLine("No active inquiry. Scry a subject or provide a question first.");
                    break;
                }
                if (speculation is null)
                {
                    output.WriteLine("Speculation is unavailable.");
                    break;
                }
                try
                {
                    var recent = history.TakeLast(8).ToArray();
                    var past = pastSearches ? historyEvidence.TakeLast(8).SelectMany(items => items).ToArray() : [];
                    var hypothesis = speculation.Speculate(question.Length == 0 ? null : question, recent, past, newSearch, startLabel);
                    var presented = startLabel is null ? hypothesis : $"{startLabel} {hypothesis}";
                    if (startLabel is null) output.WriteLine("Uncorroborated speculation:");
                    output.WriteLine(presented);
                    history.Add(new("speculate", question, presented));
                    historyEvidence.Add([]);
                }
                catch (ScryException e) { output.WriteLine(e.Message); }
                break;
            case "exit":
                if (argument.Length != 0) { output.WriteLine("Usage: exit"); break; }
                return false;
        }
        return true;
    }

    private void Trace(int depth, string command) =>
        output.WriteLine($"{new string(' ', depth * 2)}> {command}");

    private static string Quote(string value) => $"\"{value.Replace("\"", "\\\"")}\"";

    private static bool TrySpeculationArguments(string argument, out string question, out bool pastSearches, out bool newSearch, out string? startLabel)
    {
        pastSearches = false;
        newSearch = false;
        startLabel = null;
        var parts = new List<string>();
        var matches = Regex.Matches(argument, """("[^"]*"|'[^']*'|\S+)""");
        for (var i = 0; i < matches.Count; i++)
        {
            var token = matches[i].Value;
            if (token.StartsWith('"') || token.StartsWith('\''))
            {
                if (token.Length < 2 || token[^1] != token[0]) { question = ""; return false; }
                parts.Add(token[1..^1]);
            }
            else if (token == "--past-searches" && !pastSearches) pastSearches = true;
            else if (token == "--new-search" && !newSearch) newSearch = true;
            else if (token == "--start-label" && startLabel is null)
            {
                if (++i >= matches.Count) { question = ""; return false; }
                var label = matches[i].Value;
                if (label.StartsWith('"') || label.StartsWith('\''))
                {
                    if (label.Length < 2 || label[^1] != label[0]) { question = ""; return false; }
                    label = label[1..^1];
                }
                else if (label.StartsWith("--")) { question = ""; return false; }
                if (string.IsNullOrWhiteSpace(label) || label.Any(char.IsControl)) { question = ""; return false; }
                startLabel = label.Trim();
            }
            else if (token.StartsWith("--")) { question = ""; return false; }
            else parts.Add(token);
        }
        question = string.Join(" ", parts).Trim();
        return true;
    }
}
