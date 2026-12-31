using System.ComponentModel;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace GraphNodify;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        AvaloniaXamlLoader.Load(this);
        DataContext = new Fixture();
    }
}

public sealed class Node : INotifyPropertyChanged
{
    private Point _location;
    public string Label { get; }
    public Point Location
    {
        get => _location;
        set { _location = value; Changed(); Changed(nameof(Anchor)); }
    }
    public Point Anchor => new(Location.X + 55, Location.Y + 20);
    public Node(string label, Point location) { Label = label; _location = location; }
    public event PropertyChangedEventHandler? PropertyChanged;
    private void Changed([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new(name));
}

public sealed record Edge(Node Source, Node Target, string Kind);

public sealed class Fixture
{
    public Node[] Nodes { get; }
    public Edge[] Edges { get; }
    public string EdgeDescription => "Edges: " + string.Join("  •  ", Edges.Select(e => $"{e.Source.Label} → {e.Target.Label} ({e.Kind})"));
    public Fixture()
    {
        Nodes = Enumerable.Range(0, 14).Select(i =>
        {
            double angle = i * 2 * Math.PI / 14;
            return new Node(i < 2 ? $"Duplicate [{i + 1}]" : $"Node {i + 1}", new Point(390 + 310 * Math.Cos(angle), 250 + 190 * Math.Sin(angle)));
        }).ToArray();
        Edges = Enumerable.Range(0, 14).Select(i => new Edge(Nodes[i], Nodes[(i + 1) % 14], "ring"))
            .Concat(new[] { new Edge(Nodes[0], Nodes[1], "parallel"), new Edge(Nodes[2], Nodes[2], "self") }).ToArray();
    }
}
