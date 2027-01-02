using System.Globalization;

namespace Scryer.Desktop.View;

// A display-only buffer. The snapshot remains authoritative; it is never delayed.
public sealed class TerminalReveal
{
    private string target = "";
    private int visible;
    private bool initialized;
    private int pendingTicks;

    public string Text => target[..visible];
    public bool Pending => visible < target.Length;
    // Speed up a backlog without revealing multiple text elements in one frame.
    public TimeSpan Interval => TimeSpan.FromMilliseconds(
        Math.Clamp(1200.0 / Math.Max(1, target.Length - visible), 8, 30));

    public static int NextPendingIndex(IReadOnlyList<TerminalReveal> ordered)
    {
        for (var i = 0; i < ordered.Count; i++)
            if (ordered[i].Pending) return i;
        return -1;
    }

    public void Complete() => visible = target.Length;

    public void Update(string text, bool immediate)
    {
        if (!Pending) pendingTicks = 0;
        // A correction is a replacement, not another fragment to append.
        if (immediate || !text.StartsWith(target, StringComparison.Ordinal))
            visible = text.Length;
        target = text;
        visible = Math.Min(visible, target.Length);
        initialized = true;
    }

    // Accepted text may continue typing only if it confirms the entire prior
    // draft. A correction must replace it immediately, including unseen draft.
    public void Accept(string text, bool immediate)
    {
        if (immediate || (initialized && !text.StartsWith(target, StringComparison.Ordinal)))
            Update(text, true);
        else
            Update(text, false);
    }

    public void Advance()
    {
        if (!Pending) return;
        // Even unusually large host-provided responses cannot hold the queue
        // indefinitely. Ordinary bounded editorial responses finish before this.
        if (++pendingTicks >= 1200)
        {
            visible = target.Length;
            return;
        }
        visible += StringInfo.GetNextTextElementLength(target, visible);
    }
}
