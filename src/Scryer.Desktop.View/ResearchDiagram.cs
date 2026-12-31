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

namespace Scryer.Desktop.View;

internal sealed class ResearchVertex(EditorialResearchNodeId id, string label) : VertexBase
{
    public EditorialResearchNodeId Id { get; } = id;
    public string Label { get; } = label;
    public override string ToString() => Label;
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
                    MaxWidth = 180
                };
                label.Bind(TextBlock.ForegroundProperty, new Binding(nameof(VertexControl.Foreground)) { Source = vertex });
                var border = new Border
                {
                    Padding = new Thickness(12, 8),
                    CornerRadius = new CornerRadius(5),
                    Child = label
                };
                border.Bind(Border.BackgroundProperty, new Binding(nameof(VertexControl.Background)) { Source = vertex });
                border.Bind(Border.BorderBrushProperty, new Binding(nameof(VertexControl.BorderBrush)) { Source = vertex });
                border.Bind(Border.BorderThicknessProperty, new Binding(nameof(VertexControl.BorderThickness)) { Source = vertex });
                return border;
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
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap };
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
        root.Children.Add(new TextBlock
        {
            Text = "Select an article to inspect it. Wheel zooms; middle-drag or Shift-drag pans. Drag nodes to move them. Relationships are listed below.",
            TextWrapping = TextWrapping.Wrap
        });
        root.Children.Add(toolbar);
        root.Children.Add(status);
        root.Children.Add(zoom);
        root.Children.Add(new Expander { Header = "Directed relationships (text)", Content = relationships });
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
        zoom.Background = theme.State;
        BuildRelationships();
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

    private static bool SameDiagram(EditorialResearchGraphSnapshot? a, EditorialResearchGraphSnapshot? b)
    {
        if (ReferenceEquals(a, b)) return true;
        if (a is null || b is null || a.Nodes.Length != b.Nodes.Length || !a.Edges.SequenceEqual(b.Edges)) return false;
        for (var i = 0; i < a.Nodes.Length; i++)
        {
            var x = a.Nodes[i];
            var y = b.Nodes[i];
            if (x.Id != y.Id || x.Title != y.Title || x.Cited != y.Cited ||
                x.StartingResearch != y.StartingResearch || x.Suggested != y.Suggested) return false;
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
                Background = theme.State
            };
            var vertices = snapshot.Nodes.Select((n, i) =>
                new ResearchVertex(n.Id, $"{i + 1}. {n.Title}\n{ResearchGraphWindow.StateLabel(n)}")).ToArray();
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
            status.Text = "Select or drag a node. Parallel links and self-links may be difficult to distinguish; use the text list below.";
            ApplySelection();
            Dispatcher.UIThread.Post(() => { if (attached && ReferenceEquals(area, candidate)) FitGraph(); }, DispatcherPriority.Loaded);
        }
        catch (Exception)
        {
            if (attached && version == revision)
            {
                zoom.Content = null;
                status.Text = "Graph layout failed. Use the article and relationship text lists.";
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
        area.Background = theme.State;
        foreach (var (node, vertex) in area.VertexList)
        {
            vertex.IsSelected = node.Id == selected;
            vertex.Background = theme.Button;
            vertex.Foreground = theme.Text;
            vertex.BorderBrush = node.Id == selected ? theme.Accent : theme.Muted;
            vertex.BorderThickness = new Thickness(node.Id == selected ? 3 : 1);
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
                status.Text = "Relayout complete. Use the text list for directed relationships.";
                Dispatcher.UIThread.Post(() => { if (attached && ReferenceEquals(area, current)) FitGraph(); }, DispatcherPriority.Loaded);
            }
        }
        catch (Exception)
        {
            if (attached && version == revision) status.Text = "Relayout failed. Use the article and relationship text lists.";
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
