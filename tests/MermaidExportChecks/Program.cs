using Microsoft.Data.Sqlite;
using Scryer;

var root = Path.Combine(Path.GetTempPath(), "scryer-mermaid-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
try
{
    void Check(bool ok, string name) { if (!ok) throw new Exception(name); Console.WriteLine("PASS " + name); }
    File.WriteAllText(Path.Combine(root, "a.md"), "---\nid: A\n---\n# A\n");
    File.WriteAllText(Path.Combine(root, "b.md"), "---\nid: B\nscryer_kind: record\nname: B\ntype: note\nsender: S\n---\nsecret body\n");
    File.WriteAllText(Path.Combine(root, "c.md"), "---\nid: C\n---\n# C\n");
    File.WriteAllText(Path.Combine(root, "edges.relationships.yaml"), """
        version: 1
        relationships:
          - {subject: A, predicate: refers_to, object: B, sources: []}
          - {subject: B, predicate: knows, object: A, sources: []}
        """);
    var package = Path.Combine(root, "graph.sqlite");
    SqliteKnowledgePackage.Create(package, VaultCompiler.Compile(root));
    var before = File.ReadAllBytes(package);
    (int Code, string Out, string Err) Run(params string[] args)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        if (!DevelopmentCommands.TryRun(args, output, error, out var code)) throw new Exception("command not recognized");
        return (code, output.ToString(), error.ToString());
    }
    var run = Run("--export-mermaid", package);
    Check(run.Code == 0 && run.Err == "" && run.Out ==
        "flowchart LR\n    n0[\"knowledge: A\"]\n    n1[\"record: B\"]\n    n2[\"knowledge: C\"]\n    n0 -->|\"refers_to\"| n1\n    n1 -->|\"knows\"| n0\n",
        "MERMAID mixed directed edges and isolated node");
    Check(run.Out == Run("--export-mermaid", package).Out && before.SequenceEqual(File.ReadAllBytes(package)),
        "MERMAID deterministic read-only export");
    var vault = Path.Combine(root, "vault");
    var temp = Path.Combine(root, "temp");
    Directory.CreateDirectory(vault);
    Directory.CreateDirectory(temp);
    foreach (var name in new[] { "a.md", "b.md", "c.md", "edges.relationships.yaml" })
        File.Copy(Path.Combine(root, name), Path.Combine(vault, name));
    File.WriteAllText(Path.Combine(vault, "invalid.md"), "---\nid: BAD\nscryer_kind: record\nname: Bad\n---\nignored\n");
    var originalFiles = Directory.GetFiles(vault).OrderBy(x => x, StringComparer.Ordinal)
        .ToDictionary(x => x, File.ReadAllBytes);
    (int Code, string Out, string Err) Cli(params string[] args)
    {
        var info = new System.Diagnostics.ProcessStartInfo("dotnet")
        {
            WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true,
            RedirectStandardInput = true, UseShellExecute = false
        };
        info.Environment["TEMP"] = temp;
        info.Environment["TMP"] = temp;
        info.Environment["TMPDIR"] = temp;
        info.ArgumentList.Add(typeof(Shell).Assembly.Location);
        foreach (var arg in args) info.ArgumentList.Add(arg);
        using var process = System.Diagnostics.Process.Start(info) ?? throw new Exception("Could not start CLI");
        process.StandardInput.Close();
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(30000)) { process.Kill(true); throw new Exception("CLI timed out"); }
        return (process.ExitCode, output.GetAwaiter().GetResult(), error.GetAwaiter().GetResult());
    }
    var direct = Cli("--export-mermaid", "--vault", vault);
    if (direct.Code != 0 || direct.Out != run.Out || !direct.Err.Contains("WARNING:") || !direct.Err.Contains("invalid.md"))
        Console.Error.WriteLine($"CLI code={direct.Code} stdout={direct.Out} stderr={direct.Err}");
    Check(direct.Code == 0 && direct.Out == run.Out && direct.Err.Contains("WARNING:") &&
        direct.Err.Contains("invalid.md"), "MERMAID CLI vault export matches package and sends warnings to stderr");
    Check(Directory.GetFiles(vault).Length == originalFiles.Count &&
        originalFiles.All(pair => File.ReadAllBytes(pair.Key).SequenceEqual(pair.Value)) &&
        !Directory.EnumerateFileSystemEntries(temp).Any() &&
        !Directory.EnumerateFiles(root, "*.sqlite").Except([package]).Any(),
        "MERMAID CLI vault export leaves no intermediate package or vault changes");
    var failed = Cli("--export-mermaid", "--vault", Path.Combine(root, "missing-vault"));
    Check(failed.Code != 0 && failed.Out == "" && failed.Err.Contains("Vault directory not found") &&
        !Directory.EnumerateFileSystemEntries(temp).Any(),
        "MERMAID CLI vault failure has no graph or temporary package");
    var brokenVault = Path.Combine(root, "broken");
    Directory.CreateDirectory(brokenVault);
    File.WriteAllText(Path.Combine(brokenVault, "invalid.md"), "---\nscryer_kind: record\nname: Bad\n---\nignored\n");
    var broken = Cli("--export-mermaid", "--vault", brokenVault);
    Check(broken.Code != 0 && broken.Out == "" && broken.Err.Contains("compilation aborted") &&
        !Directory.EnumerateFileSystemEntries(temp).Any() &&
        Directory.GetFiles(brokenVault).Length == 1,
        "MERMAID CLI compilation error has no graph or temporary package");
    var cliPackage = Cli("--export-mermaid", package);
    Check(cliPackage.Code == 0 && cliPackage.Out == run.Out && cliPackage.Err == "",
        "MERMAID CLI package export remains available");
    Check(Cli("--export-mermaid", "--vault") is { Code: not 0, Out: "" } &&
        Cli("--export-mermaid", "--vault", vault, "extra") is { Code: not 0, Out: "" },
        "MERMAID CLI vault usage fails closed");
    var hostile = new UnifiedNode("x\"]\nclick n0 \"https://bad\" \u001b\u202e&;#", "x", UnifiedNodeKind.Knowledge);
    var escaped = MermaidGraphExport.Render(new([hostile], []));
    Check(!escaped.Contains("\u001b") && !escaped.Contains('\u202e') &&
        escaped.Split('\n').Length == 3 && escaped.Contains("#34;") && escaped.Contains("#35;") &&
        escaped.Contains("U+001B") && escaped.Contains("U+202E"),
        "MERMAID untrusted label cannot inject syntax or terminal controls");
    Check(Run("--export-mermaid").Code != 0 && Run("--export-mermaid", package, "extra").Out == "",
        "MERMAID usage errors have no graph output");
    Check(Run("--export-mermaid", Path.Combine(root, "missing.sqlite")) is { Code: not 0, Out: "" },
        "MERMAID missing package fails closed");
    using (var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = package, Pooling = false }.ToString()))
    {
        db.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "DROP TABLE scryer_unified_sources";
        cmd.ExecuteNonQuery();
    }
    var incomplete = Run("--export-mermaid", package);
    Check(incomplete.Code != 0 && incomplete.Out == "" && incomplete.Err.Contains("incomplete"),
        "MERMAID incomplete extension fails closed");
    using (var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = package, Pooling = false }.ToString()))
    {
        db.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "DROP TABLE scryer_unified_graph; DROP TABLE scryer_unified_edges; DROP TABLE scryer_unified_nodes";
        cmd.ExecuteNonQuery();
    }
    var absent = Run("--export-mermaid", package);
    Check(absent.Code != 0 && absent.Out == "" && absent.Err.Contains("absent"),
        "MERMAID absent extension fails without legacy fallback");
}
finally { Directory.Delete(root, true); }
