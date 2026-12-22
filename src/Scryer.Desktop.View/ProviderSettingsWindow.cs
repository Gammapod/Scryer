using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Scryer;

namespace Scryer.Desktop.View;

// This window only exposes operations explicitly advertised by the host.
internal sealed class ProviderSettingsWindow : UserControl
{
    private readonly IProviderSettingsCapabilities settings;
    private readonly Window owner;
    private readonly Action close;
    private readonly Action changed;
    private readonly StackPanel content = new() { Spacing = 10 };
    private readonly TextBlock message = new() { TextWrapping = TextWrapping.Wrap };
    private bool busy;
    private bool turnReady;
    private bool shuttingDown;
    private CancellationTokenSource? cancellation;

    public ProviderSettingsWindow(IProviderSettingsCapabilities settings, Window owner, Action close, Action changed, bool turnReady)
    {
        this.settings = settings;
        this.owner = owner;
        this.close = close;
        this.changed = changed;
        this.turnReady = turnReady;
        var amber = InterfaceThemes.Player[1];
        Background = amber.Background;
        Foreground = amber.Text;
        FontFamily = amber.Font;
        Focusable = true;
        Content = new Border
        {
            Background = amber.Background, BorderBrush = amber.Accent, BorderThickness = new Thickness(1),
            Padding = new Thickness(20),
            Child = new ScrollViewer { Content = content }
        };
        Refresh();
    }

    public void SetTurnReady(bool ready)
    {
        if (turnReady == ready) return;
        turnReady = ready;
        Refresh();
    }

    public void Shutdown()
    {
        shuttingDown = true;
        cancellation?.Cancel();
    }

    private void Refresh()
    {
        content.Children.Clear();
        content.Children.Add(new TextBlock { Text = "PROVIDER SETTINGS", FontWeight = FontWeight.Bold });
        ProviderCapabilitiesSnapshot snapshot;
        try { snapshot = settings.Snapshot(); }
        catch
        {
            content.Children.Add(new TextBlock { Text = "Provider settings could not be loaded." });
            var dismiss = MenuButton("Close", !busy);
            dismiss.Click += (_, _) => this.close();
            content.Children.Add(dismiss);
            return;
        }
        var activeName = ProviderMenuPresentation.ActiveName(snapshot);
        var canChange = !busy && turnReady && !snapshot.RecoveryRequired;
        if (!turnReady) content.Children.Add(new TextBlock { Text = "A turn is in progress. Settings can be changed when it finishes.", TextWrapping = TextWrapping.Wrap });
        content.Children.Add(new TextBlock { Text = $"Active provider: {activeName}", FontWeight = FontWeight.Bold, Foreground = InterfaceThemes.Player[1].Accent });
        if (snapshot.RecoveryRequired)
            content.Children.Add(new TextBlock { Text = "Recovery required: settings changes are blocked. Remain offline and seek independent review; do not retry or delete credentials.", TextWrapping = TextWrapping.Wrap });
        if (activeName == "Offline")
            content.Children.Add(new TextBlock { Text = "Scrying unavailable; Scouring still online.", TextWrapping = TextWrapping.Wrap });
        foreach (var name in new[] { "ChatGPT", "OpenRouter" })
        {
            content.Children.Add(new TextBlock { Text = name, FontSize = 18, FontWeight = FontWeight.Bold, Foreground = InterfaceThemes.Player[1].Accent, Margin = new Thickness(0, 16, 0, 0) });
            var provider = snapshot.Providers.FirstOrDefault(p => string.Equals(p.Provider, name, StringComparison.OrdinalIgnoreCase));
            if (provider is null)
            {
                content.Children.Add(new TextBlock { Text = "Unavailable in the current app configuration.", TextWrapping = TextWrapping.Wrap });
            }
            else
            {
            var saved = provider.SavedConfiguration;
            content.Children.Add(new TextBlock
            {
                Text = activeName == name ? "Status: Currently active" : saved is null ? "Status: No saved configuration" : "Status: Currently inactive",
                TextWrapping = TextWrapping.Wrap
            });
            if (activeName == name || (saved is not null && provider.SupportsSavedSwitch && provider.PlatformSupport == ProviderPlatformSupport.Supported))
            {
                var select = MenuButton(activeName == name ? "Go offline" : $"Switch to {name}", canChange);
                if (activeName == name) select.Click += async (_, _) => await GoOffline();
                else select.Click += async (_, _) => await Switch(provider.Provider);
                content.Children.Add(select);
            }
            if (saved is null && provider.SupportsNewAccount && provider.SupportsExactModelEntry && provider.PlatformSupport == ProviderPlatformSupport.Supported)
            {
                var model = new TextBox { Watermark = "Exact model ID", Foreground = InterfaceThemes.Player[1].Text, Background = InterfaceThemes.Player[1].State };
                var setup = MenuButton($"Connect {name}", canChange);
                setup.Click += async (_, _) => await Setup(provider.Provider, model.Text);
                content.Children.Add(model);
                content.Children.Add(new TextBlock { Text = "Setup opens a browser and contacts the provider. Canceling cannot undo a remote approval. Model discovery is unavailable; enter an exact model ID.", TextWrapping = TextWrapping.Wrap });
                content.Children.Add(setup);
            }
            else if (!provider.SupportsNewAccount)
                content.Children.Add(new TextBlock { Text = "Account setup is not available in this host.", TextWrapping = TextWrapping.Wrap });
            if (saved is not null && provider.SupportsRemoval && provider.PlatformSupport == ProviderPlatformSupport.Supported)
            {
                content.Children.Add(new TextBlock { Text = "Credentials: status not verified (configuration saved)", TextWrapping = TextWrapping.Wrap });
                var remove = MenuButton(name == "OpenRouter" ? "Remove saved key" : "Sign out and revoke", canChange);
                remove.Click += async (_, _) => await Remove(provider.Provider);
                content.Children.Add(remove);
            }
            else if (saved is not null && !provider.SupportsRemoval)
                content.Children.Add(new TextBlock { Text = "Removal is not available in this host.", TextWrapping = TextWrapping.Wrap });
            if (saved is not null)
            {
                content.Children.Add(new TextBlock { Text = $"Model: {saved.Model}", TextWrapping = TextWrapping.Wrap });
                content.Children.Add(MenuButton("Change model (not yet available)", false));
            }
            }
        }
        if (busy && cancellation is not null)
        {
            var cancel = MenuButton("Cancel preparation");
            cancel.Click += (_, _) => { cancellation.Cancel(); cancel.IsEnabled = false; };
            content.Children.Add(cancel);
        }
        content.Children.Add(message);
        var close = MenuButton("Close", !busy);
        close.Click += (_, _) => closePanel();
        content.Children.Add(close);
    }

    private void closePanel() => close();

    private static Button MenuButton(string text, bool enabled = true) => new()
    {
        Content = text, IsEnabled = enabled,
        Foreground = InterfaceThemes.Player[1].Text, Background = InterfaceThemes.Player[1].Button
    };

    private async Task GoOffline()
    {
        busy = true; message.Text = ""; Refresh();
        try
        {
            var result = await settings.SetOfflineAsync(CancellationToken.None);
            message.Text = result.Status == ProviderOperationStatus.Succeeded
                ? "Offline. Saved configurations are retained."
                : $"Could not go offline: {result.Status}. Previous configuration: {result.PriorConfiguration}.";
        }
        catch { message.Text = "Could not change provider settings. Check the current selection."; }
        finally { busy = false; if (!shuttingDown) { Refresh(); changed(); } }
    }

    private async Task Switch(string provider)
        => await PrepareAndActivate(token => settings.PrepareSavedSwitchAsync(provider, null, token));

    private async Task Setup(string provider, string? model)
    {
        if (string.IsNullOrWhiteSpace(model)) { message.Text = "Enter an exact model ID."; return; }
        await PrepareAndActivate(token => settings.PrepareNewAccountAsync(new(provider, model.Trim()), null, token));
    }

    private async Task PrepareAndActivate(Func<CancellationToken, Task<PreparationResult>> prepare)
    {
        busy = true; cancellation = new(); message.Text = ""; Refresh();
        Guid? pendingProposal = null;
        try
        {
            var result = await prepare(cancellation.Token);
            var canceled = cancellation.IsCancellationRequested || shuttingDown;
            cancellation.Dispose(); cancellation = null; Refresh();
            if (result.Proposal is { } prepared) pendingProposal = prepared.Id;
            if (canceled)
            {
                message.Text = "Preparation canceled. Any browser approval may still need to be revoked with the provider.";
                return;
            }
            if (result.Status != ProviderOperationStatus.Succeeded || result.Proposal is null)
            {
                message.Text = $"Could not prepare selection: {result.Status}. Previous configuration: {result.PriorConfiguration}.";
                return;
            }
            var proposal = result.Proposal;
            var disclosure = proposal.Disclosure;
            var dialog = new Window { Title = "Approve provider", Width = 520, Height = 400 };
            StyleDialog(dialog);
            var panel = new StackPanel { Spacing = 12, Margin = new Avalonia.Thickness(20) };
            panel.Children.Add(new TextBlock
            {
                Text = $"Provider: {disclosure.Configuration.Provider}\nModel: {disclosure.Configuration.Model}\nRecipient: {disclosure.Recipient}\n\nPotentially transmitted: {string.Join(", ", disclosure.PotentiallyTransmittedData)}\n\nAutomatic or multiple calls: {(disclosure.MayMakeAutomaticOrMultipleCalls ? "Yes" : "No")}\n\n{disclosure.PotentialCosts}",
                TextWrapping = TextWrapping.Wrap
            });
            var approve = MenuButton("Approve");
            var decline = MenuButton("Decline");
            approve.Click += (_, _) => dialog.Close(true);
            decline.Click += (_, _) => dialog.Close(false);
            panel.Children.Add(approve); panel.Children.Add(decline);
            dialog.Content = new ScrollViewer { Content = panel };
            var approved = await dialog.ShowDialog<bool>(owner);
            if (shuttingDown) return;
            if (!approved)
            {
                var declined = await settings.DeclineActivationAsync(proposal.Id);
                if (declined != ProviderOperationStatus.Busy) pendingProposal = null;
                message.Text = "Selection declined. Check the active configuration.";
                return;
            }
            message.Text = "Applying selection. Once commit begins it cannot be canceled.";
            Refresh();
            var activation = await settings.ApproveActivationAsync(proposal.Id, null, CancellationToken.None);
            if (activation.Status != ProviderOperationStatus.Busy) pendingProposal = null;
            message.Text = activation.Status == ProviderOperationStatus.Succeeded
                ? "Provider selected."
                : $"Selection failed: {activation.Status}. Previous configuration: {activation.PriorConfiguration}.";
        }
        catch { message.Text = "Provider selection failed. Check the active configuration."; }
        finally
        {
            cancellation?.Dispose(); cancellation = null;
            if (pendingProposal is { } id)
            {
                try { await settings.DeclineActivationAsync(id); }
                catch { /* The host owns proposal expiry and recovery. */ }
            }
            busy = false; if (!shuttingDown) { Refresh(); changed(); }
        }
    }

    private async Task Remove(string provider)
    {
        busy = true; message.Text = ""; Refresh();
        Guid? pending = null;
        try
        {
            var result = await settings.PrepareRemovalAsync(provider, CancellationToken.None);
            if (result.Status != ProviderOperationStatus.Succeeded || result.Proposal is null)
            {
                message.Text = $"Could not prepare removal: {result.Status}.";
                return;
            }
            var proposal = result.Proposal;
            pending = proposal.Id;
            if (shuttingDown) return;
            var d = proposal.Disclosure;
            var dialog = new Window { Title = "Confirm removal", Width = 520, Height = 380 };
            StyleDialog(dialog);
            var panel = new StackPanel { Spacing = 12, Margin = new Avalonia.Thickness(20) };
            panel.Children.Add(new TextBlock
            {
                Text = $"Remove {d.Provider}?\n\nLocal: {d.LocalDeletion}\n\nRemote: {d.RemoteRevocation}\n\n{(d.IndependentEnvironmentCredentialMayRemain ? "An independent environment credential may remain.\n\n" : "")}{d.UserAction}",
                TextWrapping = TextWrapping.Wrap
            });
            var confirm = MenuButton("Remove");
            var decline = MenuButton("Cancel");
            confirm.Click += (_, _) => dialog.Close(true);
            decline.Click += (_, _) => dialog.Close(false);
            panel.Children.Add(confirm); panel.Children.Add(decline);
            dialog.Content = new ScrollViewer { Content = panel };
            var confirmed = await dialog.ShowDialog<bool>(owner);
            if (shuttingDown) return;
            if (!confirmed)
            {
                var declined = await settings.DeclineRemovalAsync(proposal.Id);
                if (declined != ProviderOperationStatus.Busy) pending = null;
                message.Text = "Removal canceled.";
                return;
            }
            message.Text = "Removing configuration. An operation already sent cannot be undone.";
            Refresh();
            var removal = await settings.ConfirmRemovalAsync(proposal.Id, null, CancellationToken.None);
            if (removal.Status != ProviderOperationStatus.Busy) pending = null;
            message.Text = $"Removal: {removal.Status}. Local: {removal.Local}. Remote: {removal.Remote}. Previous configuration: {removal.PriorConfiguration}." +
                (removal.Remote == RemoteRevocationOutcome.UserActionRequired ? $" {d.UserAction}" : "");
        }
        catch { message.Text = "Removal failed. Check the current configuration and remote access status."; }
        finally
        {
            if (pending is { } id)
                try { await settings.DeclineRemovalAsync(id); } catch { }
            busy = false; if (!shuttingDown) { Refresh(); changed(); }
        }
    }

    private static void StyleDialog(Window dialog)
    {
        var amber = InterfaceThemes.Player[1];
        dialog.Background = amber.Background;
        dialog.Foreground = amber.Text;
        dialog.FontFamily = amber.Font;
    }
}
