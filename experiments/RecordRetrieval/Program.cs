using System.Text;
using RecordRetrieval;

if (args.Length != 0)
{
    Console.Error.WriteLine("Usage: dotnet run --project experiments/RecordRetrieval");
    return 1;
}

var session = new RecordSession(SyntheticRecords.Create());
Console.Error.WriteLine("Synthetic records only. Commands: find <exact handle>, open <id> [key], exit.");
Console.Error.WriteLine("Status and prompts go to stderr; exact UTF-8 payload bytes go to stdout.");
while (true)
{
    Console.Error.Write("> ");
    var line = Console.ReadLine();
    if (line is null || line == "exit") break;
    if (line.StartsWith("find ", StringComparison.Ordinal))
    {
        var result = session.Find(line[5..]);
        Console.Error.WriteLine(result.Record is { } record
            ? $"found id={record.Id} type={record.Type} key_required={record.RequiresKey.ToString().ToLowerInvariant()}"
            : result.Status);
    }
    else if (line.StartsWith("open ", StringComparison.Ordinal))
    {
        var parts = line[5..].Split(' ', StringSplitOptions.None);
        if (parts.Length is < 1 or > 2 || parts.Any(string.IsNullOrEmpty))
        {
            Console.Error.WriteLine("invalid");
            continue;
        }
        var result = session.Open(parts[0], parts.Length == 2 ? parts[1] : null);
        Console.Error.WriteLine(result.Status);
        if (result.Payload is { } bytes)
        {
            Console.OpenStandardOutput().Write(bytes);
            Console.OpenStandardOutput().Flush();
        }
    }
    else Console.Error.WriteLine("invalid");
}
return 0;
