using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.Styling;
using QuikGraph;
using Scryer;
using Westermo.GraphX.Common.Enums;
using Westermo.GraphX.Common.Models;
using Westermo.GraphX.Controls.Avalonia.Themes.Fluent;
using Westermo.GraphX.Controls.Controls;
using Westermo.GraphX.Controls.Controls.EdgePointers;
using Westermo.GraphX.Controls.Controls.ZoomControl;
using Westermo.GraphX.Controls.Models;
using Westermo.GraphX.Logic.Models;
using Shape = Avalonia.Controls.Shapes.Shape;
using Path = Avalonia.Controls.Shapes.Path;
using Ellipse = Avalonia.Controls.Shapes.Ellipse;

namespace Scryer.Desktop.View;

internal sealed class ResearchVertex(EditorialResearchGraphNode node) : VertexBase
{
    public EditorialResearchNodeId Id => Node.Id;
    public EditorialResearchGraphNode Node { get; set; } = node;
    public string Label => $"{Node.Title}, {ResearchGraphWindow.StateLabel(Node)}" +
        (Node.Cited ? $", {ResearchNodePresentation.RecencyLabel(Node.CitationRecencyPackets)}" : "");
    public override string ToString() => Node.Title;
}

internal sealed class ResearchEdge(ResearchVertex source, ResearchVertex target) : EdgeBase<ResearchVertex>(source, target);
internal sealed class ResearchArea : GraphArea<ResearchVertex, ResearchEdge, BidirectionalGraph<ResearchVertex, ResearchEdge>>;
internal sealed class ResearchCore : GXLogicCore<ResearchVertex, ResearchEdge, BidirectionalGraph<ResearchVertex, ResearchEdge>>;

// GraphX's default templates are not sufficient for this view. Keep the named
// edge parts GraphX needs for routing and arrows, and bind colors to each
// control so palette changes do not require a new graph or layout.
internal sealed class ResearchGraphControlFactory : GraphControlFactory
{
    private readonly ControlTheme vertexTheme;
    private readonly ControlTheme edgeTheme;

    public ResearchGraphControlFactory(ResearchArea area) : base(area)
    {
        vertexTheme = new ControlTheme { TargetType = typeof(VertexControl) };
        vertexTheme.Setters.Add(new Setter(TemplatedControl.TemplateProperty,
            new FuncControlTemplate<VertexControl>((vertex, _) =>
            {
                var label = new TextBlock
                {
                    Text = vertex.Vertex?.ToString(),
                    TextWrapping = TextWrapping.Wrap,
                    MaxWidth = 150,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    TextAlignment = TextAlignment.Center
                };
                label.Bind(TextBlock.ForegroundProperty, new Binding(nameof(VertexControl.Foreground)) { Source = vertex });
                var node = (ResearchVertex)vertex.Vertex!;
                Shape symbol = node.Node.StartingResearch
                    ? new Path
                    {
                        Width = 32, Height = 32, Stretch = Stretch.Uniform,
                        Data = Geometry.Parse("M 50,2 L 61,35 96,35 68,56 79,90 50,69 21,90 32,56 4,35 39,35 Z")
                    }
                    : new Ellipse { Width = 32, Height = 32 };
                symbol.StrokeThickness = 2;
                if (node.Node.Suggested) symbol.StrokeDashArray = new Avalonia.Collections.AvaloniaList<double> { 3, 2 };
                symbol.Bind(Shape.FillProperty, new Binding(nameof(VertexControl.Background)) { Source = vertex });
                symbol.Bind(Shape.StrokeProperty, new Binding(nameof(VertexControl.Foreground)) { Source = vertex });
                var icon = new Grid { Width = 36, Height = 36 };
                icon.Children.Add(symbol);
                var ring = new Border
                {
                    Width = 46, Height = 46, CornerRadius = new CornerRadius(23),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Child = icon
                };
                ring.Bind(Border.BorderBrushProperty, new Binding(nameof(VertexControl.BorderBrush)) { Source = vertex });
                ring.Bind(Border.BorderThicknessProperty, new Binding(nameof(VertexControl.BorderThickness)) { Source = vertex });
                var column = new StackPanel { Orientation = Orientation.Vertical, Spacing = 2 };
                column.Children.Add(ring);
                column.Children.Add(label);
                return column;
            })));

        edgeTheme = new ControlTheme { TargetType = typeof(EdgeControl) };
        edgeTheme.Setters.Add(new Setter(TemplatedControl.TemplateProperty,
            new FuncControlTemplate<EdgeControl>((edge, scope) =>
            {
                var path = new Path { Name = "PART_edgePath", StrokeThickness = 1.5 };
                path.Bind(Shape.StrokeProperty, new Binding(nameof(EdgeControl.Foreground)) { Source = edge });
                var arrowShape = new Path
                {
                    Data = Geometry.Parse("M0,0.5 L1,1 1,0 Z"),
                    Stretch = Stretch.Uniform, Width = 9, Height = 9
                };
                arrowShape.Bind(Shape.FillProperty, new Binding(nameof(EdgeControl.Foreground)) { Source = edge });
                var arrow = new DefaultEdgePointer
                {
                    Name = "PART_EdgePointerForTarget", NeedRotation = true,
                    IsVisible = false, Content = arrowShape
                };
                var loop = new Path
                {
                    Name = "PART_SelfLoopedEdge", Width = 10, Height = 10,
                    Stretch = Stretch.Uniform,
                    Data = Geometry.Parse("M 5,0 L 6.2,3.5 10,3.5 7,5.8 8.2,9.5 5,7.3 1.8,9.5 3,5.8 0,3.5 3.8,3.5 Z")
                };
                loop.Bind(Shape.FillProperty, new Binding(nameof(EdgeControl.Foreground)) { Source = edge });
                scope.Register(path.Name, path);
                scope.Register(arrow.Name, arrow);
                scope.Register(loop.Name, loop);
                var grid = new Grid();
                grid.Children.Add(path);
                grid.Children.Add(arrow);
                grid.Children.Add(loop);
                return grid;
            })));
    }

    public override VertexControl CreateVertexControl(object vertexData)
    {
        var control = base.CreateVertexControl(vertexData);
        control.Theme = vertexTheme;
        return control;
    }

    public override EdgeControl CreateEdgeControl(VertexControl source, VertexControl target, object edge,
        bool showArrows = true, bool isVisible = true)
    {
        var control = base.CreateEdgeControl(source, target, edge, showArrows, isVisible);
        control.Theme = edgeTheme;
        return control;
    }
}

public sealed class ResearchDiagram : UserControl
{
    private readonly Action<EditorialResearchNodeId> select;
    private readonly ZoomControl zoom = new() { AllowZoomingWithoutCtrl = true, Height = 380 };
    private readonly Border graphSurface = new() { BorderThickness = new Thickness(1) };
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock legend = new()
    {
        Text = "☆ Starting research  ○ Other article  Fill: cited  Dashed outline: current offer  ◎ Selected",
        TextWrapping = TextWrapping.Wrap
    };
    private readonly WrapPanel ageLegend = new() { Orientation = Orientation.Horizontal };
    private readonly StackPanel relationships = new() { Spacing = 3 };
    private readonly Button fit = new() { Content = "Fit graph" };
    private readonly Button relayout = new() { Content = "Relayout" };
    private EditorialResearchGraphSnapshot? graph;
    private EditorialResearchNodeId? selected;
    private InterfaceTheme theme;
    private ResearchArea? area;
    private bool attached;
    private bool busy;
    private int revision;

    public ResearchDiagram(Action<EditorialResearchNodeId> select, InterfaceTheme theme)
    {
        this.select = select;
        this.theme = theme;
        Styles.Add(new GraphXFluentTheme());
        fit.Click += (_, _) => FitGraph();
        relayout.Click += async (_, _) => await Relayout();
        var toolbar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        toolbar.Children.Add(fit);
        toolbar.Children.Add(relayout);
        var root = new StackPanel { Spacing = 6 };
        graphSurface.Child = zoom;
        root.Children.Add(graphSurface);
        root.Children.Add(toolbar);
        root.Children.Add(legend);
        root.Children.Add(ageLegend);
        root.Children.Add(status);
        root.Children.Add(new Expander { Header = "Directed relationships (text)", Content = relationships, IsVisible = false });
        Content = root;
        AttachedToVisualTree += (_, _) => { attached = true; StartPending(); };
        DetachedFromVisualTree += (_, _) =>
        {
            attached = false;
            revision++;
            if (area is null) zoom.Content = null;
        };
    }

    public void Update(EditorialResearchGraphSnapshot? value, EditorialResearchNodeId? selection, InterfaceTheme currentTheme)
    {
        var changed = !SameDiagram(graph, value);
        graph = value;
        selected = selection;
        theme = currentTheme;
        fit.Foreground = relayout.Foreground = theme.Text;
        fit.Background = relayout.Background = theme.Button;
        status.Foreground = theme.Text;
        legend.Foreground = theme.Text;
        UpdateAgeLegend();
        graphSurface.Background = zoom.Background = theme.Background;
        graphSurface.BorderBrush = theme.Muted;
        BuildRelationships();
        if (!changed && area is not null && value is not null)
        {
            var latest = value.Nodes.ToDictionary(n => n.Id);
            foreach (var (vertex, control) in area.VertexList)
                if (latest.TryGetValue(vertex.Id, out var node))
                {
                    vertex.Node = node;
                    AutomationProperties.SetName(control, vertex.Label);
                    ToolTip.SetTip(control, vertex.Label);
                }
        }
        if (changed)
        {
            revision++;
            // Never display the previous snapshot as though it were current.
            area = null;
            zoom.Content = null;
            status.Text = value is null ? "Research graph unavailable." :
                value.Nodes.IsEmpty ? "No recent research or current suggestions." : "Laying out research graph…";
            StartPending();
        }
        else if (value is null) status.Text = "Research graph unavailable.";
        else if (value.Nodes.IsEmpty) status.Text = "No recent research or current suggestions.";
        ApplySelection();
    }

    public void Select(EditorialResearchNodeId? id)
    {
        selected = id;
        ApplySelection();
    }

    private void UpdateAgeLegend()
    {
        ageLegend.Children.Clear();
        ageLegend.Children.Add(new TextBlock { Text = "Created editorial turns since citation: ", Foreground = theme.Text });
        ToolTip.SetTip(ageLegend, "Counts created editorial packets, including in-progress, failed and cancelled turns; excludes other actions.");
        foreach (var (age, caption) in new[] { (0, "0"), (1, "1–2"), (3, "3–5"), (6, "6+") })
        {
            var sample = new Ellipse { Width = 10, Height = 10, Stroke = theme.Text, StrokeThickness = 1,
                Fill = ResearchNodePresentation.CitationFill(theme, age), Margin = new Thickness(5, 2, 3, 0) };
            ageLegend.Children.Add(sample);
            ageLegend.Children.Add(new TextBlock { Text = caption, Foreground = theme.Text });
        }
    }

    private static bool SameDiagram(EditorialResearchGraphSnapshot? a, EditorialResearchGraphSnapshot? b)
    {
        if (ReferenceEquals(a, b)) return true;
        if (a is null || b is null || a.Nodes.Length != b.Nodes.Length || !a.Edges.SequenceEqual(b.Edges)) return false;
        for (var i = 0; i < a.Nodes.Length; i++)
        {
            var x = a.Nodes[i];
            var y = b.Nodes[i];
            if (x.Id != y.Id || x.Title != y.Title || x.Cited != y.Cited ||
                x.StartingResearch != y.StartingResearch || x.Suggested != y.Suggested ||
                (x.CitationRecencyPackets is null) != (y.CitationRecencyPackets is null)) return false;
        }
        return true;
    }

    private void BuildRelationships()
    {
        relationships.Children.Clear();
        if (graph is not null)
        {
            var nodes = graph.Nodes.Select((node, index) => (node, number: index + 1))
                .ToDictionary(x => x.node.Id);
            foreach (var edge in graph.Edges)
            {
                if (!nodes.TryGetValue(edge.From, out var from) || !nodes.TryGetValue(edge.To, out var to)) continue;
                relationships.Children.Add(new TextBlock
                {
                    Text = $"{from.number}. {from.node.Title} → {to.number}. {to.node.Title}: {edge.Kind ?? "relationship"}",
                    Foreground = theme.Text, TextWrapping = TextWrapping.Wrap
                });
            }
        }
        if (relationships.Children.Count == 0)
            relationships.Children.Add(new TextBlock { Text = "No displayed relationships.", Foreground = theme.Text });
    }

    private async void StartPending()
    {
        if (!attached || busy || graph is null || graph.Nodes.IsEmpty || area is not null) return;
        busy = true;
        var version = revision;
        var snapshot = graph;
        try
        {
            var candidate = new ResearchArea
            {
                LogicCore = new ResearchCore
                {
                    DefaultLayoutAlgorithm = LayoutAlgorithmTypeEnum.FR,
                    DefaultOverlapRemovalAlgorithm = OverlapRemovalAlgorithmTypeEnum.FSA,
                    DefaultEdgeRoutingAlgorithm = EdgeRoutingAlgorithmTypeEnum.None,
                    EnableParallelEdges = true,
                    ParallelEdgeDistance = 18,
                    EdgeCurvingEnabled = false
                },
                SelectionMode = SelectionMode.Single,
                SelectedVertices = new HashSet<ResearchVertex>(),
                Background = theme.Background
            };
            var vertices = snapshot.Nodes.Select(n => new ResearchVertex(n)).ToArray();
            candidate.ControlFactory = new ResearchGraphControlFactory(candidate);
            var byId = vertices.ToDictionary(n => n.Id);
            var data = new BidirectionalGraph<ResearchVertex, ResearchEdge>(true);
            data.AddVertexRange(vertices);
            foreach (var edge in snapshot.Edges)
                if (byId.TryGetValue(edge.From, out var from) && byId.TryGetValue(edge.To, out var to))
                    data.AddEdge(new ResearchEdge(from, to));
            // GraphX measures templated controls while generating. Mount only this
            // revision's area, and remove it immediately if a newer snapshot arrives.
            zoom.Content = candidate;
            await candidate.GenerateGraph(data);
            if (!attached || version != revision) return;
            // Recency can change without requiring another layout. Reconcile
            // with the newest same-diagram snapshot after the asynchronous work.
            var latestNodes = graph?.Nodes.ToDictionary(n => n.Id);
            if (latestNodes is not null)
                foreach (var node in vertices)
                    if (latestNodes.TryGetValue(node.Id, out var latest)) node.Node = latest;
            candidate.SetVerticesDrag(true, true);
            candidate.ShowAllEdgesLabels(false);
            foreach (var edge in candidate.EdgesList.Values)
            {
                edge.IsHitTestVisible = false;
                edge.Foreground = theme.Muted;
                edge.StrokeThickness = 1.5;
            }
            foreach (var (node, vertex) in candidate.VertexList)
            {
                AutomationProperties.SetName(vertex, node.Label.Replace("\n", ", "));
                ToolTip.SetTip(vertex, node.Label);
                vertex.AddHandler(InputElement.PointerPressedEvent, (_, e) =>
                {
                    if (attached && ReferenceEquals(area, candidate))
                        select(node.Id);
                    e.Handled = true;
                }, RoutingStrategies.Bubble, handledEventsToo: true);
            }
            area = candidate;
            zoom.Content = candidate;
            status.Text = "";
            ApplySelection();
            Dispatcher.UIThread.Post(() => { if (attached && ReferenceEquals(area, candidate)) FitGraph(); }, DispatcherPriority.Loaded);
        }
        catch (Exception)
        {
            if (attached && version == revision)
            {
                zoom.Content = null;
                status.Text = "Graph layout failed; research articles could not be displayed.";
            }
        }
        finally
        {
            busy = false;
            // Retry only when a newer snapshot arrived, never automatically retry failure.
            if (version != revision) StartPending();
        }
    }

    private void ApplySelection()
    {
        if (area is null) return;
        area.Background = theme.Background;
        foreach (var (node, vertex) in area.VertexList)
        {
            vertex.IsSelected = node.Id == selected;
            vertex.Background = node.Node.Cited
                ? ResearchNodePresentation.CitationFill(theme, node.Node.CitationRecencyPackets)
                : Brushes.Transparent;
            vertex.Foreground = theme.Text;
            vertex.BorderBrush = node.Id == selected ? theme.Accent : Brushes.Transparent;
            vertex.BorderThickness = new Thickness(2);
        }
        foreach (var edge in area.EdgesList.Values) edge.Foreground = theme.Muted;
    }

    private async Task Relayout()
    {
        if (busy || !attached) return;
        if (area is null)
        {
            if (graph is not null && !graph.Nodes.IsEmpty)
            {
                status.Text = "Laying out research graph…";
                revision++;
                StartPending();
            }
            return;
        }
        busy = true;
        var current = area;
        var version = revision;
        status.Text = "Relayout in progress…";
        try
        {
            await current.RelayoutGraph(true);
            if (attached && version == revision && ReferenceEquals(area, current))
            {
                status.Text = "";
                Dispatcher.UIThread.Post(() => { if (attached && ReferenceEquals(area, current)) FitGraph(); }, DispatcherPriority.Loaded);
            }
        }
        catch (Exception)
        {
            if (attached && version == revision) status.Text = "Relayout failed.";
        }
        finally
        {
            busy = false;
            if (version != revision) StartPending();
        }
    }

    private void FitGraph()
    {
        if (!attached || area is null) return;
        var vertices = area.VertexList.Values.ToArray();
        if (vertices.Length == 0) return;
        const double margin = 80;
        var left = vertices.Min(v => v.GetPosition().X) - margin;
        var top = vertices.Min(v => v.GetPosition().Y) - margin;
        var right = vertices.Max(v => v.GetPosition().X + v.Bounds.Width) + margin;
        var bottom = vertices.Max(v => v.GetPosition().Y + v.Bounds.Height) + margin;
        if (double.IsFinite(left) && double.IsFinite(top) && double.IsFinite(right) && double.IsFinite(bottom) &&
            right > left && bottom > top)
            zoom.ZoomToContent(new Rect(left, top, right - left, bottom - top));
    }
}
