using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Scryer;
using Scryer.Desktop.View;
using Westermo.GraphX.Controls.Controls;
using Westermo.GraphX.Controls.Controls.VertexConnectionPoints;

// Harness-only instrumentation. Selection invokes the view's private method:
// this does not simulate or establish pointer, keyboard, accessibility or drag.
internal static class NativeProbe
{
    private static readonly List<string> passed = [];
    private static void Check(bool condition, string name)
    {
        if (!condition) throw new InvalidOperationException(name);
        passed.Add(name);
    }

    private static async Task Wait(Func<bool> condition, string name)
    {
        var watch = Stopwatch.StartNew();
        while (!condition())
        {
            if (watch.Elapsed > TimeSpan.FromSeconds(8)) throw new TimeoutException(name);
            await Task.Delay(50);
        }
    }

    private static VertexControl[] Vertices(ResearchView view) =>
        view.GetVisualDescendants().OfType<VertexControl>().ToArray();
    private static EditorialResearchNodeId Id(VertexControl vertex) =>
        (EditorialResearchNodeId)(vertex.Vertex?.GetType().GetProperty("Id")?.GetValue(vertex.Vertex)
            ?? throw new InvalidOperationException("Missing vertex identity instrumentation"));
    private static void Select(ResearchView view, EditorialResearchNodeId id) =>
        (typeof(ResearchView).GetMethod("SelectNode", BindingFlags.NonPublic | BindingFlags.Instance)
            ?? throw new InvalidOperationException("Selection instrumentation unavailable")).Invoke(view, [id]);
    private static EditorialResearchNodeId? Selected(ResearchView view) =>
        ((ResearchViewState)(typeof(ResearchView).GetField("state", BindingFlags.NonPublic | BindingFlags.Instance)
            ?.GetValue(view) ?? throw new InvalidOperationException("State instrumentation unavailable"))).SelectedId;
    private static Button Link(ResearchView view, string inquiry) =>
        view.GetVisualDescendants().OfType<Button>().Single(b =>
            AutomationProperties.GetName(b) == "Ask: " + inquiry);
    private static void Activate(Button button)
    {
        if (!button.IsEnabled) throw new InvalidOperationException("Expected enabled action");
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }
    private static bool EdgeEndsNearSymbols(ResearchView view, SessionWindow window)
    {
        var edge = view.GetVisualDescendants().OfType<EdgeControl>().Single();
        var model = edge.Edge ?? throw new InvalidOperationException("Edge model unavailable");
        var source = model.GetType().GetProperty("Source")?.GetValue(model);
        var target = model.GetType().GetProperty("Target")?.GetValue(model);
        var path = edge.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>()
            .Single(p => p.Name == "PART_edgePath");
        var geometry = path.Data;
        if (geometry is null || geometry.ContourLength <= 0 ||
            !geometry.TryGetPointAtDistance(0, out var from) ||
            !geometry.TryGetPointAtDistance(geometry.ContourLength, out var to)) return false;
        bool Near(object? node, Point point)
        {
            var vertex = Vertices(view).Single(v => ReferenceEquals(v.Vertex, node));
            var symbol = vertex.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Shape>()
                .Single(s => s.Name == "ResearchSymbol");
            var center = symbol.TranslatePoint(new Point(symbol.Bounds.Width / 2, symbol.Bounds.Height / 2), window);
            var corner = symbol.TranslatePoint(new Point(0, 0), window);
            var end = path.TranslatePoint(point, window);
            if (center is null || corner is null || end is null) return false;
            var radius = Math.Sqrt(Math.Pow(center.Value.X - corner.Value.X, 2) +
                                   Math.Pow(center.Value.Y - corner.Value.Y, 2));
            var distance = Math.Sqrt(Math.Pow(center.Value.X - end.Value.X, 2) +
                                     Math.Pow(center.Value.Y - end.Value.Y, 2));
            return double.IsFinite(distance) && distance <= radius + 24;
        }
        return Near(source, from) && Near(target, to);
    }

    public static async Task Run(SessionWindow window, SyntheticSession session, string resultPath)
    {
        string? error = null;
        try
        {
            await Wait(() => window.AppliedRevision == 0, "initial revision");
            var view = window.GetVisualDescendants().OfType<ResearchView>().Single();
            var open = window.GetVisualDescendants().OfType<Button>().Single(b =>
                b.Content is string text && text == "Recent research");
            Activate(open);
            await Wait(() => Vertices(view).Length == 2, "two initial graph vertices");
            var initial = Vertices(view);
            Check(initial.Length == 2 && initial.Select(Id).ToHashSet().SetEquals([SyntheticSession.A, SyntheticSession.B]),
                "two distinct initial vertices, including duplicate titles");
            var retained = initial.Single(v => Id(v) == SyntheticSession.A);
            Select(view, SyntheticSession.B);
            var offer = Link(view, "Tell me about Synthetic offer");
            Activate(offer);
            await Wait(() => session.LastOffer == SyntheticSession.Offer, "offer action dispatch");
            Check(session.LastOffer == SyntheticSession.Offer, "selected offer identity dispatched");
            Select(view, SyntheticSession.A);
            Activate(Link(view, "Tell me more about Same synthetic title: First section"));
            await Wait(() => session.LastQuestion is not null, "citation action dispatch");
            Check(session.LastQuestion == "Tell me more about Same synthetic title: First section",
                "citation inquiry dispatched");
            session.Next();
            await Wait(() => window.AppliedRevision == 1 && Vertices(view).Length == 2, "refresh revision");
            Check(Selected(view) == SyntheticSession.A, "retained selection after refresh");
            Check(ReferenceEquals(retained, Vertices(view).Single(v => Id(v) == SyntheticSession.A)), "retained vertex control");
            Check(Link(view, "Tell me more about Same synthetic title: Revised section") is not null,
                "selected citation refreshed");
            Select(view, SyntheticSession.B);
            Check(!view.GetVisualDescendants().OfType<Button>().Any(b =>
                AutomationProperties.GetName(b) == "Ask: Tell me about Synthetic offer"), "retained node offer expired in view");
            session.Next();
            await Wait(() => window.AppliedRevision == 2 && Vertices(view).Length == 1, "departure revision");
            Check(Id(Vertices(view).Single()) == SyntheticSession.A && Selected(view) is null,
                "departure expires selection and retains A");
            session.Next();
            await Wait(() => window.AppliedRevision == 3 && Vertices(view).Length == 2, "reentry revision");
            Check(Vertices(view).Select(Id).ToHashSet().SetEquals([SyntheticSession.A, SyntheticSession.B]),
                "reentry preserves identity");
            foreach (var vertex in Vertices(view))
            {
                var template = vertex.Template ?? throw new InvalidOperationException("Vertex template unavailable");
                vertex.Template = null;
                vertex.ApplyTemplate();
                vertex.Template = template;
                vertex.ApplyTemplate();
            }
            await Wait(() => Vertices(view).All(v =>
                v.GetVisualDescendants().OfType<StaticVertexConnectionPoint>().Any()), "retemplated connection points");
            foreach (var vertex in Vertices(view))
            {
                var cp = vertex.GetVisualDescendants().OfType<StaticVertexConnectionPoint>().Single();
                Check(ReferenceEquals(vertex.GetConnectionPointById(cp.Id, false), cp),
                    "retemplated connection point resolves to live visual " + Id(vertex));
            }
            await Wait(() => view.GetVisualDescendants().OfType<EdgeControl>().Any(e =>
                e.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>()
                    .Any(p => p.Name == "PART_edgePath" && p.Data is { ContourLength: > 0 })),
                "nonempty edge geometry after retemplate");
            Check(true, "nonempty edge geometry after retemplate");
            await Wait(() => EdgeEndsNearSymbols(view, window), "edge endpoints near live symbols after retemplate");
            Check(true, "edge endpoints within symbol radius plus 24 DIP after retemplate");
        }
        catch (Exception ex) { error = ex.ToString(); }
        // CreateNew prevents overwriting any pre-existing file, even on a failed run.
        using var stream = new FileStream(resultPath, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
        await JsonSerializer.SerializeAsync(stream, new { status = error is null ? "PASS" : "FAIL", passed, error });
    }
}
