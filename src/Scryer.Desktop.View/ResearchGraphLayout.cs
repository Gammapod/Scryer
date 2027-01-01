using Scryer;

namespace Scryer.Desktop.View;

/// <summary>
/// Model-only, deterministic force-directed target layout. This is not GraphX
/// FR/FSA and does not promise overlap-free or optimal placement.
/// Coordinates are node top-left positions in diagram units.
/// </summary>
public static class ResearchGraphLayout
{
    public readonly record struct Node(EditorialResearchNodeId Id, double X, double Y,
        double Width, double Height, bool Retained);
    public readonly record struct Edge(EditorialResearchNodeId From, EditorialResearchNodeId To);
    public readonly record struct Position(double X, double Y);

    public static Dictionary<EditorialResearchNodeId, Position> Calculate(
        IEnumerable<Node> inputNodes, IEnumerable<Edge> inputEdges, CancellationToken cancellationToken = default)
    {
        var nodes = inputNodes.OrderBy(n => n.Id.Value).ToArray();
        var indices = nodes.Select((n, i) => (n.Id, Index: i)).ToDictionary(x => x.Id, x => x.Index);
        foreach (var n in nodes)
            if (!double.IsFinite(n.X) || !double.IsFinite(n.Y) || Math.Abs(n.X) > 1e9 || Math.Abs(n.Y) > 1e9 ||
                !double.IsFinite(n.Width) || !double.IsFinite(n.Height) ||
                n.Width <= 0 || n.Height <= 0 || n.Width > 1e6 || n.Height > 1e6)
                throw new ArgumentException("Layout nodes must have finite bounded positions and positive finite sizes.");
        // Multiple and reversed edges exert one spring; self-loops exert none.
        var edges = inputEdges.Where(e => indices.ContainsKey(e.From) && indices.ContainsKey(e.To))
            .Select(e => (A: Math.Min(indices[e.From], indices[e.To]), B: Math.Max(indices[e.From], indices[e.To])))
            .Where(e => e.A != e.B).Distinct().OrderBy(e => e.A).ThenBy(e => e.B).ToArray();
        var x = nodes.Select(n => n.X + n.Width / 2).ToArray();
        var y = nodes.Select(n => n.Y + n.Height / 2).ToArray();
        var dx = new double[nodes.Length];
        var dy = new double[nodes.Length];
        for (var iteration = 0; iteration < 120; iteration++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Array.Clear(dx);
            Array.Clear(dy);
            for (var i = 0; i < nodes.Length; i++)
            {
                if ((i & 31) == 0) cancellationToken.ThrowIfCancellationRequested();
                for (var j = i + 1; j < nodes.Length; j++)
                {
                    var vx = x[j] - x[i];
                    var vy = y[j] - y[i];
                    if (Math.Abs(vx) + Math.Abs(vy) < 0.001)
                    {
                        var angle = (i * 31.0 + j * 17.0) * 2.399963229728653;
                        vx = Math.Cos(angle); vy = Math.Sin(angle);
                    }
                    var distance = Math.Max(1, Math.Sqrt(vx * vx + vy * vy));
                    var overlapX = (nodes[i].Width + nodes[j].Width) / 2 + 24 - Math.Abs(vx);
                    var overlapY = (nodes[i].Height + nodes[j].Height) / 2 + 24 - Math.Abs(vy);
                    var force = Math.Min(30, 9000 / (distance * distance));
                    if (overlapX > 0 && overlapY > 0)
                        force += Math.Min(30, Math.Min(overlapX, overlapY) * 0.5);
                    var fx = force * vx / distance; var fy = force * vy / distance;
                    dx[i] -= fx; dy[i] -= fy; dx[j] += fx; dy[j] += fy;
                }
            }
            foreach (var (a, b) in edges)
            {
                var vx = x[b] - x[a]; var vy = y[b] - y[a];
                var distance = Math.Max(1, Math.Sqrt(vx * vx + vy * vy));
                var desired = 80 + (Math.Max(nodes[a].Width, nodes[a].Height) +
                    Math.Max(nodes[b].Width, nodes[b].Height)) / 2;
                var force = Math.Clamp((distance - desired) * 0.025, -8, 8);
                var fx = force * vx / distance; var fy = force * vy / distance;
                dx[a] += fx; dy[a] += fy; dx[b] -= fx; dy[b] -= fy;
            }
            var step = 1.0 - 0.85 * iteration / 120;
            for (var i = 0; i < nodes.Length; i++)
            {
                x[i] += Math.Clamp(dx[i], -25, 25) * step;
                y[i] += Math.Clamp(dy[i], -25, 25) * step;
            }
        }
        cancellationToken.ThrowIfCancellationRequested();
        var anchors = Enumerable.Range(0, nodes.Length).Where(i => nodes[i].Retained).ToArray();
        if (anchors.Length == 0) anchors = Enumerable.Range(0, nodes.Length).ToArray();
        var offsetX = anchors.Length == 0 ? 0 : anchors.Average(i => nodes[i].X + nodes[i].Width / 2 - x[i]);
        var offsetY = anchors.Length == 0 ? 0 : anchors.Average(i => nodes[i].Y + nodes[i].Height / 2 - y[i]);
        var result = new Dictionary<EditorialResearchNodeId, Position>();
        for (var i = 0; i < nodes.Length; i++)
        {
            var deltaX = x[i] + offsetX - nodes[i].Width / 2 - nodes[i].X;
            var deltaY = y[i] + offsetY - nodes[i].Height / 2 - nodes[i].Y;
            // Limit total travel per update, even for pathological inputs.
            var distance = Math.Sqrt(deltaX * deltaX + deltaY * deltaY);
            var scale = distance > 600 ? 600 / distance : 1;
            result.Add(nodes[i].Id, new Position(nodes[i].X + deltaX * scale, nodes[i].Y + deltaY * scale));
        }
        return result;
    }
}
