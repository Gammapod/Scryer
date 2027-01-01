using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.Automation;
using Scryer;

namespace Scryer.Desktop.View;

// This window only exposes operations explicitly advertised by the host.
internal sealed class ProviderSettingsWindow : UserControl
{
    private readonly IProviderSettingsCapabilities settings;
    private readonly Window owner;
    private readonly Action close;
    private readonly Action changed;
    private readonly Func<EditorialMetricsSnapshot?> metrics;
    private readonly StackPanel content = new() { Spacing = 10 };
    private readonly TextBlock message = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock title = new() { FontWeight = FontWeight.Bold };
    private readonly TextBlock active = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock notice = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Button back = MenuButton("Back");
    private readonly Button dismiss = MenuButton("Close");
    private readonly StackPanel operation = new() { Spacing = 5 };
    // Measure content against the available width so wrapped disclosures do not
    // expand the whole menu horizontally.
    private readonly ScrollViewer scroll = new() { HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
    private string? selectedProvider;
    private Vector overviewOffset;
    private bool busy;
    private bool turnReady;
    private bool shuttingDown;
    private bool canCancel;
    private CancellationTokenSource? cancellation;
    private readonly Dictionary<string, string> modelDrafts = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ModelDiscoveryResult> discovered = new(StringComparer.OrdinalIgnoreCase);
    private string maxInput = "", maxOutput = "";
    private bool zeroRates;

    public ProviderSettingsWindow(IProviderSettingsCapabilities settings, Window owner, Action close, Action changed, bool turnReady,
        Func<EditorialMetricsSnapshot?> metrics)
    {
        this.settings = settings;
        this.owner = owner;
        this.close = close;
        this.changed = changed;
        this.metrics = metrics;
        this.turnReady = turnReady;
        var amber = InterfaceThemes.Player[1];
        Background = amber.Background;
        Foreground = amber.Text;
        FontFamily = amber.Font;
        Focusable = true;
        back.Click += (_, _) =>
        {
            selectedProvider = null;
            message.Text = "";
            Refresh();
            Dispatcher.UIThread.Post(() =>
            {
                if (selectedProvider is null) scroll.Offset = overviewOffset;
            }, DispatcherPriority.Loaded);
        };
        dismiss.Click += (_, _) => this.close();
        var header = new DockPanel { LastChildFill = true };
        var navigation = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        navigation.Children.Add(back);
        navigation.Children.Add(dismiss);
        DockPanel.SetDock(navigation, Dock.Right);
        header.Children.Add(navigation);
        header.Children.Add(title);
        var top = new StackPanel { Spacing = 8, Children = { header, active, notice } };
        var root = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(top, Dock.Top);
        root.Children.Add(top);
        DockPanel.SetDock(operation, Dock.Bottom);
        root.Children.Add(operation);
        scroll.Content = content;
        root.Children.Add(scroll);
        Content = new Border
        {
            Background = amber.Background, BorderBrush = amber.Accent, BorderThickness = new Thickness(1),
            Padding = new Thickness(20),
            Child = root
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
        operation.Children.Clear();
        title.Text = selectedProvider is null ? "PROVIDER SETTINGS" : $"PROVIDER SETTINGS / {DisplayName(selectedProvider).ToUpperInvariant()}";
        back.IsVisible = selectedProvider is not null;
        back.IsEnabled = !busy;
        dismiss.IsEnabled = !busy;
        active.Text = "";
        notice.Text = "";
        ProviderCapabilitiesSnapshot snapshot;
        try { snapshot = settings.Snapshot(); }
        catch
        {
            content.Children.Add(new TextBlock { Text = "Provider settings could not be loaded." });
            AddCancelControl();
            operation.Children.Add(message);
            return;
        }
        var activeName = ProviderMenuPresentation.ActiveName(snapshot);
        var canChange = !busy && turnReady && !snapshot.RecoveryRequired;
        active.Text = snapshot.Active is null ? "Active: Offline" : $"Active: {DisplayName(activeName)} · {snapshot.Active.Model}";
        active.Foreground = InterfaceThemes.Player[1].Accent;
        if (snapshot.RecoveryRequired)
            notice.Text = "Recovery required: settings changes are blocked. Remain offline and seek independent review; do not retry or delete credentials.";
        else if (!turnReady) notice.Text = "A turn is in progress. Settings can be changed when it finishes.";
        notice.IsVisible = notice.Text.Length != 0;
        if (selectedProvider is null)
        {
            AddOverviewRow("Offline", activeName == "Offline" ? "Active" : "Inactive",
                "No provider-backed scrying. Saved configurations are retained.",
                null, false, null,
                activeName == "Offline" ? null : "Go offline", canChange, GoOffline);
            foreach (var name in new[] { "ChatGPT", "OpenRouter" })
            {
                var provider = snapshot.Providers.FirstOrDefault(p => string.Equals(p.Provider, name, StringComparison.OrdinalIgnoreCase));
                var state = ProviderMenuPresentation.OverviewState(provider, activeName == name, snapshot.RecoveryRequired);
                AddOverviewRow(DisplayName(name), state,
                    name == "ChatGPT" ? "Use a connected ChatGPT account." : "Use OpenRouter with a selected model.",
                    provider is null ? null : "Configure", !busy, () =>
                    {
                        overviewOffset = scroll.Offset;
                        selectedProvider = name;
                        message.Text = "";
                        Refresh();
                        scroll.Offset = default;
                        return Task.CompletedTask;
                    },
                    provider is not null && activeName != name &&
                        ProviderMenuPresentation.CanSwitch(provider, snapshot.RecoveryRequired)
                            ? "Switch" : null,
                    canChange, provider is null ? null : ProviderMenuPresentation.SavedSwitchAction(provider, Switch));
            }
            AddOverviewRow("ChatGPT API key", "Not available", "", null, false, null);
            AddOverviewRow("Anthropic API key", "Not available", "", null, false, null);
            AddOverviewRow("Local inference", "Not available", "", null, false, null);
        }
        else
        {
            var name = selectedProvider;
            var provider = snapshot.Providers.FirstOrDefault(p => string.Equals(p.Provider, name, StringComparison.OrdinalIgnoreCase));
            if (provider is null)
                content.Children.Add(new TextBlock { Text = "Unavailable in the current app configuration.", TextWrapping = TextWrapping.Wrap });
            else
            {
            var saved = provider.SavedConfiguration;
            if (name == "OpenRouter")
            {
                EditorialMetricsSnapshot? currentMetrics;
                try { currentMetrics = metrics(); } catch { currentMetrics = null; }
                var usage = ProviderUsagePresentation.Summarize(currentMetrics);
                static string Usage(decimal? value, int count, int total) =>
                    value is null ? $"unavailable (0/{total} turns)" : $"{value.Value:N0} tokens/turn ({count}/{total} turns)";
                content.Children.Add(new TextBlock
                {
                    Text = $"RECENT OBSERVED USAGE (up to 10 ended turns)\n" +
                        $"Input: {Usage(usage.AverageInput, usage.InputTurns, usage.EndedTurns)}\n" +
                        $"Output: {Usage(usage.AverageOutput, usage.OutputTurns, usage.EndedTurns)}\n" +
                        "Includes failed or interrupted turns when measured; missing call counts exclude a turn. " +
                        "Usage may reflect other models and is not a price or prediction.",
                    TextWrapping = TextWrapping.Wrap
                });
            }
            content.Children.Add(new TextBlock { Text = activeName == name ? "Status: Currently active" : "Status: Currently inactive", TextWrapping = TextWrapping.Wrap });
            if (ProviderMenuPresentation.PlatformState(provider) is { } platformState)
                content.Children.Add(new TextBlock { Text = platformState, TextWrapping = TextWrapping.Wrap });
            content.Children.Add(new TextBlock { Text = ProviderMenuPresentation.AccountState(provider, snapshot.RecoveryRequired), TextWrapping = TextWrapping.Wrap });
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
                    if (provider.ModelDiscovery == ModelDiscoverySupport.Available && provider.HasLocalCredential)
                    {
                        if (name == "OpenRouter")
                        {
                            discovered.TryGetValue(provider.Provider, out var result);
                            AddOpenRouterBrowser(result, model, canChange, provider.Provider);
                        }
                        else
                        {
                        var browse = MenuButton("Find available models", canChange);
                        browse.Click += async (_, _) => await Discover(provider.Provider);
                        content.Children.Add(browse);
                        if (discovered.TryGetValue(provider.Provider, out var result) && result.Models.Count > 0)
                        {
                            var list = new ComboBox
                            {
                                ItemsSource = result.Models.Select(m => m.Id).ToArray(),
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
                    }
                    else content.Children.Add(new TextBlock { Text = "Model discovery is unavailable; enter an exact model ID.", TextWrapping = TextWrapping.Wrap });
                    content.Children.Add(new TextBlock { Text = "Exact model ID (or select a result above). Applying it selects this provider after approval.", TextWrapping = TextWrapping.Wrap });
                    content.Children.Add(model);
                    if (name == "OpenRouter")
                    {
                        var freeNotice = new TextBlock
                        {
                            Text = OpenRouterPricePresentation.FreeUsageNotice,
                            Foreground = InterfaceThemes.Player[1].Text,
                            TextWrapping = TextWrapping.Wrap
                        };
                        void UpdateFreeNotice() => freeNotice.IsVisible =
                            OpenRouterPricePresentation.ShowFreeUsageNotice(model.Text,
                                discovered.TryGetValue(provider.Provider, out var catalog) ? catalog.Models : []);
                        model.TextChanged += (_, _) => UpdateFreeNotice();
                        UpdateFreeNotice();
                        content.Children.Add(freeNotice);
                    }
                    content.Children.Add(change);
                }
                else content.Children.Add(new TextBlock { Text = "Changing the model is not available.", TextWrapping = TextWrapping.Wrap });
            }
            }
        }
        AddCancelControl();
        operation.Children.Add(message);
    }

    private void AddOpenRouterBrowser(ModelDiscoveryResult? result, TextBox model, bool enabled, string provider)
    {
        content.Children.Add(new TextBlock
        {
            Text = $"MODEL PRICES · {(result?.RetrievedAt is { } time ? $"retrieved {time.ToLocalTime():g}" : "not yet retrieved")}\n" +
                "Indicative default token rates only, USD per million; other fees, routing and overrides may apply. " +
                "Prices and availability may change. Results may be incomplete; not a quote.",
            TextWrapping = TextWrapping.Wrap
        });
        var panel = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 8 };
        TextBox Field(string label, string value, int column, Action<string> update)
        {
            var box = new TextBox { Text = value, PlaceholderText = "Any", IsEnabled = enabled,
                Foreground = InterfaceThemes.Player[1].Text, Background = InterfaceThemes.Player[1].State };
            var field = new StackPanel { Spacing = 3, Children = { new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap }, box } };
            Grid.SetColumn(field, column);
            panel.Children.Add(field);
            box.TextChanged += (_, _) => update(box.Text ?? "");
            box.LostFocus += (_, _) =>
            {
                if (OpenRouterPricePresentation.TryPrice(box.Text, out var price) && price is not null)
                    box.Text = OpenRouterPricePresentation.FormatPrice(price.Value);
            };
            return box;
        }
        var input = Field("Max input (USD / 1M tokens)", maxInput, 0, v => maxInput = v);
        var output = Field("Max output (USD / 1M tokens)", maxOutput, 1, v => maxOutput = v);
        content.Children.Add(panel);
        var zero = new CheckBox
        {
            Content = "Only zero input and output token rates", IsChecked = zeroRates, IsEnabled = enabled,
            Foreground = InterfaceThemes.Player[1].Text
        };
        content.Children.Add(zero);
        var browse = MenuButton("Find available models", enabled);
        browse.Click += async (_, _) => await Discover(provider);
        content.Children.Add(browse);
        var summary = new TextBlock { TextWrapping = TextWrapping.Wrap };
        var list = new ListBox { Height = 280, Foreground = InterfaceThemes.Player[1].Text,
            Background = InterfaceThemes.Player[1].State, IsEnabled = enabled, HorizontalAlignment = HorizontalAlignment.Stretch };
        ScrollViewer.SetHorizontalScrollBarVisibility(list, Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled);
        list.SelectionChanged += (_, _) => { if (list.SelectedItem is ListBoxItem { Tag: DiscoveredModel selected }) model.Text = selected.Id; };
        static Grid Columns(string id, string inputRate, string outputRate, string estimate)
        {
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("3*,*,*,*"), ColumnSpacing = 8 };
            var values = new[] { id, inputRate, outputRate, estimate };
            for (var i = 0; i < values.Length; i++)
            {
                var cell = new TextBlock { Text = values[i], TextWrapping = TextWrapping.Wrap };
                Grid.SetColumn(cell, i);
                row.Children.Add(cell);
            }
            return row;
        }
        void Update()
        {
            zeroRates = zero.IsChecked == true;
            if (!OpenRouterPricePresentation.TryFilter(maxInput, maxOutput, zeroRates, out var filter))
            {
                list.ItemsSource = Array.Empty<ListBoxItem>();
                summary.Text = "Enter nonnegative maximum prices in USD.";
                return;
            }
            var matches = (result?.Models ?? []).Where(m => OpenRouterPricePresentation.Matches(m, filter))
                .Select(m => new ListBoxItem { Tag = m, HorizontalContentAlignment = HorizontalAlignment.Stretch, Content = Columns(m.Id,
                    OpenRouterPricePresentation.Rate(m.Pricing?.InputUsdPerMillionTokens),
                    OpenRouterPricePresentation.Rate(m.Pricing?.OutputUsdPerMillionTokens),
                    OpenRouterPricePresentation.Estimate(m)) }).ToArray();
            list.ItemsSource = matches;
            summary.Text = result is null ? "Find available models to populate the list." :
                $"{matches.Length} of {result.Models.Count} models match. Unknown rates are excluded when filtering that rate. " +
                "Zero token rates do not guarantee free use. Illustrative estimate uses 10,000 input and 1,000 output tokens per turn; excludes other charges.";
        }
        input.TextChanged += (_, _) => Update();
        output.TextChanged += (_, _) => Update();
        zero.IsCheckedChanged += (_, _) => Update();
        Update();
        content.Children.Add(summary);
        content.Children.Add(Columns("Model", "Input / 1M", "Output / 1M", "Est. / turn"));
        content.Children.Add(list);
    }

    private static string DisplayName(string name) => name switch
    {
        "ChatGPT" => "ChatGPT Subscription",
        "OpenRouter" => "OpenRouter API Key",
        _ => name
    };

    private void AddOverviewRow(string name, string state, string explanation, string? action,
        bool enabled, Func<Task>? execute, string? switchAction = null,
        bool switchEnabled = false, Func<Task>? executeSwitch = null)
    {
        var row = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("2*,*,100,110"),
            MinHeight = 82, ColumnSpacing = 12, Margin = new Thickness(0, 4)
        };
        var labels = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        labels.Children.Add(new TextBlock { Text = name, FontWeight = FontWeight.Bold, TextWrapping = TextWrapping.Wrap });
        labels.Children.Add(new TextBlock { Text = explanation, TextWrapping = TextWrapping.Wrap });
        row.Children.Add(labels);
        var status = new TextBlock { Text = state, TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(status, 1);
        row.Children.Add(status);
        if (action is not null && execute is not null)
        {
            var button = MenuButton(action, enabled);
            button.Click += async (_, _) => await execute();
            button.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(button, 2);
            row.Children.Add(button);
        }
        if (switchAction is not null && executeSwitch is not null)
        {
            var button = MenuButton(switchAction, switchEnabled);
            AutomationProperties.SetName(button, switchAction == "Go offline" ? "Go offline" : $"Switch to {name}");
            button.Click += async (_, _) => await executeSwitch();
            button.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(button, 3);
            row.Children.Add(button);
        }
        content.Children.Add(new Border { BorderBrush = InterfaceThemes.Player[1].Muted,
            BorderThickness = new Thickness(0, 0, 0, 1), Child = row });
    }

    private void AddCancelControl()
    {
        if (!busy || cancellation is null || !canCancel) return;
        var cancel = MenuButton("Cancel operation");
        cancel.Click += (_, _) => { cancellation?.Cancel(); cancel.IsEnabled = false; };
        operation.Children.Add(cancel);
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
                discovered[provider] = result;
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
