using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace Scryer.Desktop.View;

// A confirmation is a view-local overlay, not a new native window. The caller
// remains responsible for proposal decline, commit, and operation lifetime.
internal static class InAppConfirmation
{
    public static Task<bool> ShowAsync(Window owner, InterfaceTheme theme, string title,
        string summary, string? details, string confirmText)
    {
        if (owner.Content is not Grid root) return Task.FromResult(false);
        var previousFocus = owner.FocusManager?.GetFocusedElement() as Control;
        var previous = root.Children.Select(child => (Child: child, child.IsEnabled)).ToArray();
        foreach (var (child, _) in previous) child.IsEnabled = false;

        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancel = new Button { Content = "Cancel", Foreground = theme.Text, Background = theme.Button };
        var confirm = new Button { Content = confirmText, Foreground = theme.Text, Background = theme.Button };
        var close = new Button { Content = "Close", Foreground = theme.Text, Background = theme.Button };
        var header = new DockPanel();
        DockPanel.SetDock(close, Dock.Right);
        header.Children.Add(close);
        header.Children.Add(new TextBlock { Text = title, FontWeight = FontWeight.Bold, TextWrapping = TextWrapping.Wrap,
            Foreground = theme.Text, FontFamily = theme.Font });
        var body = new StackPanel { Spacing = 12 };
        body.Children.Add(new TextBlock { Text = summary, TextWrapping = TextWrapping.Wrap,
            Foreground = theme.Text, FontFamily = theme.Font });
        DisclosurePanel? extra = null;
        if (!string.IsNullOrEmpty(details))
        {
            extra = new DisclosurePanel("Disclosure details", details, theme);
            body.Children.Add(extra);
        }
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10,
            HorizontalAlignment = HorizontalAlignment.Right, Children = { cancel, confirm } };
        var layout = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(header, Dock.Top);
        layout.Children.Add(header);
        DockPanel.SetDock(buttons, Dock.Bottom);
        layout.Children.Add(buttons);
        var bodyScroll = new ScrollViewer
        {
            Content = body, Margin = new Thickness(0, 12),
            Focusable = true,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto
        };
        layout.Children.Add(bodyScroll);
        var card = new Border
        {
            Background = theme.Background, BorderBrush = theme.Accent, BorderThickness = new Thickness(1),
            Padding = new Thickness(20), MaxWidth = 600, MaxHeight = 520,
            HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch,
            Margin = new Thickness(24), Child = layout
        };
        var overlay = new Grid { Background = new SolidColorBrush(Color.FromArgb(180, 0, 0, 0)) };
        overlay.Children.Add(card);
        AutomationProperties.SetName(card, title);
        bool finished = false;
        void Finish(bool accepted)
        {
            if (finished) return;
            finished = true;
            owner.Closed -= OwnerClosed;
            root.Children.Remove(overlay);
            foreach (var (child, enabled) in previous) child.IsEnabled = enabled;
            if (previousFocus is not null) Dispatcher.UIThread.Post(() => previousFocus.Focus());
            completion.TrySetResult(accepted);
        }
        void OwnerClosed(object? sender, EventArgs args) => Finish(false);
        owner.Closed += OwnerClosed;
        cancel.Click += (_, _) => Finish(false);
        close.Click += (_, _) => Finish(false);
        confirm.Click += (_, _) => Finish(true);
        overlay.AddHandler(InputElement.PointerPressedEvent, (_, e) =>
        {
            if (!ReferenceEquals(e.Source, overlay)) return;
            e.Handled = true;
            Finish(false);
        }, RoutingStrategies.Bubble);
        overlay.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Escape) { e.Handled = true; Finish(false); return; }
            if (e.Key != Key.Tab) return;
            var focusable = extra is null ? new Control[] { close, bodyScroll, cancel, confirm } :
                new Control[] { close, bodyScroll, extra.Toggle, cancel, confirm };
            var current = owner.FocusManager?.GetFocusedElement();
            var index = Array.IndexOf(focusable, current);
            var backwards = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
            var next = index < 0 ? 0 : (index + (backwards ? -1 : 1) + focusable.Length) % focusable.Length;
            focusable[next].Focus();
            e.Handled = true;
        }, RoutingStrategies.Tunnel);
        root.Children.Add(overlay);
        Dispatcher.UIThread.Post(() => cancel.Focus(), DispatcherPriority.Input);
        return completion.Task;
    }
}
