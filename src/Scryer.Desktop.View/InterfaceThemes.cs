using Avalonia.Media;

namespace Scryer.Desktop.View;

// Experimental semantic roles; these palettes are not approved art direction.
public sealed record InterfaceTheme(
    string Name, IBrush Background, IBrush Terminal, IBrush State, IBrush Document,
    IBrush Text, IBrush Muted, IBrush Accent, IBrush Button, IBrush Error,
    IBrush Provisional, FontFamily Font);

public static class InterfaceThemes
{
    private static IBrush B(string color) => Brush.Parse(color);

    public static readonly InterfaceTheme[] Player =
    [
        new("Phosphor", B("#101916"), B("#15221c"), B("#19261e"), B("#1b2c22"),
            B("#c8e1cd"), B("#9bb6a3"), B("#86dca1"), B("#294536"),
            B("#ff9991"), B("#f4d78e"), new FontFamily("Consolas, monospace")),
        new("Amber", B("#21180e"), B("#2b2012"), B("#342819"), B("#392b1a"),
            B("#f0dec0"), B("#c9b38c"), B("#ffc976"), B("#60472a"),
            B("#ff9e91"), B("#ffe6a5"), new FontFamily("Consolas, monospace"))
    ];

    // Debug styling remains separate from every player palette.
    public static readonly IBrush DebugBackground = B("#332040");
    public static readonly IBrush DebugSurface = B("#51325f");
    public static readonly IBrush DebugText = B("#f5e5ff");
    public static readonly IBrush DebugAccent = B("#e4b0ff");
}
