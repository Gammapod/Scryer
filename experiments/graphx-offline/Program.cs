using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.Threading;
using QuikGraph;
using Westermo.GraphX.Common.Enums;
using Westermo.GraphX.Common.Models;
using Westermo.GraphX.Controls.Avalonia.Themes.Fluent;
using Westermo.GraphX.Controls.Controls;
using Westermo.GraphX.Controls.Controls.ZoomControl;
using Westermo.GraphX.Controls.Models;
using Westermo.GraphX.Logic.Models;

namespace GraphPrototype;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args) =>
        AppBuilder.Configure<App>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);
}

public class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        Styles.Add(new GraphXFluentTheme());
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = new MainWindow();
        base.OnFrameworkInitializationCompleted();
    }
}

public sealed class Node(int id, string label) : VertexBase
{
    public int Id { get; } = id;
    public override string ToString() => label;
}

public sealed class Link(Node source, Node target) : EdgeBase<Node>(source, target);
public sealed class Area : GraphArea<Node, Link, BidirectionalGraph<Node, Link>>;
public sealed class Core : GXLogicCore<Node, Link, BidirectionalGraph<Node, Link>>;
public sealed class SyntheticControlFactory(Area area, ControlTheme vertexTheme, ControlTheme edgeTheme) : GraphControlFactory(area)
{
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

public sealed class MainWindow : Window
{
    private readonly Area area = new();
    private readonly ZoomControl zoom = new() { AllowZoomingWithoutCtrl = true };
    private readonly TextBlock status = new() { Text = "Loading synthetic graph…" };

    public MainWindow()
    {
        Title = "GraphX offline synthetic prototype";
        Width = 1100;
        Height = 750;
        var fit = new Button { Content = "Fit graph" };
        fit.Click += (_, _) => FitGraph();
        var layout = new Button { Content = "Force relayout (FR)" };
        layout.Click += async (_, _) =>
        {
            try { await area.RelayoutGraph(true); Dispatcher.UIThread.Post(FitGraph, DispatcherPriority.Loaded); }
            catch (Exception ex) { status.Text = "Relayout failed: " + ex.Message; }
        };
        var toolbar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Margin = new Thickness(8) };
        toolbar.Children.Add(fit);
        toolbar.Children.Add(layout);
        toolbar.Children.Add(status);
        area.Background = new SolidColorBrush(Color.Parse("#20242b"));
        zoom.Content = area;
        var panel = new DockPanel();
        DockPanel.SetDock(toolbar, Dock.Top);
        panel.Children.Add(toolbar);
        panel.Children.Add(zoom);
        Content = panel;
        Opened += async (_, _) => await InitializeGraph();
    }

    private async Task InitializeGraph()
    {
        try
        {
            // Duplicate display labels deliberately have distinct object identity.
            var nodes = Enumerable.Range(0, 30).Select(i => new Node(i, i is 3 or 17 ? "Duplicate" : $"Node {i:00}")).ToArray();
            var graph = new BidirectionalGraph<Node, Link>(true);
            graph.AddVertexRange(nodes);
            for (var i = 0; i < nodes.Length; i++)
            {
                graph.AddEdge(new Link(nodes[i], nodes[(i + 1) % nodes.Length]));
                if (i % 3 == 0) graph.AddEdge(new Link(nodes[i], nodes[(i + 7) % nodes.Length]));
            }
            graph.AddEdge(new Link(nodes[0], nodes[1]));
            graph.AddEdge(new Link(nodes[0], nodes[1]));
            graph.AddEdge(new Link(nodes[4], nodes[4]));
            area.LogicCore = new Core
            {
                DefaultLayoutAlgorithm = LayoutAlgorithmTypeEnum.FR,
                DefaultOverlapRemovalAlgorithm = OverlapRemovalAlgorithmTypeEnum.FSA,
                DefaultEdgeRoutingAlgorithm = EdgeRoutingAlgorithmTypeEnum.None,
                EnableParallelEdges = true,
                ParallelEdgeDistance = 18,
                EdgeCurvingEnabled = false
            };
            area.SelectionMode = SelectionMode.Single;
            area.SelectedVertices = new HashSet<Node>();
            area.ControlFactory = new SyntheticControlFactory(area,
                (ControlTheme)Application.Current!.Resources["SyntheticVertexTheme"]!,
                (ControlTheme)Application.Current.Resources["SyntheticEdgeTheme"]!);
            await area.GenerateGraph(graph);
            area.SetVerticesDrag(true, true);
            // Edge templates create attached labels above the graph by default.
            // They display Link.ToString() and can intercept pointer hits.
            area.ShowAllEdgesLabels(false);
            foreach (var edge in area.EdgesList.Values)
            {
                edge.IsHitTestVisible = false;
                edge.Foreground = Brushes.LightSteelBlue;
                edge.StrokeThickness = 1.5;
            }
            foreach (var (node, vertex) in area.VertexList)
            {
                vertex.AddHandler(InputElement.PointerPressedEvent, (_, e) =>
                {
                    status.Text = $"Selected: {node} (identity {node.Id:00}) · drag to move · wheel zoom · Shift-drag pan";
                    // Do not let an unhandled vertex press start the zoom control's pan.
                    e.Handled = true;
                }, RoutingStrategies.Bubble, handledEventsToo: true);
            }
            Dispatcher.UIThread.Post(FitGraph, DispatcherPriority.Loaded);
            status.Text = $"30 nodes, {graph.EdgeCount} edges · click/drag nodes · wheel zoom · Shift-drag pan";
        }
        catch (Exception ex) { status.Text = "Graph initialization failed: " + ex; }
    }

    private void FitGraph()
    {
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
