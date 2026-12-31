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
    private bool canCancel;
    private CancellationTokenSource? cancellation;
    private readonly Dictionary<string, string> modelDrafts = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, IReadOnlyList<DiscoveredModel>> discovered = new(StringComparer.OrdinalIgnoreCase);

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
            content.Children.Add(message);
            AddCancelControl();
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
            content.Children.Add(new TextBlock { Text = activeName == name ? "Status: Currently active" : "Status: Currently inactive", TextWrapping = TextWrapping.Wrap });
            if (ProviderMenuPresentation.PlatformState(provider) is { } platformState)
                content.Children.Add(new TextBlock { Text = platformState, TextWrapping = TextWrapping.Wrap });
            content.Children.Add(new TextBlock { Text = ProviderMenuPresentation.AccountState(provider, snapshot.RecoveryRequired), TextWrapping = TextWrapping.Wrap });
            if (activeName == name || ProviderMenuPresentation.CanSwitch(provider, snapshot.RecoveryRequired))
            {
                var select = MenuButton(activeName == name ? "Go offline" : $"Switch to {name}", canChange);
                if (activeName == name) select.Click += async (_, _) => await GoOffline();
                else select.Click += async (_, _) => await Switch(provider.Provider);
                content.Children.Add(select);
            }
            if (ProviderMenuPresentation.CanConnect(provider, snapshot.RecoveryRequired))
            {
                var setup = MenuButton($"Connect {name}", canChange);
                setup.Click += async (_, _) => await Connect(provider.Provider);
                content.Children.Add(new TextBlock { Text = "Connect opens a browser and contacts the provider. Canceling cannot undo a remote approval. Connecting alone does not select a model or enable scrying.", TextWrapping = TextWrapping.Wrap });
                content.Children.Add(setup);
            }
            else if (!provider.HasLocalCredential && saved is null && !provider.SupportsConnection && !snapshot.RecoveryRequired)
                content.Children.Add(new TextBlock { Text = "Account setup is not available in this host.", TextWrapping = TextWrapping.Wrap });
            if (ProviderMenuPresentation.CanRemove(provider, snapshot.RecoveryRequired))
            {
                var remove = MenuButton(name == "OpenRouter" ? "Remove saved key" : "Sign out and revoke", canChange);
                remove.Click += async (_, _) => await Remove(provider.Provider);
                content.Children.Add(remove);
            }
            else if ((saved is not null || provider.HasLocalCredential) && !provider.SupportsRemoval)
                content.Children.Add(new TextBlock { Text = "Removal is not available in this host.", TextWrapping = TextWrapping.Wrap });
            if (saved is not null || provider.HasLocalCredential)
            {
                content.Children.Add(new TextBlock { Text = saved is null ? "Model: None selected" : $"Model: {saved.Model}", TextWrapping = TextWrapping.Wrap });
                if (ProviderMenuPresentation.CanChooseModel(provider, snapshot.RecoveryRequired))
                {
                    var model = new TextBox { PlaceholderText = "Exact model ID", Text = modelDrafts.GetValueOrDefault(provider.Provider) ?? saved?.Model, Foreground = InterfaceThemes.Player[1].Text, Background = InterfaceThemes.Player[1].State, IsEnabled = canChange };
                    model.TextChanged += (_, _) => modelDrafts[provider.Provider] = model.Text ?? "";
                    var change = MenuButton(saved is null ? "Select model and use provider" : "Change model and use provider", canChange);
                    change.Click += async (_, _) => await ChangeModel(provider.Provider, model.Text);
                    content.Children.Add(new TextBlock { Text = "Enter an exact model ID. Applying it selects this provider after approval.", TextWrapping = TextWrapping.Wrap });
                    content.Children.Add(model);
                    if (provider.ModelDiscovery == ModelDiscoverySupport.Available && provider.HasLocalCredential)
                    {
                        var browse = MenuButton("Find available models", canChange);
                        browse.Click += async (_, _) => await Discover(provider.Provider);
                        content.Children.Add(browse);
                        if (discovered.TryGetValue(provider.Provider, out var options) && options.Count > 0)
                        {
                            var list = new ComboBox
                            {
                                ItemsSource = options.Select(m => m.Id).ToArray(),
                                PlaceholderText = "Choose a model",
                                Foreground = InterfaceThemes.Player[1].Text,
                                Background = InterfaceThemes.Player[1].State,
                                IsEnabled = canChange
                            };
                            list.SelectionChanged += (_, _) => { if (list.SelectedItem is string id) model.Text = id; };
                            content.Children.Add(list);
                            content.Children.Add(new TextBlock { Text = "This list may be incomplete; model availability and prices may change.", TextWrapping = TextWrapping.Wrap });
                        }
                    }
                    else content.Children.Add(new TextBlock { Text = "Model discovery is unavailable; enter an exact model ID.", TextWrapping = TextWrapping.Wrap });
                    content.Children.Add(change);
                }
                else content.Children.Add(new TextBlock { Text = "Changing the model is not available.", TextWrapping = TextWrapping.Wrap });
            }
            }
        }
        AddCancelControl();
        content.Children.Add(message);
        var close = MenuButton("Close", !busy);
        close.Click += (_, _) => closePanel();
        content.Children.Add(close);
    }

    private void closePanel() => close();

    private void AddCancelControl()
    {
        if (!busy || cancellation is null || !canCancel) return;
        var cancel = MenuButton("Cancel operation");
        cancel.Click += (_, _) => { cancellation?.Cancel(); cancel.IsEnabled = false; };
        content.Children.Add(cancel);
    }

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

    private async Task Connect(string provider)
    {
        busy = true; canCancel = true; cancellation = new(); message.Text = "Connecting. Continue in your browser."; Refresh();
        var operation = cancellation;
        try
        {
            var progress = new Progress<ProviderOperationProgress>(p =>
            {
                if (shuttingDown || !ReferenceEquals(cancellation, operation)) return;
                canCancel = p.CanCancel;
                message.Text = p.CanCancel ? "Connecting. Canceling cannot undo a remote approval." : "Saving credentials. This step cannot be canceled.";
                Refresh();
            });
            var result = await settings.ConnectAccountAsync(provider, progress, cancellation.Token);
            message.Text = result.Status == ProviderOperationStatus.Succeeded
                ? "Connected. Choose a model to use this provider."
                : $"Connection result: {result.Status}. Check the current provider and account status.";
        }
        catch (OperationCanceledException) { message.Text = "Connection canceled. A remote approval may still need to be revoked."; }
        catch { message.Text = "Connection failed. Check the current provider and account status."; }
        finally { cancellation?.Dispose(); cancellation = null; canCancel = false; busy = false; if (!shuttingDown) { Refresh(); changed(); } }
    }

    private async Task ChangeModel(string provider, string? model)
    {
        if (string.IsNullOrWhiteSpace(model)) { message.Text = "Enter an exact model ID."; return; }
        await PrepareAndActivate(token => settings.PrepareSavedModelChangeAsync(new(provider, model.Trim()), null, token));
    }

    private async Task Discover(string provider)
    {
        busy = true; message.Text = ""; Refresh();
        try
        {
            var d = settings.GetModelDiscoveryDisclosure(provider);
            var dialog = new Window { Title = "Find models", Width = 520, Height = 400 };
            StyleDialog(dialog);
            var panel = new StackPanel { Spacing = 12, Margin = new Thickness(20) };
            panel.Children.Add(new TextBlock
            {
                Text = $"Contact {d.Recipient} to find models for {d.Provider}?\n\nPotentially sent: {string.Join(", ", d.PotentiallyTransmittedData)}\n\nMay refresh credentials: {(d.MayRefreshCredentials ? "Yes" : "No")}\nMay make account requests: {(d.MayMakeAccountRequests ? "Yes" : "No")}\nResults may be incomplete: {(d.ResultsMayBeIncomplete ? "Yes" : "No")}\nAvailability and prices may change: {(d.AvailabilityAndPricesMayChange ? "Yes" : "No")}\n\n{(d.MayRefreshCredentials ? "An interrupted credential refresh can require independent recovery before provider use. " : "")}Finding models does not approve provider use or guarantee prices.",
                TextWrapping = TextWrapping.Wrap
            });
            var allow = MenuButton("Allow network request");
            var deny = MenuButton("Cancel");
            allow.Click += (_, _) => dialog.Close(true);
            deny.Click += (_, _) => dialog.Close(false);
            panel.Children.Add(allow); panel.Children.Add(deny);
            dialog.Content = new ScrollViewer { Content = panel };
            var authorized = await dialog.ShowDialog<bool>(owner);
            if (shuttingDown) return;
            if (!authorized) { message.Text = "Model discovery canceled; no request was made."; return; }
            discovered.Remove(provider);
            cancellation = new(); canCancel = true;
            message.Text = "Finding models. Canceling cannot retract a request already sent.";
            Refresh();
            var result = await settings.DiscoverModelsAsync(provider, true, cancellation.Token);
            if (shuttingDown) return;
            if (result.Status == ProviderOperationStatus.RecoveryRequired)
            {
                message.Text = "Recovery required. Remain offline and seek independent review; do not retry or delete credentials.";
                return;
            }
            if (cancellation.IsCancellationRequested) { message.Text = "Model discovery canceled."; return; }
            if (result.Status == ProviderOperationStatus.Succeeded)
            {
                discovered[provider] = result.Models.ToArray();
                message.Text = result.Models.Count == 0 ? "No models were returned. You can enter an exact model ID." : "Choose a model or enter an exact model ID. This does not activate it.";
            }
            else message.Text = $"Could not find models: {result.Status}. You can enter an exact model ID.";
        }
        catch (OperationCanceledException) { message.Text = "Model discovery canceled; a sent request cannot be retracted."; }
        catch { message.Text = "Could not find models. You can enter an exact model ID."; }
        finally { cancellation?.Dispose(); cancellation = null; canCancel = false; busy = false; if (!shuttingDown) { Refresh(); changed(); } }
    }

    private async Task PrepareAndActivate(Func<CancellationToken, Task<PreparationResult>> prepare)
    {
        busy = true; canCancel = true; cancellation = new(); message.Text = ""; Refresh();
        Guid? pendingProposal = null;
        try
        {
            var result = await prepare(cancellation.Token);
            var canceled = cancellation.IsCancellationRequested || shuttingDown;
            cancellation.Dispose(); cancellation = null; Refresh();
            if (result.Proposal is { } prepared) pendingProposal = prepared.Id;
            if (result.Status == ProviderOperationStatus.RecoveryRequired)
            {
                message.Text = "Recovery required. Remain offline and seek independent review; do not retry or delete credentials.";
                return;
            }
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
            cancellation?.Dispose(); cancellation = null; canCancel = false;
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
            discovered.Remove(provider);
            modelDrafts.Remove(provider);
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
