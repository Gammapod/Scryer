using RealSessionHost;
using Scryer;

internal static class LegacyImportTests
{
    internal static void Run()
    {
        var originalError = Console.Error;
        using (var errors = new StringWriter())
        {
            try
            {
                Console.SetError(errors);
                Check(RealSessionHost.Program.Main(["--settings"]) == 2);
                Check(RealSessionHost.Program.Main(["--offline", "--settings"]) == 2);
                Check(RealSessionHost.Program.Main(["--provider", "chatgpt", "--model", "model", "--vault", "fixture"]) == 2);
            }
            finally { Console.SetError(originalError); }
            Check(errors.ToString().Contains("--settings is retired", StringComparison.Ordinal) &&
                errors.ToString().Contains("--provider is no longer supported", StringComparison.Ordinal));
        }
        var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Temp", "opencode", "scryer-import-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var store = new ProviderConfigurationStore(directory);
            File.WriteAllText(Path.Combine(directory, "provider-selection.json"),
                """{"Provider":"chatgpt","ChatGptModel":"synthetic-model"}""");
            Check(LegacyDesktopImport.ResolveSnapshot(directory, _ => throw new Exception("Unexpected import prompt"),
                allowLegacyImport: false).Configuration is null && store.LoadIfPresent() is null);
            Console.WriteLine("MAC-ROUTER skips Windows legacy import without writing");
            Check(RealSessionHost.Program.InterpretLegacyImportAnswer(6));
            Check(!RealSessionHost.Program.InterpretLegacyImportAnswer(7));
            foreach (var answer in new[] { 0, 2, -1 })
            {
                try
                {
                    LegacyDesktopImport.ResolveSnapshot(directory, _ => RealSessionHost.Program.InterpretLegacyImportAnswer(answer));
                    throw new Exception("Dismissed confirmation accepted.");
                }
                catch (InvalidOperationException) { }
                Check(store.LoadIfPresent() is null);
            }
            var declined = LegacyDesktopImport.Resolve(directory, _ => false);
            Check(declined == new RequestedSelection("offline", "") && store.LoadIfPresent() == DurableProviderConfiguration.Offline);
            Check(LegacyDesktopImport.Resolve(directory, _ => throw new Exception("Unexpected repeat prompt")) == declined);
            var corruptDir = Path.Combine(directory, "corrupt");
            Directory.CreateDirectory(corruptDir);
            File.WriteAllText(Path.Combine(corruptDir, ProviderConfigurationStore.FileName), "{");
            File.WriteAllText(Path.Combine(corruptDir, "provider-selection.json"),
                """{"Provider":"chatgpt","ChatGptModel":"synthetic-model"}""");
            try
            {
                LegacyDesktopImport.Resolve(corruptDir, _ => throw new Exception("Corruption must not prompt"));
                throw new Exception("Corrupt desktop configuration accepted.");
            }
            catch (InvalidDataException) { }
            Check(File.ReadAllText(Path.Combine(corruptDir, ProviderConfigurationStore.FileName)) == "{");
            var emptyDir = Path.Combine(directory, "empty");
            Check(LegacyDesktopImport.Resolve(emptyDir, _ => throw new Exception("Missing legacy must not prompt")) == declined);
            Check(new ProviderConfigurationStore(emptyDir).LoadIfPresent() is null);
            Check(LegacyDesktopImport.ResolveSnapshot(emptyDir, _ => throw new Exception()).Configuration is null);
            Check(LegacyDesktopImport.ResolveSnapshot(directory, _ => throw new Exception()).Configuration == DurableProviderConfiguration.Offline);
            var importDir = Path.Combine(directory, "approved");
            Directory.CreateDirectory(importDir);
            File.WriteAllText(Path.Combine(importDir, "provider-selection.json"),
                """{"Provider":"chatgpt","ChatGptModel":"synthetic-model"}""");
            var imported = LegacyDesktopImport.Resolve(importDir, model => model == "synthetic-model");
            Check(imported == new RequestedSelection("chatgpt", "synthetic-model"));
            Check(new ProviderConfigurationStore(importDir).Load() == new DurableProviderConfiguration("chatgpt", "synthetic-model", null));
            Check(LegacyDesktopImport.Resolve(importDir, _ => throw new Exception("Unexpected prompt")) == imported);

            var other = Path.Combine(directory, "race");
            Directory.CreateDirectory(other);
            File.WriteAllText(Path.Combine(other, "provider-selection.json"),
                """{"Provider":"chatgpt","ChatGptModel":"synthetic-model"}""");
            try
            {
                LegacyDesktopImport.Resolve(other, _ =>
                {
                    new ProviderConfigurationStore(other).Save(new("openrouter", null, "other-model"));
                    return true;
                });
                throw new Exception("Changed configuration accepted.");
            }
            catch (InvalidOperationException) { }
            Check(new ProviderConfigurationStore(other).Load().SelectedProvider == "openrouter");
            var declinedRace = Path.Combine(directory, "declined-race");
            Directory.CreateDirectory(declinedRace);
            File.WriteAllText(Path.Combine(declinedRace, "provider-selection.json"),
                """{"Provider":"chatgpt","ChatGptModel":"synthetic-model"}""");
            try
            {
                LegacyDesktopImport.Resolve(declinedRace, _ =>
                {
                    new ProviderConfigurationStore(declinedRace).Save(new("openrouter", null, "other-model"));
                    return false;
                });
                throw new Exception("Changed configuration overwritten on decline.");
            }
            catch (InvalidOperationException) { }
            Check(new ProviderConfigurationStore(declinedRace).Load().SelectedProvider == "openrouter");
            foreach (var approve in new[] { true, false })
            foreach (var race in new[] { "recovery", "lease", "same" })
            {
                var raceDir = Path.Combine(directory, Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(raceDir);
                File.WriteAllText(Path.Combine(raceDir, "provider-selection.json"),
                    """{"Provider":"chatgpt","ChatGptModel":"synthetic-model"}""");
                var raceStore = new ProviderConfigurationStore(raceDir);
                ProviderConfigurationStore.ProviderLease? competingLease = null;
                string? intervening = null;
                try
                {
                    try
                    {
                        LegacyDesktopImport.Resolve(raceDir, _ =>
                        {
                            if (race == "recovery")
                                File.WriteAllText(Path.Combine(raceDir, ProviderConfigurationStore.FileName + ".recovery"), "synthetic");
                            else if (race == "lease")
                                competingLease = raceStore.AcquireLease();
                            else
                            {
                                raceStore.Save(approve
                                    ? new("chatgpt", "synthetic-model", null)
                                    : DurableProviderConfiguration.Offline);
                                intervening = File.ReadAllText(Path.Combine(raceDir, ProviderConfigurationStore.FileName));
                            }
                            return approve;
                        });
                        throw new Exception("Import race unexpectedly accepted.");
                    }
                    catch (Exception ex) when (ex is InvalidOperationException or IOException) { }
                    if (race == "same")
                        Check(File.ReadAllText(Path.Combine(raceDir, ProviderConfigurationStore.FileName)) == intervening);
                    else
                        Check(raceStore.LoadIfPresent() is null);
                    if (race == "recovery")
                        Check(File.Exists(Path.Combine(raceDir, ProviderConfigurationStore.FileName + ".recovery")));
                }
                finally { competingLease?.Dispose(); }
            }
            foreach (var approve in new[] { true, false })
            foreach (var remove in new[] { true, false })
            {
                var legacyRace = Path.Combine(directory, Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(legacyRace);
                var legacyFile = Path.Combine(legacyRace, "provider-selection.json");
                File.WriteAllText(legacyFile, """{"Provider":"chatgpt","ChatGptModel":"synthetic-model"}""");
                try
                {
                    LegacyDesktopImport.Resolve(legacyRace, _ =>
                    {
                        if (remove) File.Delete(legacyFile);
                        else File.WriteAllText(legacyFile, """{"Provider":"chatgpt","ChatGptModel":"different-model"}""");
                        return approve;
                    });
                    throw new Exception("Changed legacy selection accepted.");
                }
                catch (InvalidOperationException) { }
                Check(new ProviderConfigurationStore(legacyRace).LoadIfPresent() is null);
            }
        }
        finally { Directory.Delete(directory, true); }
        Console.WriteLine("PASS legacy import approval, decline, and intervening configuration");
    }

    private static void Check(bool condition)
    {
        if (!condition) throw new Exception("Legacy import check failed.");
    }
}
