using Avalonia.Media;
using Scryer;

namespace Scryer.Desktop.View;

public static class ResearchNodePresentation
{
    public static string SearchInquiry(string title) => $"Tell me about {title}";

    // Suggestions remain connected in the model and layout, but not on the diagram.
    public static bool ShowConnection(EditorialResearchGraphNode from, EditorialResearchGraphNode to) =>
        !from.Suggested && !to.Suggested;

    public static bool IncludeInRecentFit(EditorialResearchGraphNode node) =>
        node.Suggested || (node.Cited && node.CitationRecencyPackets == 0);

    // Only the fill fades; the outline and text stay visible.
    public static double RecencyStrength(int? packets) => packets switch
    {
        null => 0.10,
        < 0 => 0.10,
        0 => 1,
        <= 2 => 0.65,
        <= 5 => 0.35,
        _ => 0.10
    };

    public static IBrush CitationFill(InterfaceTheme theme, int? packets)
    {
        if (theme.Text is not ISolidColorBrush text || theme.Background is not ISolidColorBrush background)
            return theme.Text;
        var amount = RecencyStrength(packets);
        byte Light(byte channel) => (byte)Math.Round(channel * 0.4 + 255 * 0.6);
        byte Mix(byte a, byte b) => (byte)Math.Round(a * amount + b * (1 - amount));
        return new SolidColorBrush(Color.FromRgb(Mix(Light(text.Color.R), background.Color.R),
            Mix(Light(text.Color.G), background.Color.G), Mix(Light(text.Color.B), background.Color.B)));
    }

    public static string RecencyLabel(int? packets) => packets switch
    {
        null => "Citation age unavailable",
        0 => "Cited in the latest editorial turn",
        1 => "Last cited 1 editorial turn ago",
        > 1 => $"Last cited {packets} editorial turns ago",
        _ => "Citation age unavailable"
    };
}
