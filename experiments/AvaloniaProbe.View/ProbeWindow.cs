using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Scryer;

namespace AvaloniaProbe;

public sealed class ProbeWindow : Window
{
    private readonly IInquirySession session;
    private readonly InquiryView view;
    private readonly CancellationTokenSource closed = new();
    private readonly TextBox input = new() { Watermark = "Try an inquiry, or search for missing" };
    private readonly ComboBox mode = new()
    {
        ItemsSource = new[] { "Scry", "Oracle", "Speculation", "Apocrypha", "Scour" }, SelectedIndex = 0
    };
    private readonly Button send = new() { Content = "Submit" };
    private readonly TextBlock status = new();
    private readonly StackPanel conversation = new() { Spacing = 10 };
    private readonly StackPanel trace = new() { Spacing = 6 };
    private readonly StackPanel choices = new() { Spacing = 4 };

    public ProbeWindow(IInquirySession session)
    {
        this.session = session;
        Title = "Scryer — offline UI probe";
        Width = 1100; Height = 720; MinWidth = 700; MinHeight = 450;
        view = session.Attach();
        var top = new DockPanel { LastChildFill = true, Margin = new Thickness(12) };
        DockPanel.SetDock(status, Dock.Bottom);
        top.Children.Add(status);
        var query = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        query.Children.Add(mode); query.Children.Add(input); query.Children.Add(send);
        input.Width = 520;
        DockPanel.SetDock(query, Dock.Bottom);
        top.Children.Add(query);
        var columns = new Grid { ColumnDefinitions = new ColumnDefinitions("2*,*"), ColumnSpacing = 12 };
        var left = new ScrollViewer { Content = conversation };
        var right = new ScrollViewer { Content = new StackPanel { Spacing = 12, Children =
        {
            new TextBlock { Text = "STATE / TRACE", FontWeight = FontWeight.Bold }, trace,
            new TextBlock { Text = "CHOICES", FontWeight = FontWeight.Bold }, choices
        } } };
        Grid.SetColumn(right, 1);
        columns.Children.Add(left); columns.Children.Add(right);
        top.Children.Add(columns);
        Content = top;
        send.Click += async (_, _) => await Submit();
        Closed += (_, _) => { closed.Cancel(); view.Dispose(); };
        Render(view.Initial);
        _ = Observe();
    }

    private async Task Submit()
    {
        var kind = mode.SelectedIndex switch
        {
            1 => InquiryActionKind.Oracle, 2 => InquiryActionKind.Speculation,
            3 => InquiryActionKind.Apocrypha, 4 => InquiryActionKind.Scour, _ => InquiryActionKind.Scry
        };
        try { await session.SubmitActionAsync(new(kind, input.Text)); }
        catch (Exception) { status.Text = "Action failed; see session state. No automatic retry."; }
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
                send.IsEnabled = false;
            });
        }
    }

    private void Render(InquirySnapshot snapshot)
    {
        status.Text = $"OFFLINE SYNTHETIC FIXTURE • {snapshot.Activity} • revision {snapshot.Revision}";
        send.IsEnabled = snapshot.Activity == InquiryActivity.Ready;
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
                    if (active && report.MenuId is { } id)
                    {
                        var button = new Button { Content = content };
                        button.Click += async (_, _) => await Select(() => session.SelectRecordAsync(id, number));
                        conversation.Children.Add(button);
                    }
                    else conversation.Children.Add(new TextBlock { Text = content, TextWrapping = TextWrapping.Wrap });
                }
                if (report.More) conversation.Children.Add(new TextBlock { Text = "More results omitted." });
                if (report.UnsafeMetadataOmitted) conversation.Children.Add(new TextBlock { Text = "Unsafe metadata omitted." });
                continue;
            }
            var label = line.ResponseId?.ToString() ?? $"You / {line.Action}";
            if (line.Status == InquiryResponseStatus.Provisional) label += " — PROVISIONAL";
            else if (line.IsError) label += " — ERROR";
            conversation.Children.Add(new TextBlock { Text = label, FontWeight = FontWeight.Bold });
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
        choices.Children.Clear();
        if (snapshot.RelatedTopics is { } related)
            for (var i = 0; i < related.Titles.Length; i++)
            {
                var number = i + 1;
                var button = new Button { Content = related.Titles[i], IsEnabled = send.IsEnabled };
                button.Click += async (_, _) => await Select(() => session.SelectRelatedTopicAsync(related.Id, number));
                choices.Children.Add(button);
            }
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

