using Microsoft.Data.Sqlite;
using Scryer.Editorial;
using System.Text.Json;

// Fixed local probes only. Never display raw exception text, SQL data, or paths.
internal static class StartupDiagnostics
{
    internal static string Kind(Exception error) => error switch
    {
        EditorialException => "editorial error",
        SqliteException => "SQLite error",
        TypeInitializationException => "initialization error",
        DllNotFoundException => "native library unavailable",
        NotSupportedException => "unsupported operation",
        InvalidOperationException => "invalid operation",
        IOException => "I/O error",
        JsonException => "JSON error",
        _ => "other error"
    };
    internal static string Probe(string? path)
    {
        var results = new List<string>();
        void Run(string label, Action action)
        {
            try { action(); results.Add($"{label}: pass"); }
            catch (Exception e) { results.Add($"{label}: {Kind(e)}"); }
        }
        if (path is null) return "Local diagnostics unavailable.";
        Run("SQLite open and deferred transaction", () =>
        {
            using var db = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false, Cache = SqliteCacheMode.Private
            }.ToString());
            db.Open();
            using var tx = db.BeginTransaction(deferred: true);
            using var cmd = db.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = "PRAGMA user_version";
            if (Convert.ToInt32(cmd.ExecuteScalar()) != 5) throw new InvalidOperationException();
        });
        Run("Fixture search", () =>
        {
            if (new Scryer.SqliteKnowledgeSearch(path).Search("keepers").Count == 0)
                throw new InvalidOperationException();
        });
        Run("JSON reflection", () =>
        {
            var result = JsonSerializer.Serialize(new { sample = "fixture" });
            if (result != "{\"sample\":\"fixture\"}") throw new InvalidOperationException();
        });
        return string.Join("\n", results);
    }
}
