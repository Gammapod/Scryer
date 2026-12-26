using RealSessionHost;

var argsForTest = new[] { "--provider", "chatgpt", "--model", "fake-model", "--vault", "fake-vault" };
var selection = new RequestedSelection("chatgpt", "fake-model");

void Check(bool condition)
{
    if (!condition) throw new Exception("Offline host test failed.");
}

Check(OfflineLaunch.TryResolve(["--offline"], ".", out var plainOffline) &&
    plainOffline!.Selection.Provider == "offline" && !plainOffline.EnableSavedSettings);
Check(!OfflineLaunch.TryResolve(["--settings"], ".", out _) &&
    !OfflineLaunch.TryResolve(["--offline", "--settings"], ".", out _));
Console.WriteLine("PASS desktop settings and plain offline resolve without startup");

foreach (var blocked in new[]
{
    new[] { "--not-a-command" }
})
{
    var start = new System.Diagnostics.ProcessStartInfo("dotnet")
    {
        RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false
    };
    start.ArgumentList.Add(typeof(Scryer.Shell).Assembly.Location);
    start.Environment["OPENROUTER_API_KEY"] = "synthetic-never-use";
    start.Environment["HTTP_PROXY"] = "http://127.0.0.1:1";
    start.Environment["HTTPS_PROXY"] = "http://127.0.0.1:1";
    foreach (var arg in blocked) start.ArgumentList.Add(arg);
    using var process = System.Diagnostics.Process.Start(start)!;
    var stdout = process.StandardOutput.ReadToEnd();
    var stderr = process.StandardError.ReadToEnd();
    process.WaitForExit();
    Check(process.ExitCode != 0 && stderr.Contains("Unsupported CLI command") &&
        stderr.Contains("No provider or fallback") && !stdout.Contains("Scryer v"));
}
{
    var start = new System.Diagnostics.ProcessStartInfo("dotnet")
    {
        RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false
    };
    start.ArgumentList.Add(typeof(Scryer.Shell).Assembly.Location);
    start.ArgumentList.Add("--experiment-oracle-packet");
    using var process = System.Diagnostics.Process.Start(start)!;
    var stdout = process.StandardOutput.ReadToEnd();
    var stderr = process.StandardError.ReadToEnd();
    process.WaitForExit();
    Check(process.ExitCode == 0 && stdout.Contains("OFFLINE SYNTHETIC") && stderr.Length == 0);
}
Console.WriteLine("PASS CLI unknown command blocked; synthetic offline command remains");

{
    var start = new System.Diagnostics.ProcessStartInfo("dotnet")
    {
        RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false
    };
    start.ArgumentList.Add(typeof(Scryer.Shell).Assembly.Location);
    start.ArgumentList.Add("--version");
    using var process = System.Diagnostics.Process.Start(start)!;
    var stdout = process.StandardOutput.ReadToEnd();
    var stderr = process.StandardError.ReadToEnd();
    process.WaitForExit();
    Check(process.ExitCode == 0 && stdout.StartsWith("Scryer ") &&
        !stdout.Contains("Awaiting query") && stderr.Length == 0);
}
Console.WriteLine("PASS QUARANTINE CLI version remains local");

var bundledRequest = SavedLaunch.ResolveBundled(() => Task.FromResult(selection));
Check(bundledRequest.Bundled && !bundledRequest.DevelopmentCompile &&
    bundledRequest.SourceVaultPath == "" && bundledRequest.Selection == selection);
Console.WriteLine("PASS BUNDLE saved selection creates distinct production request");

var backend = new FakeBackend(selection);
var output = new StringWriter();
Check(RealSessionHost.Program.Run(argsForTest, new StringReader("no\n"), output, backend) == 1);
Check(backend.Opens == 0);
Check(output.ToString().Contains(Path.GetFullPath("fake-vault")));
Check(output.ToString().Contains("fake-model"));
Check(output.ToString().Contains(Scryer.DesktopInquiryHost.StartupDisclosure));
Console.WriteLine("PASS LAUNCH declined consent never opens backend");

backend = new FakeBackend(selection with { Model = "other" });
output = new StringWriter();
Check(RealSessionHost.Program.Run(argsForTest, new StringReader("YES\n"), output, backend) == 1);
Check(backend.Opens == 0 && !output.ToString().Contains("Type YES"));
Console.WriteLine("PASS LAUNCH mismatched saved model stops before prompt");

backend = new FakeBackend(selection);
Check(RealSessionHost.Program.Run(argsForTest, new StringReader("yes\n"), new StringWriter(), backend) == 1);
Check(backend.Opens == 0);
Check(RealSessionHost.Program.Run(argsForTest, new StringReader("YES\n"), new StringWriter(), backend) == 1);
Check(backend.Opens == 1);
Console.WriteLine("PASS LAUNCH only exact first YES opens fake backend");

var package = new Scryer.DesktopInquiryStartRequest("synthetic-package.sqlite", "fake-model");
foreach (var response in new[] { "", "yes\n", "y\n", "NO\n", "YES \n" })
{
    var started = false;
    var packageOutput = new StringWriter();
    try
    {
        PackageConfirmation.ApproveAndStart(package, new StringReader(response), packageOutput,
            () => { started = true; return true; });
        throw new Exception("Package denial was accepted.");
    }
    catch (InvalidOperationException) { }
    Check(!started);
    Check(packageOutput.ToString().Contains(package.Disclosure));
}
Console.WriteLine("PASS LAUNCH package denial never starts");
var calls = 0;
output = new StringWriter();
Check(PackageConfirmation.ApproveAndStart(package, new StringReader("YES\n"), output,
    () => { calls++; return true; }));
Check(calls == 1 && output.ToString().Contains(package.Disclosure));
Console.WriteLine("PASS LAUNCH exact package YES starts callback");

var failedRead = new FailingBackend();
output = new StringWriter();
Check(RealSessionHost.Program.Run(argsForTest, new StringReader("YES\n"), output, failedRead) == 1);
Check(failedRead.Opens == 0 && !output.ToString().Contains("Type YES"));
Console.WriteLine("PASS LAUNCH saved selection failure stops before approval and open");

backend = new FakeBackend(selection);
Check(RealSessionHost.Program.Run(new[] { "--provider", "other", "--model", "fake-model", "--vault", "fake-vault" },
    new StringReader("YES\n"), new StringWriter(), backend) == 2);
Check(backend.Reads == 0 && backend.Opens == 0);
Console.WriteLine("PASS LAUNCH unsupported provider stops before settings and open");

backend = new FakeBackend(selection);
output = new StringWriter();
Check(RealSessionHost.Program.Run(argsForTest, new StringReader("YES\n"), output, backend) == 1);
Check(backend.LastRequest is not null && backend.LastRequest.Selection == selection &&
    backend.LastRequest.SourceVaultPath == Path.GetFullPath("fake-vault"));
Check(output.ToString().Contains("no fallback was attempted"));
Console.WriteLine("PASS LAUNCH approved exact request survives backend failure without fallback");

var directory = Path.Combine(Path.GetTempPath(), "scryer-selection-test-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(directory);
try
{
    var store = new Scryer.ProviderSelectionStore(directory);
    Task<RequestedSelection> ReadStore()
    {
        var value = store.Load();
        return Task.FromResult(new RequestedSelection(value.Provider ?? "", value.ChatGptModel ?? ""));
    }
    void RejectSaved()
    {
        try { SavedLaunch.Resolve("synthetic-vault", ReadStore); throw new Exception("Unexpected selection accepted."); }
        catch (Exception ex) when (ex is InvalidOperationException or System.Text.Json.JsonException) { }
    }
    RejectSaved(); // Missing store has legacy OpenRouter default, never a desktop fallback.
    File.WriteAllText(Path.Combine(directory, "provider-selection.json"), "{");
    RejectSaved();
    store.Save(new("openrouter", null));
    RejectSaved();
    store.Save(new(null, null));
    RejectSaved();
    store.Save(new("chatgpt", "bad model"));
    RejectSaved();
    Console.WriteLine("PASS BRIDGE missing corrupt unsupported disconnected and invalid selection fail closed");
    store.Save(new("chatgpt", "synthetic-exact-model"));
    var resolved = SavedLaunch.Resolve("synthetic-vault", ReadStore);
    Check(resolved.Selection == new RequestedSelection("chatgpt", "synthetic-exact-model") &&
        resolved.SourceVaultPath == Path.GetFullPath("synthetic-vault"));
    store.Save(new("chatgpt", "changed-model"));
    var changingBackend = new BridgeBackend(ReadStore);
    await using (var lifecycle = new StartupLifecycle(resolved, changingBackend))
    {
        try { await lifecycle.PrepareAsync(); throw new Exception("Changed selection accepted."); }
        catch (InvalidOperationException) { }
        Check(changingBackend.Compiles == 0);
    }
    Check(SavedLaunch.Guidance.Contains("--offline") && SavedLaunch.Guidance.Contains("recovery marker"));
    Console.WriteLine("PASS BRIDGE exact saved snapshot rechecked before approval");
}
finally { Directory.Delete(directory, true); }
var workspace = Path.Combine(Path.GetTempPath(), "scryer-dev-source-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(Path.Combine(workspace, "Contents", "Orr"));
try
{
    var dev = SavedLaunch.ResolveDevelopment(workspace, () => Task.FromResult(selection));
    Check(dev.DevelopmentCompile && dev.SourceVaultPath == Path.GetFullPath(Path.Combine(workspace, "Contents")) &&
        dev.Selection == selection);
    var devBackend = new BridgeBackend(() => Task.FromResult(selection));
    await using (var lifecycle = new StartupLifecycle(dev, devBackend))
    {
        await lifecycle.PrepareAsync();
        await lifecycle.CompileAsync(false);
        Check(devBackend.Compiles == 0);
    }
    Console.WriteLine("PASS DEV source is workspace Contents and decline never compiles");
    Directory.Delete(Path.Combine(workspace, "Contents"), true);
    var reads = 0;
    try
    {
        SavedLaunch.ResolveDevelopment(workspace, () => { reads++; return Task.FromResult(selection); });
        throw new Exception("Missing development source accepted.");
    }
    catch (DevelopmentSourceException ex)
    {
        Check(ex.Message.Contains(Path.GetFullPath(Path.Combine(workspace, "Contents"))) &&
            ex.Message.Contains("No fallback") && reads == 0);
    }
    try
    {
        await new DesktopStartupBackend().CompileAsync(dev);
        throw new Exception("Disappeared development source accepted.");
    }
    catch (DevelopmentSourceException) { }
    Console.WriteLine("PASS DEV missing or disappeared source fails without fallback");
}
finally { Directory.Delete(workspace, true); }
await StartupLifecycleTests.RunAsync();
LegacyImportTests.Run();
StartupFailureTests.Run();
Console.WriteLine("Offline host checks passed.");

sealed class FakeBackend(RequestedSelection saved) : IHostBackend
{
    public int Opens { get; private set; }
    public int Reads { get; private set; }
    public LaunchRequest? LastRequest { get; private set; }
    public Task<RequestedSelection> ReadSavedSelectionAsync() { Reads++; return Task.FromResult(saved); }
    public Task<IHostedSession> OpenVerifiedAsync(LaunchRequest request)
    {
        Opens++;
        LastRequest = request;
        throw new InvalidOperationException("Synthetic stop before UI.");
    }
}

sealed class FailingBackend : IHostBackend
{
    public int Opens { get; private set; }
    public Task<RequestedSelection> ReadSavedSelectionAsync() => throw new InvalidOperationException("Synthetic failure");
    public Task<IHostedSession> OpenVerifiedAsync(LaunchRequest request) { Opens++; throw new InvalidOperationException(); }
}

sealed class BridgeBackend(Func<Task<RequestedSelection>> read) : IStartupBackend
{
    public int Compiles { get; private set; }
    public Task<RequestedSelection> ReadSavedSelectionAsync() => read();
    public Task<IStartupPackage> CompileAsync(LaunchRequest request) { Compiles++; throw new Exception(); }
    public Task<IHostedSession> StartAsync(LaunchRequest request, IStartupPackage package) => throw new Exception();
}
