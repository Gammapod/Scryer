using System.Globalization;

namespace Scryer.Desktop.View;

// A display-only buffer. The snapshot remains authoritative; it is never delayed.
public sealed class TerminalReveal
{
    private string target = "";
    private int visible;

    public string Text => target[..visible];
    public bool Pending => visible < target.Length;

    public void Update(string text, bool immediate)
    {
        // A correction is a replacement, not another fragment to append.
        if (immediate || !text.StartsWith(target, StringComparison.Ordinal))
            visible = text.Length;
        target = text;
        visible = Math.Min(visible, target.Length);
    }

    public void Advance()
    {
        if (!Pending) return;
        // Catch up on bursts rather than leaving a long artificial typing queue.
        var budget = Math.Max(1, (target.Length - visible + 39) / 40);
        while (budget-- > 0 && visible < target.Length)
            visible += StringInfo.GetNextTextElementLength(target, visible);
    }
}
