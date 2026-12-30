using Avalonia;
using Avalonia.Browser;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Themes.Fluent;
using Microsoft.Data.Sqlite;

internal static class Program
{
    private static Task Main(string[] args) =>
        AppBuilder.Configure<BrowserHelloApp>().StartBrowserAppAsync("out");
}

public sealed class BrowserHelloApp : Application
{
    public override void Initialize() => Styles.Add(new FluentTheme());

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is ISingleViewApplicationLifetime lifetime)
        {
            var status = new TextBlock { Text = "Ready to test interaction." };
            var button = new Button { Content = "Test browser interaction" };
            button.Click += (_, _) => status.Text = "Browser interaction works.";
            var sqliteStatus = new TextBlock { Text = "SQLite package has not been tested." };
            var sqliteButton = new Button { Content = "Test synthetic SQLite search" };
            sqliteButton.Click += (_, _) =>
            {
                try
                {
                    using var resource = typeof(BrowserHelloApp).Assembly.GetManifestResourceStream("BrowserHello.example.sqlite")
                        ?? throw new InvalidOperationException("Synthetic package is missing.");
                    var path = Path.Combine(Path.GetTempPath(), "scryer-browser-example.sqlite");
                    using (var file = File.Create(path))
                        resource.CopyTo(file);
                    using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
                    {
                        DataSource = path,
                        Mode = SqliteOpenMode.ReadOnly
                    }.ToString());
                    connection.Open();
                    using var integrity = connection.CreateCommand();
                    integrity.CommandText = "PRAGMA integrity_check";
                    var check = integrity.ExecuteScalar()?.ToString();
                    using var search = connection.CreateCommand();
                    search.CommandText = "SELECT body FROM section_search WHERE section_search MATCH $query";
                    search.Parameters.AddWithValue("$query", "keepers");
                    using var rows = search.ExecuteReader();
                    var found = false;
                    while (rows.Read())
                        found |= rows.GetString(0).Contains("keepers count", StringComparison.OrdinalIgnoreCase);
                    sqliteStatus.Text = check == "ok" && found
                        ? "SQLite integrity and full-text search passed."
                        : $"SQLite check failed: integrity={check ?? "unknown"}, fixture match={found}.";
                }
                catch (Exception error)
                {
                    sqliteStatus.Text = $"SQLite test failed: {error.GetType().Name}: {error.Message}";
                }
            };
            var scryerStatus = new TextBlock { Text = "Scryer search has not been tested." };
            var scryerButton = new Button { Content = "Test Scryer search" };
            scryerButton.Click += (_, _) =>
            {
                try
                {
                    using var resource = typeof(BrowserHelloApp).Assembly.GetManifestResourceStream("BrowserHello.example.sqlite")
                        ?? throw new InvalidOperationException("Synthetic package is missing.");
                    var path = Path.Combine(Path.GetTempPath(), "scryer-browser-example-search.sqlite");
                    using (var file = File.Create(path))
                        resource.CopyTo(file);
                    var hits = new Scryer.SqliteKnowledgeSearch(path).Search("keepers");
                    var found = hits.Any(hit => hit.Section.Text.Contains("keepers count", StringComparison.OrdinalIgnoreCase));
                    scryerStatus.Text = found
                        ? "Scryer search passed: expected fixture section found."
                        : $"Scryer search failed: expected section missing ({hits.Count} results).";
                }
                catch (Exception error)
                {
                    scryerStatus.Text = $"Scryer search failed: {error.GetType().Name}: {error.Message}";
                }
            };
            var diagnosticStatus = new TextBlock { Text = "Search diagnostics have not been run.", TextWrapping = Avalonia.Media.TextWrapping.Wrap };
            var diagnosticButton = new Button { Content = "Run search diagnostics" };
            diagnosticButton.Click += (_, _) =>
            {
                var results = new List<string>();
                var path = Path.Combine(Path.GetTempPath(), "scryer-browser-diagnostic.sqlite");
                try
                {
                    using var resource = typeof(BrowserHelloApp).Assembly.GetManifestResourceStream("BrowserHello.example.sqlite")
                        ?? throw new InvalidOperationException("Synthetic package is missing.");
                    using (var file = File.Create(path))
                        resource.CopyTo(file);
                    results.Add($"Package bytes: {new FileInfo(path).Length}");
                    using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
                    {
                        DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false
                    }.ToString());
                    connection.Open();
                    using var version = connection.CreateCommand();
                    version.CommandText = "PRAGMA user_version";
                    results.Add($"Schema: {version.ExecuteScalar()}");
                    using var query = connection.CreateCommand();
                    query.CommandText = """
                        SELECT s.aliases_json, s.links_json, bm25(section_search, 0.5, 8.0, 0.5, 3.0, 0.1)
                        FROM section_search JOIN sections s ON s.id = section_search.rowid
                        LEFT JOIN documents d ON d.source_path = s.source_path
                        WHERE section_search MATCH $query ORDER BY 3, s.record_id, s.heading
                        """;
                    query.Parameters.AddWithValue("$query", "{title heading aliases body} : (\"keepers\")");
                    using var rows = query.ExecuteReader();
                    if (!rows.Read()) throw new InvalidOperationException("Exact search SQL had no matching row.");
                    results.Add("Search SQL: matched");
                    _ = System.Text.Json.JsonSerializer.Deserialize<string[]>(rows.GetString(0));
                    _ = System.Text.Json.JsonSerializer.Deserialize<string[]>(rows.GetString(1));
                    results.Add("JSON arrays: decoded");
                    var empty = new Scryer.SqliteKnowledgeSearch(path).Search("the");
                    results.Add($"Scryer validation: {empty.Count} results");
                }
                catch (Exception error)
                {
                    results.Add($"Failed: {error.GetType().Name}: {error.Message}");
                }
                diagnosticStatus.Text = string.Join("\n", results);
            };
            lifetime.MainView = new StackPanel
            {
                Margin = new Thickness(24),
                Spacing = 16,
                HorizontalAlignment = HorizontalAlignment.Left,
                Children =
                {
                    new TextBlock { Text = "Scryer browser feasibility spike", FontSize = 24 },
                    new TextBlock { Text = "Synthetic fixture only. No provider." },
                    button,
                    status,
                    sqliteButton,
                    sqliteStatus,
                    scryerButton,
                    scryerStatus,
                    diagnosticButton,
                    diagnosticStatus
                }
            };
        }

        base.OnFrameworkInitializationCompleted();
    }
}
