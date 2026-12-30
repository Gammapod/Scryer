using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Scryer.Desktop.View;

// UI-only browser host: imported packages remain local to this runtime's virtual filesystem.
internal sealed class EnginePanel : UserControl
{
    private readonly Button choose = new() { Content = "Choose local SQLite package" };
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly ContentControl sessionSlot = new();
    private readonly CancellationTokenSource closed = new();
    private OfflineEngineHost? host;
    private string? packagePath;
    private bool busy;

    internal EnginePanel()
    {
        var info = new TextBlock
        {
            Text = "OFFLINE FIXTURE: no provider or credentials. Selected files are processed locally in browser memory/virtual filesystem. " +
                "Browser privacy and erasure are not guaranteed. Selecting a file does not authorize provider transfer. 32 MiB limit.",
            TextWrapping = TextWrapping.Wrap
        };
        var bar = new StackPanel { Margin = new Thickness(10), Spacing = 6, Children = { info, choose, status } };
        var layout = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        layout.Children.Add(bar);
        Grid.SetRow(sessionSlot, 1);
        layout.Children.Add(sessionSlot);
        Content = layout;
        choose.Click += async (_, _) => await ChooseAsync();
        DetachedFromVisualTree += async (_, _) => await ShutdownAsync();
        LoadDefault();
    }

    private void LoadDefault()
    {
        var phase = "fixture copy";
        var path = PackageImport.NewPath();
        OfflineEngineHost? candidate = null;
        try
        {
            using (var resource = typeof(BrowserEngineApp).Assembly.GetManifestResourceStream("BrowserEngine.synthetic.sqlite")
                ?? throw new InvalidOperationException())
            using (var destination = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                resource.CopyTo(destination);
            candidate = new OfflineEngineHost(path, phase: current => phase = current);
            phase = "view construction";
            var view = new SessionView(candidate.Session);
            host = candidate;
            packagePath = path;
            sessionSlot.Content = view;
            status.Text = "Current package: bundled synthetic example.";
        }
        catch (Exception error)
        {
            if (candidate is not null) _ = candidate.DisposeAsync();
            status.Text = $"Synthetic offline engine failed at {phase} ({StartupDiagnostics.Kind(error)}). No provider was contacted.\n{StartupDiagnostics.Probe(path)}";
            PackageImport.TryDelete(path);
        }
    }

    private async Task ChooseAsync()
    {
        if (busy || closed.IsCancellationRequested) return;
        busy = true;
        choose.IsEnabled = false;
        sessionSlot.IsEnabled = false;
        string? candidatePath = null;
        OfflineEngineHost? candidate = null;
        SessionView? candidateView = null;
        var previousDrained = false;
        try
        {
            var storage = TopLevel.GetTopLevel(this)?.StorageProvider;
            if (storage is null || !storage.CanOpen) { status.Text = "File selection is unavailable in this browser."; return; }
            var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Select a local SQLite knowledge package", AllowMultiple = false });
            if (files.Count == 0) { status.Text = "Selection canceled; current package unchanged."; return; }
            using var file = files[0];
            closed.Token.ThrowIfCancellationRequested();
            var properties = await file.GetBasicPropertiesAsync();
            if (properties.Size is > PackageImport.MaxBytes) { status.Text = "Package exceeds 32 MiB; current package unchanged."; return; }
            closed.Token.ThrowIfCancellationRequested();
            candidatePath = PackageImport.NewPath();
            using (var input = await file.OpenReadAsync())
                await PackageImport.CopyAsync(input, candidatePath, closed.Token);
            closed.Token.ThrowIfCancellationRequested();
            candidate = new OfflineEngineHost(candidatePath, userSelected: true);
            candidateView = new SessionView(candidate.Session);
            closed.Token.ThrowIfCancellationRequested();
            // Drain the previous session before releasing its package. No automatic retries.
            if (host is not null)
            {
                await host.DisposeAsync();
                previousDrained = true;
                host = null;
                var previousPath = packagePath;
                packagePath = null;
                PackageImport.TryDelete(previousPath);
                sessionSlot.Content = null;
            }
            closed.Token.ThrowIfCancellationRequested();
            sessionSlot.Content = candidateView;
            host = candidate;
            packagePath = candidatePath;
            candidate = null;
            candidatePath = null;
            candidateView = null;
            status.Text = "Current package: user-selected local file. Scripted fixture responses only; no provider transfer.";
        }
        catch (OperationCanceledException) { if (!closed.IsCancellationRequested) status.Text = "Selection canceled; current package unchanged."; }
        catch (Exception)
        {
            if (!closed.IsCancellationRequested)
                status.Text = previousDrained
                    ? "Package switch failed after the previous session closed. Choose a package again or reload; no automatic retry."
                    : "Could not open the selected package (invalid, unsupported, too large, or unavailable). Current package unchanged; no retry.";
        }
        finally
        {
            candidateView?.Dispose();
            if (candidate is not null) await candidate.DisposeAsync();
            PackageImport.TryDelete(candidatePath);
            busy = false;
            if (!closed.IsCancellationRequested) { choose.IsEnabled = true; sessionSlot.IsEnabled = true; }
        }
    }

    private async Task ShutdownAsync()
    {
        if (closed.IsCancellationRequested) return;
        closed.Cancel();
        if (sessionSlot.Content is SessionView view) view.Dispose();
        if (host is not null) await host.DisposeAsync();
        PackageImport.TryDelete(packagePath);
    }
}
