using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Input;
using Avalonia.Threading;
using Scryer;

namespace Scryer.Desktop.View;

public sealed class SessionWindow : Window
{
    private readonly IInquirySession session;
    private readonly InquiryView view;
    private readonly CancellationTokenSource closed = new();
    private readonly TextBox input = new() { Watermark = "Try an inquiry, or search for missing" };
    private readonly ComboBox mode = new()
    {
        ItemsSource = new[] { "Scry", "Oracle", "Speculation", "Apocrypha", "Scour", "Editorial turn" }, SelectedIndex = 0
    };
    private readonly Button send = new() { Content = "Submit" };
    private readonly Button providerSettings = new() { Content = "Provider settings" };
    private readonly TextBlock status = new();
    private readonly StackPanel conversation = new() { Spacing = 10 };
    private readonly StackPanel trace = new() { Spacing = 6 };
    private readonly StackPanel choices = new() { Spacing = 4 };
    private readonly Border documentPanel = new() { IsVisible = false };
    private readonly TextBlock documentBody = new() { TextWrapping = TextWrapping.Wrap };
    private long? lastOpenedRecordTurn;
    private InterfaceTheme theme = InterfaceThemes.Player[0];
    private IBrush Ink => theme.Text;
    private IBrush Muted => theme.Muted;
    private IBrush Accent => theme.Accent;
    private readonly Border terminalSurface = new();
    private readonly Border stateSurface = new();
    private readonly TextBlock heading = new();
    private readonly TextBlock subtitle = new();
    private readonly TextBlock stateHeading = new();
    private readonly TextBlock offersHeading = new();
    private readonly TextBlock documentHeading = new();
    private readonly TextBlock documentSubtitle = new();
    private readonly Button closeDocument = new() { Content = "CLOSE  [×]", HorizontalAlignment = HorizontalAlignment.Right };
    private readonly ComboBox themePicker = new();
    private InquirySnapshot? latestSnapshot;
    private bool streamFailed;
    private ProviderSettingsWindow? settingsPanel;

    // Observed only by the offline synthetic capture host.
    public long AppliedRevision { get; private set; } = -1;
    public bool IsInputEmpty => string.IsNullOrEmpty(input.Text);
    public string CurrentThemeName => theme.Name;

    // Synthetic capture selects through the same control as the debug UI.
    public bool SelectThemeForCapture(string name)
    {
        var index = Array.FindIndex(InterfaceThemes.Player, t => t.Name == name);
        if (index < 0) return false;
        themePicker.SelectedIndex = index;
        return true;
    }

    public SessionWindow(IInquirySession session)
    {
        this.session = session;
        Title = "Scryer — interface experiment";
        Width = 1100; Height = 720; MinWidth = 700; MinHeight = 450;
        view = session.Attach();
        var top = new DockPanel { LastChildFill = true, Margin = new Thickness(24) };
        var header = new StackPanel { Spacing = 4, Margin = new Thickness(0, 0, 0, 20) };
        heading.Text = "S C R Y E R   /   T E R M I N A L"; heading.FontSize = 20;
        subtitle.Text = "INQUIRY CONSOLE  //  EXPERIMENTAL INTERFACE"; subtitle.FontSize = 11;
        var headerRow = new DockPanel();
        if (session is IProviderSettingsSession providerSession)
        {
            DockPanel.SetDock(providerSettings, Dock.Right);
            providerSettings.Background = InterfaceThemes.Player[1].Button;
            providerSettings.Foreground = InterfaceThemes.Player[1].Text;
            headerRow.Children.Add(providerSettings);
            providerSettings.Click += (_, _) =>
            {
                if (settingsPanel is not null) return;
                var overlay = new Grid { Background = new SolidColorBrush(Color.FromArgb(150, 0, 0, 0)) };
                top.IsEnabled = false;
                documentPanel.IsEnabled = false;
                settingsPanel = new ProviderSettingsWindow(providerSession.ProviderSettings, this,
                    () => { ((Grid)Content!).Children.Remove(overlay); settingsPanel = null; top.IsEnabled = true; documentPanel.IsEnabled = true; providerSettings.Focus(); },
                    UpdateProviderLabel, !streamFailed && latestSnapshot?.Activity == InquiryActivity.Ready)
                { Margin = new Thickness(100, 65, 100, 65) };
                overlay.Children.Add(settingsPanel);
                ((Grid)Content!).Children.Add(overlay);
                settingsPanel.Focus();
            };
        }
        headerRow.Children.Add(heading);
        header.Children.Add(headerRow);
        header.Children.Add(subtitle);
        DockPanel.SetDock(header, Dock.Top);
        top.Children.Add(header);
        var query = new DockPanel { LastChildFill = true };
        var prompt = new TextBlock { Text = ">", Foreground = InterfaceThemes.DebugAccent, FontSize = 20, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
        DockPanel.SetDock(prompt, Dock.Left); query.Children.Add(prompt);
        DockPanel.SetDock(mode, Dock.Left); query.Children.Add(mode);
        DockPanel.SetDock(send, Dock.Right); query.Children.Add(send);
        input.Margin = new Thickness(8, 0, 8, 0);
        query.Children.Add(input);
        input.Background = mode.Background = send.Background = InterfaceThemes.DebugSurface;
        input.Foreground = mode.Foreground = send.Foreground = InterfaceThemes.DebugText;
        status.Foreground = InterfaceThemes.DebugText;
        themePicker.ItemsSource = InterfaceThemes.Player.Select(t => t.Name).ToArray(); themePicker.SelectedIndex = 0;
        themePicker.Background = InterfaceThemes.DebugSurface; themePicker.Foreground = InterfaceThemes.DebugText; themePicker.MinWidth = 120;
        var debugHeading = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        debugHeading.Children.Add(new TextBlock { Text = "DEBUG CONTROLS", Foreground = InterfaceThemes.DebugAccent, FontWeight = FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center });
        debugHeading.Children.Add(new TextBlock { Text = "PLAYER THEME:", Foreground = InterfaceThemes.DebugText, VerticalAlignment = VerticalAlignment.Center });
        debugHeading.Children.Add(themePicker);
        var debugContent = new StackPanel { Spacing = 7, Children = { debugHeading, query, status } };
        var debugArea = new Border { Background = InterfaceThemes.DebugBackground, BorderBrush = InterfaceThemes.DebugAccent,
            BorderThickness = new Thickness(1), Padding = new Thickness(10), Margin = new Thickness(0, 12, 0, 0), Child = debugContent };
        DockPanel.SetDock(debugArea, Dock.Bottom);
        top.Children.Add(debugArea);
        var columns = new Grid { ColumnDefinitions = new ColumnDefinitions("2*,*"), ColumnSpacing = 12 };
        terminalSurface.Padding = new Thickness(18); terminalSurface.Child = new ScrollViewer { Content = conversation };
        stateHeading.Text = "◈  INSTRUMENTS / STATE"; stateHeading.FontWeight = FontWeight.Bold;
        offersHeading.Text = "◈  CURRENT OFFERS"; offersHeading.FontWeight = FontWeight.Bold; offersHeading.Margin = new Thickness(0, 12, 0, 0);
        stateSurface.Padding = new Thickness(18);
        stateSurface.Child = new ScrollViewer { Content = new StackPanel { Spacing = 12, Children = { stateHeading, trace, offersHeading, choices } } };
        Grid.SetColumn(stateSurface, 1);
        columns.Children.Add(terminalSurface); columns.Children.Add(stateSurface);
        top.Children.Add(columns);
        closeDocument.Click += (_, _) => documentPanel.IsVisible = false;
        var documentLayout = new DockPanel { LastChildFill = true };
        var documentHeader = new StackPanel { Spacing = 8, Margin = new Thickness(0, 0, 0, 18) };
        documentHeader.Children.Add(closeDocument);
        documentHeading.Text = "RECORD / OPEN DOCUMENT"; documentHeading.FontWeight = FontWeight.Bold;
        documentSubtitle.Text = "Opened record  //  retained in this session"; documentSubtitle.TextWrapping = TextWrapping.Wrap;
        documentHeader.Children.Add(documentHeading);
        documentHeader.Children.Add(documentSubtitle);
        DockPanel.SetDock(documentHeader, Dock.Top);
        documentLayout.Children.Add(documentHeader);
        documentLayout.Children.Add(new ScrollViewer
        {
            Content = documentBody,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        });
        documentPanel.BorderThickness = new Thickness(1);
        documentPanel.Padding = new Thickness(24);
        documentPanel.Margin = new Thickness(100, 65, 100, 65);
        documentPanel.Child = documentLayout;
        var layers = new Grid();
        layers.Children.Add(top);
        layers.Children.Add(documentPanel);
        Content = layers;
        themePicker.SelectionChanged += (_, _) =>
        {
            if (themePicker.SelectedIndex < 0) return;
            theme = InterfaceThemes.Player[themePicker.SelectedIndex];
            ApplyTheme();
            if (latestSnapshot is not null) Render(latestSnapshot);
        };
        ApplyTheme();
        send.Click += async (_, _) => await Submit();
        input.KeyDown += async (_, e) =>
        {
            if (e.Key == Key.Enter && send.IsEnabled) { e.Handled = true; await Submit(); }
        };
        Closed += (_, _) => { settingsPanel?.Shutdown(); closed.Cancel(); view.Dispose(); };
        Render(view.Initial);
        UpdateProviderLabel();
        _ = Observe();
    }

    private async Task Submit()
    {
        if (mode.SelectedIndex == 5)
        {
            await SubmitEditorialTurn();
            return;
        }
        var kind = mode.SelectedIndex switch
        {
            1 => InquiryActionKind.Oracle, 2 => InquiryActionKind.Speculation,
            3 => InquiryActionKind.Apocrypha, 4 => InquiryActionKind.Scour, _ => InquiryActionKind.Scry
        };
        try { await session.SubmitActionAsync(new(kind, input.Text)); }
        catch (Exception) { status.Text = "Action failed; see session state. No automatic retry."; }
    }

    private async Task SubmitEditorialTurn()
    {
        if (session is not IEditorialInquirySession editorial)
        {
            status.Text = "Editorial turns are unavailable in this session.";
            return;
        }

        // Availability is host-owned and is deliberately re-read immediately before
        // submission; persisted settings are not authorization.
        var availability = editorial.EditorialAvailability;
        if (availability != EditorialCapabilityStatus.Available)
        {
            status.Text = availability == EditorialCapabilityStatus.RecoveryRequired
                ? "Editorial turn unavailable: provider recovery is required."
                : "Editorial turns are unavailable.";
            return;
        }

        try
        {
            var result = await editorial.SubmitEditorialTurnAsync(input.Text);
            if (result.Status == EditorialTurnSubmissionStatus.ContextTransferRequired &&
                result.ContextTransfer is { } transfer)
            {
                if (!await ConfirmContextTransfer(transfer)) return;
                // Check current host capability again before using the single-use ID.
                if (editorial.EditorialAvailability != EditorialCapabilityStatus.Available)
                {
                    status.Text = "Editorial capability changed; no context was transferred.";
                    return;
                }
                result = await editorial.SubmitEditorialTurnAsync(input.Text, transfer.ConfirmationId);
            }

            status.Text = result.Status switch
            {
                EditorialTurnSubmissionStatus.Completed => "Editorial turn completed.",
                EditorialTurnSubmissionStatus.Partial => "Editorial turn completed partially.",
                EditorialTurnSubmissionStatus.Failed => "Editorial turn failed.",
                EditorialTurnSubmissionStatus.Cancelled => "Editorial turn cancelled.",
                EditorialTurnSubmissionStatus.Busy => "Session is busy.",
                EditorialTurnSubmissionStatus.Unavailable => "Editorial turns are unavailable.",
                EditorialTurnSubmissionStatus.RecoveryRequired => "Provider recovery is required.",
                EditorialTurnSubmissionStatus.InvalidConfirmation => "Context confirmation expired or no longer matches; no retry was made.",
                EditorialTurnSubmissionStatus.ContextTransferRequired => "Context transfer confirmation is required.",
                _ => "Editorial turn ended."
            };
        }
        catch (Exception) { status.Text = "Editorial turn failed; see session state. No automatic retry."; }
    }

    private async Task<bool> ConfirmContextTransfer(EditorialContextTransfer transfer)
    {
        var dialog = new Window
        {
            Title = "Confirm editorial context transfer",
            Width = 480, Height = 250, CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var accept = new Button { Content = "Transfer context and continue" };
        var cancel = new Button { Content = "Cancel" };
        var answer = false;
        accept.Click += (_, _) => { answer = true; dialog.Close(); };
        cancel.Click += (_, _) => dialog.Close();
        dialog.Content = new StackPanel
        {
            Margin = new Thickness(20), Spacing = 12,
            Children =
            {
                new TextBlock { Text = "This editorial turn requires transferring context between provider/model identities. No turn has started and no provider call has been made.", TextWrapping = TextWrapping.Wrap },
                new TextBlock { Text = $"From: {string.Join(", ", transfer.From)}\nTo: {transfer.To}", TextWrapping = TextWrapping.Wrap },
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { accept, cancel } }
            }
        };
        await dialog.ShowDialog(this);
        return answer;
    }

    private async Task Observe()
    {
        try
        {
            await foreach (var snapshot in view.Updates.ReadAllAsync(closed.Token))
                await Dispatcher.UIThread.InvokeAsync(() => Render(snapshot));
        }
        catch (OperationCanceledException) { }
        catch (Exception)
        {
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                status.Text = "Display stream ended. Restart the probe to reattach.";
                streamFailed = true;
                send.IsEnabled = false;
                settingsPanel?.SetTurnReady(false);
            });
        }
    }

    private void Render(InquirySnapshot snapshot)
    {
        latestSnapshot = snapshot;
        UpdateProviderLabel();
        if (!streamFailed) status.Text = $"SESSION • {snapshot.Activity} • revision {snapshot.Revision}";
        send.IsEnabled = !streamFailed && snapshot.Activity == InquiryActivity.Ready;
        settingsPanel?.SetTurnReady(!streamFailed && snapshot.Activity == InquiryActivity.Ready);
        var openedRecords = OpenedRecordLinks.FromSnapshot(snapshot);
        conversation.Children.Clear();
        foreach (var line in snapshot.Transcript)
        {
            if (line.RecordSearch is { } report)
            {
                conversation.Children.Add(new TextBlock { Text = "Record search", FontWeight = FontWeight.Bold });
                if (report.Status != RecordSearchStatus.Success)
                    conversation.Children.Add(new TextBlock { Text = report.Status switch
                    {
                        RecordSearchStatus.InvalidQuery => "Invalid scour query.",
                        RecordSearchStatus.Unavailable => "Records are unavailable.",
                        _ => "Record search could not complete."
                    } });
                else if (report.Rows.IsEmpty)
                    conversation.Children.Add(new TextBlock { Text = "No matching records." });
                for (var i = 0; i < report.Rows.Length; i++)
                {
                    var number = i + 1;
                    var row = report.Rows[i];
                    var content = $"{number}. " + string.Join(" | ", row.Cells.Select(c => $"{c.Column}: {c.Value}")) +
                        (row.Locked ? " [encrypted]" : "");
                    var active = send.IsEnabled && report.MenuId is not null && snapshot.RecordSearch?.MenuId == report.MenuId;
                    if (report.MenuId is { } menuId &&
                        openedRecords.TryGetValue(new RecordSelectionReference(menuId, number), out var openedBody))
                    {
                        var button = new Button { Content = content + "  [OPENED]", Foreground = Ink, Background = theme.Button };
                        button.Click += (_, _) => ShowDocument(openedBody);
                        conversation.Children.Add(button);
                    }
                    else if (active && report.MenuId is { } id)
                    {
                        var button = new Button { Content = content, Foreground = Ink, Background = theme.Button };
                        button.Click += async (_, _) => await Select(() => session.SelectRecordAsync(id, number));
                        conversation.Children.Add(button);
                    }
                    else conversation.Children.Add(new TextBlock { Text = content, TextWrapping = TextWrapping.Wrap });
                }
                if (report.More) conversation.Children.Add(new TextBlock { Text = "More results omitted." });
                if (report.UnsafeMetadataOmitted) conversation.Children.Add(new TextBlock { Text = "Unsafe metadata omitted." });
                continue;
            }
            if (line.ResponseId == HandoffResponseId.Record && !line.IsError && line.Status == InquiryResponseStatus.Accepted)
            {
                var body = line.Text;
                if (line.RecordSelection is null)
                {
                    var openDocument = new Button { Content = "RECORD OPENED  /  VIEW DOCUMENT", Foreground = Ink, Background = theme.Button };
                    openDocument.Click += (_, _) => ShowDocument(body);
                    conversation.Children.Add(openDocument);
                }
                else
                    conversation.Children.Add(new TextBlock { Text = "Record opened. Select its result above to view it again.", Foreground = Muted, TextWrapping = TextWrapping.Wrap });
                if (lastOpenedRecordTurn is null || line.TurnId > lastOpenedRecordTurn)
                {
                    lastOpenedRecordTurn = line.TurnId;
                    ShowDocument(body);
                }
                continue;
            }
            var label = line.ResponseId?.ToString() ?? $"You / {line.Action}";
            if (line.Status == InquiryResponseStatus.Provisional) label += " — PROVISIONAL";
            else if (line.IsError) label += " — ERROR";
            conversation.Children.Add(new TextBlock { Text = label, FontWeight = FontWeight.Bold,
                Foreground = line.Status == InquiryResponseStatus.Provisional ? theme.Provisional : line.IsError ? theme.Error : Ink });
            conversation.Children.Add(new TextBlock { Text = line.Text, TextWrapping = TextWrapping.Wrap });
        }
        trace.Children.Clear();
        trace.Children.Add(new TextBlock { Text = $"Activity: {snapshot.Activity}" });
        foreach (var item in snapshot.Stages)
            trace.Children.Add(new TextBlock { Text = $"Turn {item.TurnId}: {item.Stage}" });
        foreach (var item in snapshot.Trace)
            trace.Children.Add(new TextBlock { Text = $"Turn {item.TurnId}: oracle fallback ({item.Reason})" });
        foreach (var item in snapshot.Diagnostics)
            trace.Children.Add(new TextBlock { Text = $"Turn {item.TurnId}: {item.Kind}" });
        if (snapshot.EditorialTurn is { } editorialTurn)
        {
            trace.Children.Add(new TextBlock { Text = $"Editorial turn {editorialTurn.Turn}: {editorialTurn.Status}", FontWeight = FontWeight.Bold });
            foreach (var stage in editorialTurn.Stages)
                trace.Children.Add(new TextBlock { Text = $"{stage.Stage}: {stage.Status} — {stage.Reason}" });
            foreach (var response in editorialTurn.Responses)
            {
                conversation.Children.Add(new TextBlock { Text = $"EDITORIAL / {response.Mode}", FontWeight = FontWeight.Bold, Foreground = Accent });
                conversation.Children.Add(new TextBlock { Text = response.Text, TextWrapping = TextWrapping.Wrap });
                if (!response.Citations.IsEmpty)
                    conversation.Children.Add(new TextBlock { Text = "Citations: " + string.Join(", ", response.Citations), Foreground = Muted, TextWrapping = TextWrapping.Wrap });
            }
        }
        choices.Children.Clear();
        if (snapshot.RelatedTopics is { } related)
            for (var i = 0; i < related.Titles.Length; i++)
            {
                var number = i + 1;
                var button = new Button { Content = related.Titles[i], IsEnabled = send.IsEnabled, Foreground = Ink, Background = theme.Button };
                button.Click += async (_, _) => await Select(() => session.SelectRelatedTopicAsync(related.Id, number));
                choices.Children.Add(button);
            }
        AppliedRevision = snapshot.Revision;
    }

    private void ApplyTheme()
    {
        Background = theme.Background; Foreground = theme.Text; FontFamily = theme.Font;
        terminalSurface.Background = theme.Terminal; stateSurface.Background = theme.State;
        heading.Foreground = stateHeading.Foreground = offersHeading.Foreground = documentHeading.Foreground = theme.Accent;
        subtitle.Foreground = documentSubtitle.Foreground = theme.Muted;
        documentPanel.Background = theme.Document; documentPanel.BorderBrush = theme.Accent;
        closeDocument.Foreground = theme.Text; closeDocument.Background = theme.Button;
    }

    private void UpdateProviderLabel()
    {
        if (session is not IProviderSettingsSession providerSession) return;
        try { providerSettings.Content = $"Provider: {ProviderMenuPresentation.ActiveName(providerSession.ProviderSettings.Snapshot())}"; }
        catch { providerSettings.Content = "Provider: unavailable"; }
    }

    private void ShowDocument(string body)
    {
        documentBody.Text = body;
        documentPanel.IsVisible = true;
    }

    private async Task Select(Func<Task<bool>> operation)
    {
        try
        {
            if (!await operation()) status.Text = "Choice expired or the session is busy.";
        }
        catch (Exception) { status.Text = "Action failed; see session state. No automatic retry."; }
    }
}

