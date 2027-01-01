using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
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
using System.Runtime.CompilerServices;
using QuikGraph;
using Scryer;
using Westermo.GraphX.Common.Enums;
using Westermo.GraphX.Common.Models;
using Westermo.GraphX.Controls.Avalonia.Themes.Fluent;
using Westermo.GraphX.Controls.Controls;
using Westermo.GraphX.Controls.Controls.EdgePointers;
using Westermo.GraphX.Controls.Controls.VertexConnectionPoints;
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
    public string Hint => $"{Label}\nDouble-click to search: {ResearchNodePresentation.SearchInquiry(Node.Title)}";
    public override string ToString() => Node.Title;
}

internal sealed class ResearchEdge : EdgeBase<ResearchVertex>
{
    // Both ends use the symbol envelope rather than the containing label bounds.
    public const int SymbolConnectionId = 1;
    public ResearchEdge(ResearchVertex source, ResearchVertex target, EditorialResearchEdgeId id) : base(source, target)
    {
        ResearchId = id;
        SourceConnectionPointId = SymbolConnectionId;
        TargetConnectionPointId = SymbolConnectionId;
    }
    public EditorialResearchEdgeId ResearchId { get; }
}
internal sealed class ResearchArea : GraphArea<ResearchVertex, ResearchEdge, BidirectionalGraph<ResearchVertex, ResearchEdge>>;
internal sealed class ResearchCore : GXLogicCore<ResearchVertex, ResearchEdge, BidirectionalGraph<ResearchVertex, ResearchEdge>>;

// Exit drawings are not graph members, controls per node, or actionable peers.
internal sealed class ResearchDepartureLayer : Control
{
    private static readonly Geometry StartingStar = Geometry.Parse(
        "M 50,2 L 61,35 96,35 68,56 79,90 50,69 21,90 32,56 4,35 39,35 Z");
    internal readonly List<ResearchDeparture> Departures = [];
    internal void RemoveWhere(Func<ResearchDeparture, bool> predicate)
    {
        foreach (var departure in Departures.Where(predicate).ToArray())
        {
            Departures.Remove(departure);
        }
    }
    internal void Clear() => RemoveWhere(_ => true);
    protected override AutomationPeer OnCreateAutomationPeer() => new ResearchDeparturePeer(this);
    public override void Render(DrawingContext context)
    {
        base.Render(context);
        foreach (var departure in Departures)
        {
            using var opacity = context.PushOpacity(departure.Alpha);
            var pen = new Pen(departure.Stroke, 1.5);
            if (departure.End is Point end)
            {
                if (end == departure.Position)
                    context.DrawEllipse(null, pen, new Point(end.X + 10, end.Y - 10), 8, 8);
                else
                {
                    context.DrawLine(pen, departure.Position, end);
                    var direction = end - departure.Position;
                    var length = Math.Sqrt(direction.X * direction.X + direction.Y * direction.Y);
                    if (length > 0)
                    {
                        var unit = direction / length;
                        var side = new Vector(-unit.Y, unit.X);
                        context.DrawLine(pen, end, end - unit * 9 + side * 4);
                        context.DrawLine(pen, end, end - unit * 9 - side * 4);
                    }
                }
            }
            else
            {
                var center = departure.Position + new Vector(departure.Size.Width / 2, 23);
                if (departure.Selected)
                    context.DrawEllipse(null, new Pen(departure.SelectionStroke, 2), center, 22, 22);
                var symbolPen = new Pen(departure.Stroke, 2,
                    departure.Suggested ? new DashStyle(new double[] { 3, 2 }, 0) : null);
                if (departure.Starting)
                {
                    using (context.PushTransform(Matrix.CreateScale(0.32, 0.32) *
                        Matrix.CreateTranslation(center.X - 16, center.Y - 16)))
                        context.DrawGeometry(departure.Fill,
                            new Pen(departure.Stroke, 6.25,
                                departure.Suggested ? new DashStyle(new double[] { 3, 2 }, 0) : null),
                            StartingStar);
                }
                else context.DrawEllipse(departure.Fill, symbolPen, center, 16, 16);
                var text = new FormattedText(departure.Label, System.Globalization.CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight, new Typeface(departure.Font), 12, departure.Stroke);
                text.MaxTextWidth = Math.Max(1, Math.Min(150, departure.Size.Width));
                context.DrawText(text, departure.Position + new Vector(
                    (departure.Size.Width - text.Width) / 2, 48));
            }
        }
    }
}
internal sealed class ResearchDeparturePeer(Control owner) : ControlAutomationPeer(owner)
{
    protected override bool IsControlElementCore() => false;
    protected override bool IsContentElementCore() => false;
}
internal sealed class ResearchDeparture(EditorialResearchNodeId? id, Point position, Size size, string label,
    IBrush fill, IBrush stroke, Point? end, double alpha, EditorialResearchEdgeId? edgeId = null,
    bool starting = false, bool suggested = false, bool selected = false, IBrush? selectionStroke = null,
    FontFamily? font = null)
{
    public EditorialResearchNodeId? Id { get; } = id;
    public EditorialResearchEdgeId? EdgeId { get; } = edgeId;
    public Point Position { get; } = position;
    public Size Size { get; } = size;
    public string Label { get; } = label;
    public IBrush Fill { get; } = fill;
    public IBrush Stroke { get; } = stroke;
    public Point? End { get; } = end;
    public bool Starting { get; } = starting;
    public bool Suggested { get; } = suggested;
    public bool Selected { get; } = selected;
    public IBrush SelectionStroke { get; } = selectionStroke ?? Brushes.Transparent;
    public FontFamily Font { get; } = font ?? FontFamily.Default;
    public double Alpha { get; set; } = alpha;
}

// GraphX can retain the previous template's connection-point root across
// template applications. Re-register against the current namescope instead.
internal sealed class ResearchVertexControl(object data) : VertexControl(data, true, true)
{
    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        VertexConnectionPointsList.Clear();
        VCPRoot = e.NameScope.Find<Panel>("PART_vcproot");
        try
        {
            base.OnApplyTemplate(e);
        }
        catch
        {
            VertexConnectionPointsList.Clear();
            VCPRoot = null;
            throw;
        }
    }
}

// GraphX's default templates are not sufficient for this view. Keep the named
// edge parts GraphX needs for routing and arrows, and bind colors to each
// control so palette changes do not require a new graph or layout.
internal sealed class ResearchGraphControlFactory : GraphControlFactory
{
    private readonly ControlTheme vertexTheme;
    private readonly ControlTheme edgeTheme;
    private readonly ConditionalWeakTable<VertexControl, VertexPresentation> presentations = new();

    private sealed class VertexPresentation(VertexControl vertex, TextBlock label, StaticVertexConnectionPoint connection)
    {
        public void Refresh()
        {
            var node = (ResearchVertex)vertex.Vertex!;
            label.Text = node.Node.Title;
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
            symbol.Name = "ResearchSymbol";
            connection.Content = symbol;
        }
    }

    public ResearchGraphControlFactory(ResearchArea area) : base(area)
    {
        vertexTheme = new ControlTheme { TargetType = typeof(VertexControl) };
        vertexTheme.Setters.Add(new Setter(TemplatedControl.TemplateProperty,
            new FuncControlTemplate<VertexControl>((vertex, scope) =>
            {
                var label = new TextBlock
                {
                    Name = "ResearchLabel",
                    Text = vertex.Vertex?.ToString(),
                    TextWrapping = TextWrapping.Wrap,
                    MaxWidth = 150,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    TextAlignment = TextAlignment.Center
                };
                label.Bind(TextBlock.ForegroundProperty, new Binding(nameof(VertexControl.Foreground)) { Source = vertex });
                var icon = new Grid { Width = 36, Height = 36 };
                // A circle is exact for ordinary nodes and an intentional
                // circular-envelope approximation for the starting star.
                var connection = new StaticVertexConnectionPoint
                {
                    Name = "ResearchSymbolConnection",
                    Id = ResearchEdge.SymbolConnectionId,
                    Width = 32, Height = 32,
                    Shape = VertexShape.Circle,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                icon.Children.Add(connection);
                var presentation = new VertexPresentation(vertex, label, connection);
                presentations.Remove(vertex);
                presentations.Add(vertex, presentation);
                presentation.Refresh();
                var ring = new Border
                {
                    Width = 46, Height = 46, CornerRadius = new CornerRadius(23),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Child = icon
                };
                ring.Bind(Border.BorderBrushProperty, new Binding(nameof(VertexControl.BorderBrush)) { Source = vertex });
                ring.Bind(Border.BorderThicknessProperty, new Binding(nameof(VertexControl.BorderThickness)) { Source = vertex });
                var column = new StackPanel { Name = "PART_vcproot", Orientation = Orientation.Vertical, Spacing = 2 };
                column.Children.Add(ring);
                column.Children.Add(label);
                scope.Register(column.Name, column);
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
        var control = new ResearchVertexControl(vertexData) { RootArea = FactoryRootArea };
        control.Theme = vertexTheme;
        return control;
    }

    public void RefreshVertex(VertexControl control)
    {
        // If the template has not yet been applied, it reads the latest node
        // when it is created. Otherwise update its parts synchronously.
        if (presentations.TryGetValue(control, out var presentation))
            presentation.Refresh();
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
    private readonly Action<EditorialResearchNodeId> search;
    private EditorialResearchNodeId? previousPressedNode;
    private readonly ZoomControl zoom = new()
    {
        AllowZoomingWithoutCtrl = true, IsAnimationEnabled = false,
        Mode = Westermo.GraphX.Controls.Controls.ZoomControl.SupportClasses.ZoomControlModes.Custom
    };
    private readonly Border graphSurface = new() { BorderThickness = new Thickness(1) };
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock legend = new()
    {
        Text = "☆  Starting research\n○  Other article\n●  Fill: cited\n┄  Current offer\n◎  Selected",
        TextWrapping = TextWrapping.Wrap
    };
    private readonly StackPanel ageLegend = new() { Spacing = 3 };
    private readonly StackPanel relationships = new() { Spacing = 3 };
    private readonly Button fit = new() { Content = "Fit graph" };
    private readonly Button fitRecent = new() { Content = "Fit recent research" };
    private readonly TextBlock fitStatus = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Button retry = new() { Content = "Retry graph", IsVisible = false };
    private EditorialResearchGraphSnapshot? graph;
    private EditorialResearchNodeId? selected;
    private InterfaceTheme theme;
    private ResearchArea? area;
    private ResearchDepartureLayer? departures;
    private Dictionary<EditorialResearchNodeId, Point>? motionTargets;
    private readonly ResearchLayoutRequests targetRequests = new();
    private bool targetPending;
    private bool targetFailed;
    private HashSet<EditorialResearchNodeId> targetRetained = [];
    private readonly HashSet<IPointer> interactingPointers = [];
    private int interactionRevision;
    private TopLevel? pointerRoot;
    private bool attached;
    private bool busy;
    private int revision;
    private bool viewportTouched;
    private bool initialFitAttempted;
    private int fitAnimationRevision;
    private int viewportInteractionRevision;
    private int automaticFitInteractionRevision;

    public ResearchDiagram(Action<EditorialResearchNodeId> select, Action<EditorialResearchNodeId> search, InterfaceTheme theme)
    {
        this.select = select;
        this.search = search;
        this.theme = theme;
        static void HideWhenEmpty(TextBlock block)
        {
            block.IsVisible = !string.IsNullOrEmpty(block.Text);
            block.PropertyChanged += (_, e) =>
            {
                if (e.Property == TextBlock.TextProperty)
                    block.IsVisible = !string.IsNullOrEmpty(block.Text);
            };
        }
        HideWhenEmpty(status);
        HideWhenEmpty(fitStatus);
        Styles.Add(new GraphXFluentTheme());
        fit.Click += (_, _) => { viewportTouched = true; viewportInteractionRevision++; FitGraph(animate: true); };
        fitRecent.Click += (_, _) => { viewportTouched = true; viewportInteractionRevision++; FitGraph(recentOnly: true, animate: true); };
        zoom.AddHandler(InputElement.PointerPressedEvent, (_, _) => { viewportTouched = true; viewportInteractionRevision++; CancelFitAnimation(); },
            RoutingStrategies.Tunnel, handledEventsToo: true);
        zoom.AddHandler(InputElement.PointerWheelChangedEvent, (_, _) => { viewportTouched = true; viewportInteractionRevision++; CancelFitAnimation(); },
            RoutingStrategies.Tunnel, handledEventsToo: true);
        zoom.AddHandler(InputElement.KeyDownEvent, (_, _) => { viewportTouched = true; viewportInteractionRevision++; CancelFitAnimation(); },
            RoutingStrategies.Tunnel, handledEventsToo: true);
        ((AvaloniaObject)zoom).PropertyChanged += (_, e) =>
        {
            if (e.Property == BoundsProperty) { viewportInteractionRevision++; CancelFitAnimation(); }
        };
        retry.Click += (_, _) =>
        {
            if (attached && area is not null && graph is not null && targetFailed)
            {
                targetFailed = false;
                retry.IsVisible = false;
                targetPending = true;
                StartTargetLayout(area);
                return;
            }
            if (!attached || busy || area is not null || graph is null || graph.Nodes.IsEmpty) return;
            retry.IsVisible = false;
            status.Text = "Laying out research graph…";
            StartPending();
        };
        var toolbar = new StackPanel { Orientation = Orientation.Vertical, Spacing = 8 };
        toolbar.Children.Add(fit);
        toolbar.Children.Add(fitRecent);
        toolbar.Children.Add(retry);
        var root = new DockPanel { LastChildFill = true };
        graphSurface.Child = zoom;
        var map = new Grid { ColumnDefinitions = new ColumnDefinitions("*,180"), ColumnSpacing = 12 };
        map.Children.Add(graphSurface);
        var legendColumn = new StackPanel { Spacing = 10, Children = { legend, ageLegend, toolbar } };
        Grid.SetColumn(legendColumn, 1);
        map.Children.Add(legendColumn);
        DockPanel.SetDock(fitStatus, Dock.Bottom);
        root.Children.Add(fitStatus);
        DockPanel.SetDock(status, Dock.Bottom);
        root.Children.Add(status);
        var relationshipList = new Expander { Header = "Directed relationships (text)", Content = relationships, IsVisible = false };
        DockPanel.SetDock(relationshipList, Dock.Bottom);
        root.Children.Add(relationshipList);
        root.Children.Add(map);
        Content = root;
        AttachedToVisualTree += (_, _) =>
        {
            attached = true;
            pointerRoot = TopLevel.GetTopLevel(this);
            pointerRoot?.AddHandler(InputElement.PointerReleasedEvent, OnPointerReleased,
                RoutingStrategies.Tunnel, handledEventsToo: true);
            motionTargets = null;
            if (area is not null)
            {
                foreach (var control in area.VertexList.Values) control.Opacity = 1;
                foreach (var control in area.EdgesList.Values) control.Opacity = 1;
                departures?.Clear();
                departures?.InvalidateVisual();
                ApplySelection();
            }
            StartPending();
            if (area is not null && targetPending) StartTargetLayout(area);
        };
        DetachedFromVisualTree += (_, _) =>
        {
            attached = false;
            previousPressedNode = null;
            CancelFitAnimation();
            pointerRoot?.RemoveHandler(InputElement.PointerReleasedEvent, OnPointerReleased);
            pointerRoot = null;
            revision++;
            targetRequests.Cancel();
            targetPending |= motionTargets is not null;
            interactingPointers.Clear();
            interactionRevision++;
            motionTargets = null;
            if (area is not null)
            {
                foreach (var control in area.VertexList.Values) control.Opacity = 1;
                foreach (var control in area.EdgesList.Values) control.Opacity = 1;
            }
            departures?.Clear();
            departures?.InvalidateVisual();
            ApplySelection();
            if (area is null) zoom.Content = null;
        };
    }

    public void Update(EditorialResearchGraphSnapshot? value, EditorialResearchNodeId? selection, InterfaceTheme currentTheme)
    {
        var previous = graph;
        var changed = !SameDiagram(graph, value);
        var themeChanged = !Equals(theme, currentTheme);
        if (changed) CancelFitAnimation();
        graph = value;
        if (!ReferenceEquals(previous, value)) fitStatus.Text = "";
        selected = selection;
        theme = currentTheme;
        fit.Foreground = theme.Text;
        fit.Background = theme.Button;
        fitRecent.Foreground = theme.Text;
        fitRecent.Background = theme.Button;
        fitStatus.Foreground = theme.Text;
        retry.Foreground = theme.Text;
        retry.Background = theme.Button;
        status.Foreground = theme.Text;
        legend.Foreground = theme.Text;
        UpdateAgeLegend();
        graphSurface.Background = zoom.Background = theme.Background;
        graphSurface.BorderBrush = theme.Muted;
        BuildRelationships();
        if (area is not null && value is not null && previous is not null)
        {
            try
            {
                Reconcile(previous, value, themeChanged);
            }
            catch (Exception)
            {
                // Never leave a partially reconciled graph actionable.
                revision++;
                targetRequests.Cancel();
                targetPending = false;
                targetFailed = false;
                departures?.Clear();
                area = null;
                departures = null;
                zoom.Content = null;
                status.Text = "Graph update failed; research articles could not be displayed.";
                retry.IsVisible = value.Nodes.Length > 0;
                return;
            }
            return;
        }
        if (changed)
        {
            revision++;
            targetRequests.Cancel();
            targetPending = false;
            targetFailed = false;
            // Never display the previous snapshot as though it were current.
            departures?.Clear();
            area = null;
            departures = null;
            motionTargets = null;
            zoom.Content = null;
            status.Text = value is null ? "Research graph unavailable." :
                value.Nodes.IsEmpty ? "No recent research or current suggestions." : "Laying out research graph…";
            retry.IsVisible = false;
            StartPending();
        }
        else if (value is null) status.Text = "Research graph unavailable.";
        else if (value.Nodes.IsEmpty) status.Text = "No recent research or current suggestions.";
        ApplySelection();
    }

    public void Select(EditorialResearchNodeId? id)
    {
        selected = id;
        ApplySelection(false);
    }

    private void ConfigureVertex(ResearchArea owner, ResearchVertex node, VertexControl vertex)
    {
        AutomationProperties.SetName(vertex, node.Label.Replace("\n", ", "));
        ToolTip.SetTip(vertex, node.Hint);
        vertex.AddHandler(InputElement.PointerPressedEvent, (_, e) =>
        {
            if (!attached || !ReferenceEquals(area, owner)) return;
            // A press interrupts pending motion before GraphX begins a drag.
            interactingPointers.Add(e.Pointer);
            interactionRevision++;
            revision++;
            targetRequests.Cancel();
            targetPending |= motionTargets is not null;
            motionTargets = null;
            foreach (var control in owner.VertexList.Values) control.Opacity = 1;
            foreach (var control in owner.EdgesList.Values) control.Opacity = 1;
            departures?.Clear();
            departures?.InvalidateVisual();
            ApplySelection();
            if (attached && ReferenceEquals(area, owner) &&
                owner.VertexList.TryGetValue(node, out var current) && ReferenceEquals(current, vertex) &&
                graph is not null && graph.Nodes.Any(n => n.Id == node.Id))
            {
                select(node.Id);
                if (e.GetCurrentPoint(vertex).Properties.IsLeftButtonPressed)
                {
                    var activate = e.ClickCount == 2 && previousPressedNode == node.Id;
                    previousPressedNode = node.Id;
                    if (activate) search(node.Id);
                }
                else previousPressedNode = null;
            }
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
        vertex.AddHandler(InputElement.PointerCaptureLostEvent, (_, e) => OnCaptureLost(e.Pointer),
            RoutingStrategies.Direct, handledEventsToo: true);
    }

    private void OnCaptureLost(IPointer pointer)
    {
        // Capture can transfer while a pointer is still pressed. Inspect it
        // after the transfer rather than treating every lost event as release.
        var interaction = interactionRevision;
        Dispatcher.UIThread.Post(() =>
        {
            if (interaction == interactionRevision && pointer.Captured is null) EndInteraction(pointer);
        }, DispatcherPriority.Input);
    }

    private void EndInteraction(IPointer pointer)
    {
        if (!interactingPointers.Remove(pointer)) return;
        var interaction = ++interactionRevision;
        // Let GraphX finish its release/capture-lost processing before reading
        // positions; a new press or detach invalidates this posted continuation.
        Dispatcher.UIThread.Post(() =>
        {
            if (attached && interaction == interactionRevision && interactingPointers.Count == 0 &&
                targetPending && area is not null)
                StartTargetLayout(area);
        }, DispatcherPriority.Input);
    }

    private void OnPointerReleased(object? sender, PointerReleasedEventArgs e) => EndInteraction(e.Pointer);

    private void Reconcile(EditorialResearchGraphSnapshot previous, EditorialResearchGraphSnapshot next, bool themeChanged)
    {
        var owner = area!;
        var nodes = owner.VertexList.Keys.ToDictionary(v => v.Id);
        var edges = owner.EdgesList.Keys.ToDictionary(e => e.ResearchId);
        var plan = ResearchDiagramSnapshotDiff.Reconcile(previous, next,
            nodes.ToDictionary(p => p.Key, p => p.Value.Node), themeChanged);
        var diff = plan.Membership;
        if (!plan.VisualChanged)
        {
            // Citation references and offer IDs are authoritative data even when
            // their visible representation is unchanged. Leave motion untouched.
            foreach (var item in next.Nodes)
            {
                var node = nodes[item.Id];
                node.Node = item;
                var control = owner.VertexList[node];
                AutomationProperties.SetName(control, node.Label);
                ToolTip.SetTip(control, node.Hint);
            }
            ApplySelection(false);
            return;
        }
        automaticFitInteractionRevision = viewportInteractionRevision;
        var fills = owner.VertexList.ToDictionary(p => p.Key.Id,
            p => (p.Value.Background as ISolidColorBrush)?.Color ?? Colors.Transparent);
        var layer = departures!;
        var retained = nodes.Where(p => !diff.RemoveNodes.Contains(p.Key))
            .ToDictionary(p => p.Key, p =>
            {
                var pos = owner.VertexList[p.Value].GetPosition();
                return new ResearchDiagramSnapshotDiff.Position(pos.X, pos.Y);
            });
        if (plan.TopologyChanged || plan.SizeChanged)
        {
            targetRequests.Cancel();
            targetPending = true;
            targetFailed = false;
            targetRetained = retained.Keys.ToHashSet();
            motionTargets = null;
            retry.IsVisible = false;
        }
        var seeds = ResearchDiagramSnapshotDiff.Seed(next, diff.AddNodes.Select(n => n.Id), retained);

        var addedEdgeIds = diff.AddEdges.Select(e => e.Id).ToHashSet();
        layer.RemoveWhere(d =>
            (d.Id is not null && diff.AddNodes.Any(n => n.Id == d.Id)) ||
            (d.EdgeId is not null && addedEdgeIds.Contains(d.EdgeId.Value)));
        static Size ControlSize(VertexControl c) =>
            new(Math.Max(32, Math.Max(c.Bounds.Width, c.DesiredSize.Width)),
                Math.Max(36, Math.Max(c.Bounds.Height, c.DesiredSize.Height)));
        static Point Center(VertexControl c)
        {
            var size = ControlSize(c);
            return c.GetPosition() + new Vector(size.Width / 2, 23);
        }
        foreach (var id in diff.RemoveEdges)
            if (!addedEdgeIds.Contains(id) && edges.TryGetValue(id, out var edge) &&
                owner.EdgesList[edge].IsVisible)
            {
                var control = owner.EdgesList[edge];
                var start = Center(owner.VertexList[edge.Source]);
                var end = Center(owner.VertexList[edge.Target]);
                var delta = end - start;
                var length = Math.Sqrt(delta.X * delta.X + delta.Y * delta.Y);
                if (length > 46)
                {
                    var inset = delta / length * 23;
                    start += inset;
                    end -= inset;
                }
                layer.Departures.Add(new ResearchDeparture(null, start, default, "",
                    Brushes.Transparent, control.Foreground ?? theme.Muted,
                    end, control.Opacity, id));
            }
        foreach (var id in diff.RemoveNodes)
            if (nodes.TryGetValue(id, out var node))
            {
                var control = owner.VertexList[node];
                layer.Departures.Add(new ResearchDeparture(id, control.GetPosition(), ControlSize(control), node.Node.Title,
                    control.Background ?? Brushes.Transparent, control.Foreground ?? theme.Text, null, control.Opacity,
                    starting: node.Node.StartingResearch, suggested: node.Node.Suggested,
                    selected: control.IsSelected, selectionStroke: control.BorderBrush, font: theme.Font));
            }
        // Remove stale controls synchronously: no outdated offer remains clickable.
        foreach (var id in diff.RemoveEdges)
            if (edges.TryGetValue(id, out var edge)) owner.RemoveEdge(edge, true);
        foreach (var id in diff.RemoveNodes)
            if (nodes.TryGetValue(id, out var node))
            {
                owner.SelectedVertices?.Remove(node);
                owner.RemoveVertex(node, true);
                nodes.Remove(id);
            }
        var factory = (ResearchGraphControlFactory)owner.ControlFactory;
        foreach (var item in next.Nodes)
        {
            if (nodes.TryGetValue(item.Id, out var existing))
            {
                var control = owner.VertexList[existing];
                var old = existing.Node;
                existing.Node = item;
                if (old.Title != item.Title || old.StartingResearch != item.StartingResearch || old.Suggested != item.Suggested)
                    factory.RefreshVertex(control);
                AutomationProperties.SetName(control, existing.Label);
                ToolTip.SetTip(control, existing.Hint);
                continue;
            }
            var vertex = new ResearchVertex(item);
            nodes.Add(item.Id, vertex);
            var added = factory.CreateVertexControl(vertex);
            owner.AddVertexAndData(vertex, added, true);
            var seed = seeds[item.Id];
            added.SetPosition(new Point(seed.X, seed.Y));
            added.Opacity = 0;
            ConfigureVertex(owner, vertex, added);
        }
        foreach (var item in diff.AddEdges)
        {
            if (!nodes.TryGetValue(item.From, out var from) || !nodes.TryGetValue(item.To, out var to)) continue;
            var edge = new ResearchEdge(from, to, item.Id);
            var control = factory.CreateEdgeControl(owner.VertexList[from], owner.VertexList[to], edge);
            owner.AddEdgeAndData(edge, control, true);
            control.IsHitTestVisible = false;
            control.Foreground = theme.Muted;
            control.Opacity = 0;
        }
        owner.SetVerticesDrag(true, true);
        owner.ShowAllEdgesLabels(false);
        owner.UpdateAllEdges();
        ApplySelection();
        var generation = ++revision;
        if (attached && interactingPointers.Count == 0)
            FitGraph(recentOnly: true, animate: true, automatic: true);
        _ = AnimateReconciliation(owner, next, generation, motionTargets, fills, layer);
        status.Text = next.Nodes.IsEmpty ? "No recent research or current suggestions." :
            targetFailed ? "Graph layout failed; current research remains available." : "";
        if (targetPending && attached) StartTargetLayout(owner);
    }

    private async void StartTargetLayout(ResearchArea owner)
    {
        if (!attached || interactingPointers.Count != 0 || !ReferenceEquals(area, owner) ||
            graph is null || !targetPending) return;
        var cancellation = targetRequests.Begin();
        var generation = revision;
        try
        {
            // Capture all control state on the UI thread. The worker sees only
            // immutable value records, never GraphX or Avalonia objects.
            var nodes = owner.VertexList.Select(pair =>
            {
                var control = pair.Value;
                control.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                var position = control.GetPosition();
                var size = control.DesiredSize;
                return new ResearchGraphLayout.Node(pair.Key.Id, position.X, position.Y,
                    Math.Max(46, size.Width), Math.Max(46, size.Height), targetRetained.Contains(pair.Key.Id));
            }).ToArray();
            var edges = graph.Edges.Select(e => new ResearchGraphLayout.Edge(e.From, e.To)).ToArray();
            var token = cancellation.Token;
            var result = await Task.Run(() => ResearchGraphLayout.Calculate(nodes, edges, token), token);
            if (!attached || interactingPointers.Count != 0 || !targetRequests.IsCurrent(cancellation) || generation != revision ||
                !ReferenceEquals(area, owner) || graph is null) return;
            if (result.Count != nodes.Length || nodes.Any(n => !result.TryGetValue(n.Id, out var p) ||
                    !double.IsFinite(p.X) || !double.IsFinite(p.Y)))
                throw new InvalidOperationException("Incomplete or non-finite research layout.");
            targetPending = false;
            targetFailed = false;
            retry.IsVisible = false;
            motionTargets = result.ToDictionary(p => p.Key, p => new Point(p.Value.X, p.Value.Y));
            var fills = owner.VertexList.ToDictionary(p => p.Key.Id,
                p => (p.Value.Background as ISolidColorBrush)?.Color ?? Colors.Transparent);
            ApplySelection();
            status.Text = graph.Nodes.IsEmpty ? "No recent research or current suggestions." : "";
            // Invalidate the prior animation and retarget from current live
            // positions and opacities, preserving any unfinished fades.
            var motionRevision = ++revision;
            if (automaticFitInteractionRevision == viewportInteractionRevision)
                FitGraph(recentOnly: true, animate: true, automatic: true, targets: motionTargets);
            _ = AnimateReconciliation(owner, graph, motionRevision, motionTargets, fills, departures!);
        }
        catch (OperationCanceledException) { }
        catch (Exception)
        {
            if (attached && targetRequests.IsCurrent(cancellation) && generation == revision && ReferenceEquals(area, owner))
            {
                targetPending = false;
                targetFailed = true;
                motionTargets = null;
                status.Text = "Graph layout failed; current research remains available.";
                retry.IsVisible = true;
            }
        }
        finally
        {
            targetRequests.Complete(cancellation);
        }
    }

    private async Task AnimateReconciliation(ResearchArea owner, EditorialResearchGraphSnapshot snapshot, int generation,
        Dictionary<EditorialResearchNodeId, Point>? targets, Dictionary<EditorialResearchNodeId, Color> fills, ResearchDepartureLayer layer)
    {
        try
        {
            var ordered = snapshot.Nodes.OrderBy(n => n.Id.Value).ToArray();
            var starts = owner.VertexList.ToDictionary(p => p.Key.Id, p => p.Value.GetPosition());
            var controls = owner.VertexList.ToDictionary(p => p.Key.Id, p => p.Value);
            var opacity = owner.VertexList.Values.Cast<Control>().Concat(owner.EdgesList.Values)
                .ToDictionary(c => c, c => c.Opacity);
            var ghostStarts = layer.Departures.ToDictionary(d => d, d => d.Alpha);
            var fillTargets = owner.VertexList.ToDictionary(p => p.Key.Id,
                p => (p.Value.Background as ISolidColorBrush)?.Color ?? Colors.Transparent);
            static Color Mix(Color a, Color b, double t)
            {
                static byte Channel(byte x, byte y, double t) => (byte)Math.Round(x + (y - x) * t);
                return Color.FromArgb(Channel(a.A, b.A, t), Channel(a.R, b.R, t),
                    Channel(a.G, b.G, t), Channel(a.B, b.B, t));
            }
            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (attached && generation == revision && ReferenceEquals(area, owner))
            {
                var t = Math.Min(1, watch.Elapsed.TotalMilliseconds / 700);
                for (var i = 0; i < ordered.Length; i++)
                {
                    var id = ordered[i].Id;
                    var vertex = controls[id];
                    var start = starts[id];
                    if (targets is not null && targets.TryGetValue(id, out var target))
                        vertex.SetPosition(new Point(start.X + (target.X - start.X) * t, start.Y + (target.Y - start.Y) * t));
                    if (fills.TryGetValue(id, out var fill))
                        vertex.Background = new SolidColorBrush(Mix(fill, fillTargets[id], t));
                }
                foreach (var (control, start) in opacity) control.Opacity = start + (1 - start) * t;
                foreach (var (ghost, start) in ghostStarts) ghost.Alpha = start * (1 - t);
                layer.InvalidateVisual();
                owner.UpdateAllEdges();
                if (t >= 1)
                {
                    motionTargets = null;
                    layer.Clear();
                    layer.InvalidateVisual();
                    return;
                }
                await Task.Delay(16);
            }
        }
        catch (Exception)
        {
            if (attached && generation == revision && ReferenceEquals(area, owner))
            {
                foreach (var control in owner.VertexList.Values) control.Opacity = 1;
                foreach (var control in owner.EdgesList.Values) control.Opacity = 1;
                layer.Clear();
                layer.InvalidateVisual();
                motionTargets = null;
                status.Text = "Graph motion failed; current research remains available.";
                try { ApplySelection(); }
                catch (Exception) { /* Keep the sanitized failure status if presentation recovery fails. */ }
            }
        }
    }

    private void UpdateAgeLegend()
    {
        ageLegend.Children.Clear();
        ageLegend.Children.Add(new TextBlock { Text = "Created editorial turns since citation:", Foreground = theme.Text,
            TextWrapping = TextWrapping.Wrap });
        ToolTip.SetTip(ageLegend, "Counts created editorial packets, including in-progress, failed and cancelled turns; excludes other actions.");
        foreach (var (age, caption) in new[] { (0, "0"), (1, "1–2"), (3, "3–5"), (6, "6+") })
        {
            var sample = new Ellipse { Width = 10, Height = 10, Stroke = theme.Text, StrokeThickness = 1,
                Fill = ResearchNodePresentation.CitationFill(theme, age), Margin = new Thickness(5, 2, 3, 0) };
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 3 };
            row.Children.Add(sample);
            row.Children.Add(new TextBlock { Text = caption, Foreground = theme.Text });
            ageLegend.Children.Add(row);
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
            // The vertex template supplies its own visible label. GraphX's
            // separate label control can cause reentrant template application.
            candidate.VertexLabelFactory = null;
            var departureLayer = new ResearchDepartureLayer
            {
                Width = 1400, Height = 1400, IsHitTestVisible = false, Focusable = false
            };
            candidate.Children.Insert(0, departureLayer);
            var vertices = snapshot.Nodes.Select(n => new ResearchVertex(n)).ToArray();
            candidate.ControlFactory = new ResearchGraphControlFactory(candidate);
            var byId = vertices.ToDictionary(n => n.Id);
            var data = new BidirectionalGraph<ResearchVertex, ResearchEdge>(true);
            data.AddVertexRange(vertices);
            foreach (var edge in snapshot.Edges)
                if (byId.TryGetValue(edge.From, out var from) && byId.TryGetValue(edge.To, out var to))
                    data.AddEdge(new ResearchEdge(from, to, edge.Id));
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
                ConfigureVertex(candidate, node, vertex);
            }
            area = candidate;
            departures = departureLayer;
            zoom.Content = candidate;
            status.Text = "";
            retry.IsVisible = false;
            ApplySelection();
            if (!initialFitAttempted)
            {
                initialFitAttempted = true;
                var fitRevision = revision;
                Dispatcher.UIThread.Post(() =>
                {
                    if (attached && !viewportTouched && fitRevision == revision && ReferenceEquals(area, candidate))
                        FitGraph();
                }, DispatcherPriority.Loaded);
            }
        }
        catch (Exception)
        {
            if (attached && version == revision)
            {
                zoom.Content = null;
                status.Text = "Graph layout failed; research articles could not be displayed.";
                retry.IsVisible = graph is not null && !graph.Nodes.IsEmpty;
            }
        }
        finally
        {
            busy = false;
            // Retry only when a newer snapshot arrived, never automatically retry failure.
            if (version != revision) StartPending();
        }
    }

    private void ApplySelection(bool applyFill = true)
    {
        if (area is null) return;
        area.Background = theme.Background;
        foreach (var (node, vertex) in area.VertexList)
        {
            vertex.IsSelected = node.Id == selected;
            if (applyFill)
                vertex.Background = node.Node.Cited
                    ? ResearchNodePresentation.CitationFill(theme, node.Node.CitationRecencyPackets)
                    : Brushes.Transparent;
            vertex.Foreground = theme.Text;
            vertex.BorderBrush = node.Id == selected ? theme.Accent : Brushes.Transparent;
            vertex.BorderThickness = new Thickness(2);
        }
        foreach (var (edge, control) in area.EdgesList)
        {
            control.Foreground = theme.Muted;
            control.IsVisible = ResearchNodePresentation.ShowConnection(edge.Source.Node, edge.Target.Node);
        }
    }

    private void CancelFitAnimation() => fitAnimationRevision++;

    private void FitGraph(bool recentOnly = false, bool animate = false, bool automatic = false,
        IReadOnlyDictionary<EditorialResearchNodeId, Point>? targets = null)
    {
        if (!attached || area is null) return;
        var vertices = area.VertexList
            .Where(pair => !recentOnly || ResearchNodePresentation.IncludeInRecentFit(pair.Key.Node))
            .Select(pair => (pair.Key.Id, Control: pair.Value)).ToArray();
        if (vertices.Length == 0)
        {
            if (!automatic)
                fitStatus.Text = recentOnly ? "No latest-turn citations or current Oracle offers to fit." : "";
            return;
        }
        CancelFitAnimation();
        fitStatus.Text = "";
        const double margin = 80;
        Point Position((EditorialResearchNodeId Id, VertexControl Control) vertex) =>
            targets is not null && targets.TryGetValue(vertex.Id, out var target) ? target : vertex.Control.GetPosition();
        var left = vertices.Min(v => Position(v).X) - margin;
        var top = vertices.Min(v => Position(v).Y) - margin;
        var right = vertices.Max(v => Position(v).X + Math.Max(v.Control.Bounds.Width, v.Control.DesiredSize.Width)) + margin;
        var bottom = vertices.Max(v => Position(v).Y + Math.Max(v.Control.Bounds.Height, v.Control.DesiredSize.Height)) + margin;
        if (double.IsFinite(left) && double.IsFinite(top) && double.IsFinite(right) && double.IsFinite(bottom) &&
            right > left && bottom > top)
        {
            var startZoom = zoom.Zoom;
            var startX = zoom.TranslateX;
            var startY = zoom.TranslateY;
            zoom.ZoomToContent(new Rect(left, top, right - left, bottom - top));
            if (!animate) return;
            var targetZoom = zoom.Zoom;
            var targetX = zoom.TranslateX;
            var targetY = zoom.TranslateY;
            if (!double.IsFinite(startZoom) || startZoom <= 0 || !double.IsFinite(targetZoom) ||
                targetZoom <= 0 || !double.IsFinite(startX) || !double.IsFinite(startY) ||
                !double.IsFinite(targetX) || !double.IsFinite(targetY)) return;
            SetViewport(startZoom, startX, startY);
            _ = AnimateFit(fitAnimationRevision, startZoom, startX, startY, targetZoom, targetX, targetY,
                automatic ? 700 : 350);
        }
    }

    private void SetViewport(double scale, double x, double y)
    {
        // GraphX adjusts translation when zoom changes, so set translation last.
        zoom.SetCurrentValue(ZoomControl.ZoomProperty, scale);
        zoom.SetCurrentValue(ZoomControl.TranslateXProperty, x);
        zoom.SetCurrentValue(ZoomControl.TranslateYProperty, y);
    }

    private async Task AnimateFit(int generation, double startZoom, double startX, double startY,
        double targetZoom, double targetX, double targetY, double durationMilliseconds)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (attached && generation == fitAnimationRevision)
        {
            var t = Math.Min(1, watch.Elapsed.TotalMilliseconds / durationMilliseconds);
            var eased = t * t * (3 - 2 * t);
            SetViewport(startZoom + (targetZoom - startZoom) * eased,
                startX + (targetX - startX) * eased, startY + (targetY - startY) * eased);
            if (t >= 1) return;
            await Task.Delay(16);
        }
    }
}
