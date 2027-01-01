namespace Scryer.Desktop.View;

// Dimensions are in Avalonia layout units; font measurements come from the view.
public static class PanelMinimums
{
    public static double ScryerWidth(double widestCharacter, double leftPadding, double rightPadding,
        double responseIndent, double scrollbarWidth) =>
        80 * widestCharacter + leftPadding + rightPadding + responseIndent + scrollbarWidth;

    public static double StateHeight(double lineHeight, double headingHeight) =>
        18 + headingHeight + 6 + 5 * lineHeight + 4 * 4;

    public static double InputHeight(double headingHeight, double busyHeight) =>
        18 + headingHeight + 34 + busyHeight + 4 + 2 * 8;
}
