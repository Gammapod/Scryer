using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Media;
using Scryer;

namespace Scryer.Desktop.View;

// A read-only snapshot experiment. Actions remain in the live Current Offers panel.
public sealed class ResearchGraphWindow : Window
{
    public ResearchGraphWindow(EditorialResearchGraphSnapshot? graph)
    {
        Title = "Research graph — snapshot experiment";
        Width = 1000;
        Height = 700;
        var content = new StackPanel { Spacing = 10, Margin = new Thickness(16) };
        content.Children.Add(new TextBlock
        {
            Text = "RESEARCH GRAPH / SNAPSHOT EXPERIMENT",
            FontWeight = FontWeight.Bold
        });
        content.Children.Add(new TextBlock
        {
            Text = "Snapshot at opening; close and reopen to refresh. Suggestions may expire. Use Current Offers to make an inquiry. Relationships are package links, not evidence or recommendations.",
            TextWrapping = TextWrapping.Wrap
        });
        if (graph is null)
        {
            content.Children.Add(new TextBlock { Text = "Research graph unavailable." });
        }
        else
        {
            if (graph.Truncated)
                content.Children.Add(new TextBlock { Text = "Graph truncated by the host; not all nodes or links are shown.", FontWeight = FontWeight.Bold });
            if (graph.Nodes.Length == 0)
                content.Children.Add(new TextBlock { Text = "No recent research or current suggestions." });
            else
                AddGraph(content, graph);
        }
        Content = new ScrollViewer
        {
            Content = content,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
    }

    public static string StateLabel(EditorialResearchGraphNode node)
    {
        var states = new List<string>();
        if (node.Cited) states.Add("cited");
        if (node.StartingResearch) states.Add("starting research");
        if (node.Suggested) states.Add("current offer");
        return states.Count == 0 ? "state unavailable" : string.Join(", ", states);
    }

    public static void AddGraph(StackPanel content, EditorialResearchGraphSnapshot graph)
    {
        const int columns = 4;
        const double cellWidth = 220, cellHeight = 100, nodeWidth = 180, nodeHeight = 68;
        var canvas = new Canvas
        {
            Width = columns * cellWidth,
            Height = Math.Ceiling(graph.Nodes.Length / (double)columns) * cellHeight
        };
        var positions = new Dictionary<EditorialResearchNodeId, Point>();
        var numbers = new Dictionary<EditorialResearchNodeId, int>();
        for (var i = 0; i < graph.Nodes.Length; i++)
        {
            var node = graph.Nodes[i];
            positions[node.Id] = new Point((i % columns) * cellWidth + nodeWidth / 2,
                (i / columns) * cellHeight + nodeHeight / 2);
            numbers[node.Id] = i + 1;
        }
        foreach (var edge in graph.Edges)
        {
            if (!positions.TryGetValue(edge.From, out var from) || !positions.TryGetValue(edge.To, out var to)) continue;
            canvas.Children.Add(new Line { StartPoint = from, EndPoint = to, Stroke = Brushes.SlateGray,
                StrokeThickness = 1.5, IsHitTestVisible = false });
        }
        for (var i = 0; i < graph.Nodes.Length; i++)
        {
            var node = graph.Nodes[i];
            var label = new TextBlock
            {
                Text = $"{i + 1}. {node.Title}\n{StateLabel(node)}",
                Foreground = Brushes.Black,
                TextWrapping = TextWrapping.Wrap,
                MaxHeight = nodeHeight - 8
            };
            var box = new Border
            {
                Width = nodeWidth, Height = nodeHeight, Padding = new Thickness(4),
                Background = Brushes.White, BorderBrush = Brushes.SlateGray, BorderThickness = new Thickness(1),
                Child = label
            };
            ToolTip.SetTip(box, $"{node.Title} — {StateLabel(node)}");
            Canvas.SetLeft(box, (i % columns) * cellWidth);
            Canvas.SetTop(box, (i / columns) * cellHeight);
            canvas.Children.Add(box);
        }
        content.Children.Add(new TextBlock { Text = "Lines show connections; direction and relationship names are listed below.", Foreground = Brushes.Black });
        content.Children.Add(canvas);
        var nodeList = new StackPanel { Spacing = 3 };
        for (var i = 0; i < graph.Nodes.Length; i++)
        {
            var node = graph.Nodes[i];
            nodeList.Children.Add(new TextBlock
            {
                Text = $"{i + 1}. {node.Title} — {StateLabel(node)}",
                Foreground = Brushes.Black,
                TextWrapping = TextWrapping.Wrap
            });
        }
        content.Children.Add(new Expander { Header = "Articles (text)", Content = nodeList, IsExpanded = true });
        var links = new StackPanel { Spacing = 3 };
        if (graph.Edges.Length == 0)
            links.Children.Add(new TextBlock { Text = "No displayed relationships.", Foreground = Brushes.Black });
        foreach (var edge in graph.Edges)
        {
            if (!numbers.TryGetValue(edge.From, out var from) || !numbers.TryGetValue(edge.To, out var to)) continue;
            links.Children.Add(new TextBlock { Text = $"{from} → {to}: {edge.Kind ?? "relationship"}", Foreground = Brushes.Black, TextWrapping = TextWrapping.Wrap });
        }
        content.Children.Add(new Expander { Header = "Directed relationships (text)", Content = links, IsExpanded = true });
    }
}
