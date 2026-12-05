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

public sealed class Shell(TextWriter output, IIntentParser parser, ILookup lookup)
{
    private string? activeInquiry;

    public bool Execute(string input)
    {
        input = input.Trim();
        if (input.Length == 0) return true;
        var split = input.IndexOf(' ');
        var name = (split < 0 ? input : input[..split]).ToLowerInvariant();
        var args = split < 0 ? "" : input[(split + 1)..].Trim();
        if (name is "help" or "scry" or "speculate" or "exit")
            return Run(new(name, args), 0);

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
        return Run(request, 1);
    }

    private bool Run(CommandRequest request, int depth)
    {
        var argument = request.Argument.Trim();
        Trace(depth, request.Name + (argument.Length == 0 ? "" : " " + argument));
        switch (request.Name)
        {
            case "help":
                if (argument.Length != 0) { output.WriteLine("Usage: help"); break; }
                output.WriteLine("Commands: help, scry [--deep] <inquiry>, scry --help, speculate, exit");
                break;
            case "scry":
                if (argument == "--help")
                {
                    output.WriteLine("Usage: scry [--deep] <inquiry>");
                    break;
                }
                var deep = false;
                if (argument.StartsWith("--deep ", StringComparison.Ordinal))
                {
                    deep = true;
                    argument = argument[7..].Trim();
                }
                else if (argument.StartsWith('-'))
                {
                    output.WriteLine("Unknown option. Try scry --help.");
                    break;
                }
                argument = argument.Trim('"', '\'');
                if (string.IsNullOrWhiteSpace(argument))
                {
                    output.WriteLine("An inquiry is required. Try scry --help.");
                    break;
                }
                Trace(depth + 1, $"lookup {Quote(argument)} profile={(deep ? "deep" : "shallow")}");
                string result;
                try
                {
                    result = lookup is ITraceableLookup traced
                        ? traced.Lookup(argument, deep, command => Trace(depth + 2, command))
                        : lookup.Lookup(argument, deep);
                }
                catch (ScryException e)
                {
                    output.WriteLine(e.Message);
                    break;
                }
                activeInquiry = argument;
                output.WriteLine(result);
                break;
            case "speculate":
                if (argument.Length != 0) { output.WriteLine("Usage: speculate"); break; }
                if (activeInquiry is null)
                    output.WriteLine("No active inquiry. Scry a subject first.");
                else
                    output.WriteLine($"Noncanonical speculation about {activeInquiry}: [Placeholder only.]");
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
}
