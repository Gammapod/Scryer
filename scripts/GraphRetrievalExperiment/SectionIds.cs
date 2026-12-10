using Microsoft.Data.Sqlite;

// The production SearchHit does not expose SQLite section IDs. Recover them
// from all returned section fields; path/heading alone can be ambiguous.
internal sealed class SectionIds
{
    private readonly Dictionary<(string Path, string Heading, string Body), List<long>> full = [];
    private readonly Dictionary<(string Path, string Heading), List<long>> label = [];

    internal SectionIds(string package)
    {
        using var db = new SqliteConnection(new SqliteConnectionStringBuilder
            { DataSource = package, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = "SELECT id,source_path,heading,body FROM sections";
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var id = reader.GetInt64(0);
            var path = reader.GetString(1);
            var heading = reader.GetString(2);
            var body = reader.GetString(3);
            if (!full.TryGetValue((path, heading, body), out var exact))
                full[(path, heading, body)] = exact = [];
            exact.Add(id);
            if (!label.TryGetValue((path, heading), out var names))
                label[(path, heading)] = names = [];
            names.Add(id);
        }
    }

    internal long Exact(string path, string heading, string body) =>
        full.TryGetValue((path, heading, body), out var ids) && ids.Count == 1
            ? ids[0] : throw new InvalidOperationException("Returned section identity is missing or ambiguous.");

    internal long Label(string path, string heading) =>
        label.TryGetValue((path, heading), out var ids) && ids.Count == 1
            ? ids[0] : throw new InvalidOperationException("Substitution target identity is missing or ambiguous.");
}
