using Scryer;

internal static class CliSessionTests
{
    public static async Task RunAsync(string root)
    {
        await Scenario(Path.Combine(root, "session-success"), true, true, false);
        await Scenario(Path.Combine(root, "session-login-fail"), false, true, false);
        await Scenario(Path.Combine(root, "session-logout-fail"), true, false, false);
        await Scenario(Path.Combine(root, "session-refresh-fail"), true, true, true);
        var exceptional = Path.Combine(root, "session-throws");
        try
        {
            await CliProviderLease.RunStandaloneAsync(exceptional,
                (_, _) => Task.FromException<int>(new InvalidOperationException("synthetic")));
        }
        catch (InvalidOperationException) { }
        using (new ProviderConfigurationStore(exceptional).AcquireLease()) { }
        Console.WriteLine("CLI SESSION releases lease after unhandled failure");
    }

    private static async Task Scenario(string directory, bool loginSucceeds, bool logoutSucceeds, bool refreshFails)
    {
        Directory.CreateDirectory(directory);
        var selectionStore = new ProviderSelectionStore(directory);
        selectionStore.Save(new(null, null));
        var loginCalls = 0;
        var logoutCalls = 0;
        var providerCalls = 0;
        var recoveryStopped = false;
        var connectedSelectionObserved = false;
        var script = refreshFails ? "connect\n3\nscry synthetic\nexit\n"
            : "connect\n3\nconnect\n6\ny\nexit\n";
        var input = new ObservedReader(script, line =>
        {
            if (line is "scry synthetic" or "6")
                connectedSelectionObserved = selectionStore.Load() == new ProviderSelection("chatgpt", "fixture-model");
        });
        var output = new StringWriter();
        var configurationStore = new ProviderConfigurationStore(directory);
        await CliProviderLease.RunStandaloneAsync(directory, (configuration, lease) =>
        {
            var writes = new CliProtectedWrites(configuration, lease);
            var selected = new SelectedComposer(writes.EnsureHealthy);
            CliProviderSession? session = null;
            var composer = new FixtureComposer(() =>
            {
                providerCalls++;
                if (refreshFails)
                {
                    File.WriteAllText(Path.Combine(directory, ProviderConfigurationStore.FileName + ".recovery"), "synthetic");
                    throw new ScryException("synthetic refresh failure");
                }
            });
            bool AuthOutcome(bool success)
            {
                if (!configuration.RecoveryRequired) throw new Exception("Auth started without marker.");
                var excluded = false;
                try { using var other = configurationStore.AcquireLease(); }
                catch (IOException) { excluded = true; }
                if (!excluded) throw new Exception("Auth started without exclusive lease.");
                return success;
            }
            ProviderPrepared? Prepare(string provider, string model, bool force)
            {
                session!.RunCredentialOperation(() =>
                {
                    loginCalls++;
                    return Task.FromResult(AuthOutcome(loginSucceeds));
                });
                return new(composer, "fixture-model");
            }
            string Remove(string provider)
            {
                session!.RunCredentialOperation(() =>
                {
                    logoutCalls++;
                    return Task.FromResult(AuthOutcome(logoutSucceeds));
                });
                return "synthetic signed out";
            }
            var chatSettings = ChatGptModelSettings.Load(directory);
            var provisional = new ProvisionalDisplay(output, _ => false);
            session = new CliProviderSession(writes, selectionStore, selectionStore.Load(), selected,
                "openrouter/free", Prepare, Remove, _ => composer, new ProviderReasoningSettings(),
                chatSettings, provisional, input, output, true, true);
            var shell = new Shell(output, null, new FixtureLookup(selected), providerConnection: session.Manage);
            try { new InteractiveSession(input, output, shell, ensureProviderHealthy: writes.EnsureHealthy).Run(); }
            catch (CliProviderRecoveryException) { recoveryStopped = true; }
            return Task.FromResult(0);
        });
        var shouldRecover = !loginSucceeds || !logoutSucceeds || refreshFails;
        Check(loginCalls == 1 && logoutCalls == (loginSucceeds && !refreshFails ? 1 : 0), "auth routing");
        if (loginSucceeds) Check(connectedSelectionObserved, "login persists exact selection before next action");
        Check(recoveryStopped == shouldRecover && configurationStore.RecoveryRequired == shouldRecover, "recovery outcome");
        if (!shouldRecover)
            Check(selectionStore.Load().Provider is null, "login and logout selection commits");
        else if (refreshFails)
            Check(providerCalls == 1, "failed refresh prevents follow-on call");
        using (configurationStore.AcquireLease()) { }
        Console.WriteLine("CLI SESSION synthetic " + Path.GetFileName(directory));
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception("CLI session " + message);
    }

    private sealed class FixtureComposer(Action invoke) : IEntryComposer
    {
        public IReadOnlyList<string> Select(StartSelectionRequest request) { invoke(); return []; }
        public EdgeWalkResponse Decide(EdgeWalkRequest request) { invoke(); return new(null, null, [], null); }
    }

    private sealed class FixtureLookup(SelectedComposer composer) : ILookup
    {
        public string Lookup(string inquiry)
        {
            composer.Select(new(inquiry, []));
            composer.Select(new(inquiry, []));
            return "synthetic";
        }
    }

    private sealed class ObservedReader(string text, Action<string?> observe) : StringReader(text)
    {
        public override string? ReadLine()
        {
            var line = base.ReadLine();
            observe(line);
            return line;
        }
    }
}
