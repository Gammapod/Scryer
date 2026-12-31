using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Media;
using Scryer;

namespace Scryer.Desktop.View;

// Retain existing slots across revisions; vacant slots can be reused.
public sealed class ResearchDiagramLayout
{
    private readonly Dictionary<EditorialResearchNodeId, int> slots = [];

    public IReadOnlyDictionary<EditorialResearchNodeId, int> Update(IEnumerable<EditorialResearchNodeId> ids,
        IEnumerable<EditorialResearchGraphEdge>? edges = null)
    {
        var nodes = ids.Distinct().ToArray();
        var connections = (edges ?? []).ToArray();
        var visible = nodes.ToHashSet();
        foreach (var id in slots.Keys.Where(id => !visible.Contains(id)).ToArray()) slots.Remove(id);
        var occupied = slots.Values.ToHashSet();
        foreach (var id in nodes)
        {
            if (slots.ContainsKey(id)) continue;
            var neighbours = connections.Select(edge => edge.From == id ? edge.To :
                    edge.To == id ? edge.From : (EditorialResearchNodeId?)null)
                .Where(other => other is not null && slots.ContainsKey(other.Value))
                .Select(other => slots[other!.Value]).Distinct().ToArray();
            var candidates = Enumerable.Range(0, nodes.Length + 4).Where(i => !occupied.Contains(i));
            // Prefer a vacant slot near already placed neighbours; existing nodes never move.
            var slot = neighbours.Length == 0 ? candidates.First() : candidates
                .OrderBy(i => neighbours.Sum(n => Math.Pow(i % 4 - n % 4, 2) + Math.Pow(i / 4 - n / 4, 2)))
                .ThenBy(i => i).First();
            slots[id] = slot;
            occupied.Add(slot);
        }
        return new Dictionary<EditorialResearchNodeId, int>(slots);
    }
}

public sealed class ResearchDiagram : UserControl
{
    private const double CellWidth = 220, CellHeight = 125, NodeWidth = 175, NodeHeight = 70;
    private const int Columns = 4;
    private readonly ResearchDiagramLayout layout = new();
    private readonly Canvas canvas = new();
    private readonly StackPanel relationships = new() { Spacing = 3 };
    private readonly Dictionary<EditorialResearchNodeId, Button> nodeButtons = [];
    private readonly List<Button> zoomControls = [];
    private readonly Action<EditorialResearchNodeId> select;
    private EditorialResearchGraphSnapshot? graph;
    private InterfaceTheme theme;
    private EditorialResearchNodeId? selected;
    private double zoom = 1;

    public ResearchDiagram(Action<EditorialResearchNodeId> select, InterfaceTheme theme)
    {
        this.select = select;
        this.theme = theme;
        var controls = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 8 };
        var zoomOut = new Button { Content = "Zoom −" };
        var zoomIn = new Button { Content = "Zoom +" };
        var reset = new Button { Content = "Reset zoom" };
        zoomControls.AddRange([zoomOut, zoomIn, reset]);
        zoomOut.Click += (_, _) => SetZoom(zoom - 0.25);
        zoomIn.Click += (_, _) => SetZoom(zoom + 0.25);
        reset.Click += (_, _) => SetZoom(1);
        controls.Children.Add(zoomOut); controls.Children.Add(zoomIn); controls.Children.Add(reset);
        var root = new StackPanel { Spacing = 6 };
        root.Children.Add(new TextBlock
        {
            Text = "Select a node to inspect it. Arrows show direction; relationship names are listed below. Scroll to explore.",
            TextWrapping = TextWrapping.Wrap
        });
        root.Children.Add(controls);
        root.Children.Add(new ScrollViewer
        {
            Height = 380, Content = canvas,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        });
        root.Children.Add(new Expander { Header = "Directed relationships (text)", Content = relationships });
        Content = root;
    }

    public void Update(EditorialResearchGraphSnapshot? value, EditorialResearchNodeId? selection, InterfaceTheme currentTheme)
    {
        graph = value;
        selected = selection;
        theme = currentTheme;
        foreach (var button in zoomControls) { button.Foreground = theme.Text; button.Background = theme.Button; }
        Draw();
    }

    public void Select(EditorialResearchNodeId? id)
    {
        selected = id;
        foreach (var (nodeId, button) in nodeButtons)
        {
            button.BorderBrush = nodeId == id ? theme.Accent : theme.Muted;
            button.BorderThickness = new Thickness(nodeId == id ? 3 : 1);
        }
    }

    private void SetZoom(double value)
    {
        zoom = Math.Clamp(value, 0.5, 2);
        Draw();
    }

    private void Draw()
    {
        canvas.Children.Clear();
        relationships.Children.Clear();
        nodeButtons.Clear();
        if (graph is null || graph.Nodes.IsEmpty)
        {
            layout.Update([]);
            canvas.Width = 1; canvas.Height = 1;
            return;
        }
        var positions = layout.Update(graph.Nodes.Select(n => n.Id), graph.Edges);
        canvas.Width = Columns * CellWidth * zoom;
        canvas.Height = (positions.Values.Max() / Columns + 1) * CellHeight * zoom + 20;
        var nodes = graph.Nodes.ToDictionary(n => n.Id);
        var numbers = graph.Nodes.Select((node, index) => (node.Id, Number: index + 1))
            .ToDictionary(x => x.Id, x => x.Number);
        Point Center(int slot) => new(((slot % Columns) * CellWidth + NodeWidth / 2 + 12) * zoom,
            ((slot / Columns) * CellHeight + NodeHeight / 2 + 18) * zoom);
        foreach (var edge in graph.Edges)
        {
            if (!positions.TryGetValue(edge.From, out var fromSlot) ||
                !positions.TryGetValue(edge.To, out var toSlot)) continue;
            var from = Center(fromSlot);
            var to = Center(toSlot);
            if (edge.From == edge.To)
            {
                var loop = new Ellipse { Width = 35 * zoom, Height = 25 * zoom, Stroke = theme.Muted,
                    StrokeThickness = 1.5, IsHitTestVisible = false };
                Canvas.SetLeft(loop, from.X + 40 * zoom);
                Canvas.SetTop(loop, from.Y - 55 * zoom);
                canvas.Children.Add(loop);
                // Mark the loop's direction even when there is no distinct target.
                var tip = new Point(from.X + 75 * zoom, from.Y - 42.5 * zoom);
                canvas.Children.Add(new Polygon
                {
                    Fill = theme.Muted, IsHitTestVisible = false,
                    Points = new Points { tip, new(tip.X - 5 * zoom, tip.Y - 8 * zoom),
                        new(tip.X + 4 * zoom, tip.Y - 8 * zoom) }
                });
            }
            else
            {
                var dx = to.X - from.X; var dy = to.Y - from.Y;
                var boundary = Math.Min((NodeWidth / 2 * zoom) / Math.Max(Math.Abs(dx), 0.001),
                    (NodeHeight / 2 * zoom) / Math.Max(Math.Abs(dy), 0.001));
                var start = new Point(from.X + dx * boundary, from.Y + dy * boundary);
                var end = new Point(to.X - dx * boundary, to.Y - dy * boundary);
                canvas.Children.Add(new Line { StartPoint = start, EndPoint = end, Stroke = theme.Muted,
                    StrokeThickness = 1.5, IsHitTestVisible = false });
                var length = Math.Sqrt(dx * dx + dy * dy);
                var ux = dx / length; var uy = dy / length;
                var arrowBase = new Point(end.X - ux * 10 * zoom, end.Y - uy * 10 * zoom);
                var arrow = new Polygon { Fill = theme.Muted, IsHitTestVisible = false,
                    Points = new Points { end,
                        new(arrowBase.X - uy * 4 * zoom, arrowBase.Y + ux * 4 * zoom),
                        new(arrowBase.X + uy * 4 * zoom, arrowBase.Y - ux * 4 * zoom) } };
                canvas.Children.Add(arrow);
            }
            relationships.Children.Add(new TextBlock
            {
                Text = $"{numbers[edge.From]}. {nodes[edge.From].Title} → {numbers[edge.To]}. {nodes[edge.To].Title}: {edge.Kind ?? "relationship"}",
                Foreground = theme.Text, TextWrapping = TextWrapping.Wrap
            });
        }
        if (relationships.Children.Count == 0)
            relationships.Children.Add(new TextBlock { Text = "No displayed relationships.", Foreground = theme.Text });
        foreach (var node in graph.Nodes)
        {
            var slot = positions[node.Id];
            var label = $"{numbers[node.Id]}. {node.Title}\n{ResearchGraphWindow.StateLabel(node)}";
            var button = new Button
            {
                Width = NodeWidth * zoom, Height = NodeHeight * zoom,
                Padding = new Thickness(5 * zoom), Background = theme.Button, Foreground = theme.Text,
                Content = new TextBlock { Text = label, Foreground = theme.Text, TextWrapping = TextWrapping.Wrap,
                    FontSize = 12 * zoom, MaxHeight = NodeHeight * zoom - 10 * zoom }
            };
            AutomationProperties.SetName(button, label.Replace("\n", ", "));
            ToolTip.SetTip(button, label);
            button.Click += (_, _) => select(node.Id);
            Canvas.SetLeft(button, ((slot % Columns) * CellWidth + 12) * zoom);
            Canvas.SetTop(button, ((slot / Columns) * CellHeight + 18) * zoom);
            nodeButtons[node.Id] = button;
            canvas.Children.Add(button);
        }
        Select(selected);
    }
}
