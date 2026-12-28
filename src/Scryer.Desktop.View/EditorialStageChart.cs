using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Media;
using Avalonia.Automation;
using Scryer;
using System.Globalization;

namespace Scryer.Desktop.View;

public sealed record StageChartPoint(int Turn, EditorialTurnStage Stage, double? Milliseconds,
    string Outcome, bool TurnInterrupted);

public static class EditorialStageChart
{
    private static readonly string[] Colors = ["#85D9B2", "#FFD166", "#74C7EC", "#F38BA8", "#CBA6F7", "#FFAE70"];
    private static readonly EditorialTurnStage[] Stages = Enum.GetValues<EditorialTurnStage>();

    // Keep every turn in every series: skipped, interrupted and missing values
    // must break the line, not become zero or connect across a gap.
    public static IReadOnlyList<StageChartPoint> Points(IEnumerable<EditorialMetricTurn> turns, EditorialTurnStage stage) =>
        turns.Select(turn =>
        {
            var item = turn.Stages.FirstOrDefault(s => s.Stage == stage);
            double? duration = null;
            if (item is { Status: not EditorialTurnStageStatus.Skipped, StartMilliseconds: double start, EndMilliseconds: double end }
                && double.IsFinite(start) && double.IsFinite(end) && end >= start)
                duration = end - start;
            return new StageChartPoint(turn.Turn, stage, duration,
                item?.Status.ToString() ?? "Not observed", turn.Completion == EditorialMetricTurnCompletion.Interrupted);
        }).ToArray();

    public static Control Create(IReadOnlyList<EditorialMetricTurn> turns, IBrush foreground,
        ISet<EditorialTurnStage> selected, Action<int, EditorialTurnStage> selectPoint)
    {
        var root = new StackPanel { Spacing = 6 };
        root.Children.Add(new TextBlock { Text = "STAGE DURATION / RECENT ENDED TURNS", Foreground = foreground, FontWeight = FontWeight.Bold });
        root.Children.Add(new TextBlock
        {
            Text = "Select stages to rescale; select a point for details. Skipped or unavailable stages are gaps; elapsed stage time is not provider latency.",
            Foreground = foreground, TextWrapping = TextWrapping.Wrap
        });
        var legend = new WrapPanel { Orientation = Avalonia.Layout.Orientation.Horizontal };
        var canvas = new Canvas { Width = Math.Max(700, turns.Count * 85), Height = 230 };
        var textual = new StackPanel { Spacing = 3 };
        void Redraw()
        {
            canvas.Children.Clear();
            textual.Children.Clear();
            var series = Stages.Where(selected.Contains).Select(s => (Stage: s, Points: Points(turns, s))).ToArray();
            var max = series.SelectMany(s => s.Points).Where(p => p.Milliseconds.HasValue)
                .Select(p => p.Milliseconds!.Value).DefaultIfEmpty(0).Max();
            // Reserve a nonzero scale even for empty or all-zero observations.
            var scale = max > 0 ? max : 1;
            const double left = 65, top = 12, bottom = 175;
            var right = canvas.Width - 25;
            void AddText(string text, double x, double y)
            {
                var label = new TextBlock { Text = text, Foreground = foreground, FontSize = 11, IsHitTestVisible = false };
                Canvas.SetLeft(label, x); Canvas.SetTop(label, y); canvas.Children.Add(label);
            }
            for (var i = 0; i <= 2; i++)
            {
                var y = bottom - i * (bottom - top) / 2;
                canvas.Children.Add(new Line { StartPoint = new Point(left, y), EndPoint = new Point(right, y),
                    Stroke = foreground, Opacity = 0.28, StrokeThickness = 1, IsHitTestVisible = false });
                var tick = i * scale / 2;
                AddText(scale < 1000
                    ? tick.ToString("0.##", CultureInfo.InvariantCulture) + " ms"
                    : (tick / 1000).ToString("0.##", CultureInfo.InvariantCulture) + " s", 0, y - 8);
            }
            double X(int index) => turns.Count == 1 ? (left + right) / 2 :
                left + index * (right - left) / Math.Max(1, turns.Count - 1);
            for (var i = 0; i < turns.Count; i++) AddText($"T{turns[i].Turn}", X(i) - 10, bottom + 9);
            foreach (var item in series)
            {
                var brush = Brush.Parse(Colors[Array.IndexOf(Stages, item.Stage) % Colors.Length]);
                Point? previous = null;
                for (var i = 0; i < item.Points.Count; i++)
                {
                    var p = item.Points[i];
                    var label = $"Turn {p.Turn} · {p.Stage} · {p.Outcome}" +
                        (p.TurnInterrupted ? " · interrupted turn" : "") +
                        (p.Milliseconds is double ms
                            ? ms < 1000 ? $" · {ms:0.##} ms" : $" · {ms / 1000:0.###} s"
                            : " · unavailable");
                    var textChoice = new Button { Content = label, Foreground = foreground, Background = Brushes.Transparent };
                    textChoice.Click += (_, _) => selectPoint(p.Turn, p.Stage);
                    textual.Children.Add(textChoice);
                    if (p.Milliseconds is not double value) { previous = null; continue; }
                    var position = new Point(X(i), bottom - value / scale * (bottom - top));
                    if (previous is Point prior)
                        canvas.Children.Add(new Line { StartPoint = prior, EndPoint = position, Stroke = brush, StrokeThickness = 2,
                            IsHitTestVisible = false });
                    var dot = new Button { Width = 20, Height = 20, Padding = new Thickness(0),
                        Background = Brushes.Transparent, BorderThickness = new Thickness(0),
                        Content = new Ellipse { Width = 10, Height = 10, Fill = brush,
                            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center,
                            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center } };
                    AutomationProperties.SetName(dot, label);
                    ToolTip.SetTip(dot, label);
                    dot.Click += (_, _) => selectPoint(p.Turn, p.Stage);
                    Canvas.SetLeft(dot, position.X - 10); Canvas.SetTop(dot, position.Y - 10);
                    canvas.Children.Add(dot);
                    previous = position;
                }
            }
        }
        foreach (var stage in Stages)
        {
            var box = new CheckBox { Content = stage.ToString(), IsChecked = selected.Contains(stage),
                Foreground = Brush.Parse(Colors[Array.IndexOf(Stages, stage) % Colors.Length]), Margin = new Thickness(0, 0, 16, 0) };
            box.IsCheckedChanged += (_, _) => { if (box.IsChecked == true) selected.Add(stage); else selected.Remove(stage); Redraw(); };
            legend.Children.Add(box);
        }
        root.Children.Add(legend);
        root.Children.Add(new ScrollViewer { Content = canvas, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto });
        root.Children.Add(new Expander { Header = "Stage values (text)", Content = textual });
        Redraw();
        return root;
    }
}
