namespace Scryer;

// Session-only and explicitly enabled per ChatGPT model. The writer may include
// the session log: provisional text is unvalidated and is never session evidence.
public sealed class ProvisionalDisplay(TextWriter output, Func<string, bool>? enabled = null)
{
    private readonly HashSet<string> models = new(StringComparer.Ordinal);
    private bool emitted;
    private bool inLine;
    private string? creativeLabel;
    private string pending = "";
    private bool suppressCreative;
    private bool decidingLabel;
    private bool skipLeading;
    // A session may observe rendered fragments; they remain unvalidated.
    internal Action<string>? Observer { get; set; }
    public bool IsEnabled(string model) => enabled?.Invoke(model) ?? models.Contains(model);
    public void SetEnabled(string model, bool enabled)
    {
        if (enabled) models.Add(model);
        else models.Remove(model);
    }
    public void BeginCreative(string? label)
    {
        creativeLabel = label;
        pending = "";
        decidingLabel = label is not null;
        skipLeading = false;
        // The decoder escapes these characters; buffering is safer than comparing
        // a rendered prefix with the original label.
        suppressCreative = label is not null && label.Any(c =>
            c == '\\' || char.IsSurrogate(c) || char.IsControl(c) || char.GetUnicodeCategory(c) is
                System.Globalization.UnicodeCategory.Format or System.Globalization.UnicodeCategory.LineSeparator
                or System.Globalization.UnicodeCategory.ParagraphSeparator);
    }
    public void Write(string model, string safeText)
    {
        if (!IsEnabled(model) || safeText.Length == 0 || suppressCreative) return;
        if (decidingLabel)
        {
            pending += safeText;
            var candidate = pending.TrimStart();
            if (candidate.Length < creativeLabel!.Length &&
                creativeLabel.StartsWith(candidate, StringComparison.OrdinalIgnoreCase))
                return;
            if (candidate.StartsWith(creativeLabel, StringComparison.OrdinalIgnoreCase))
            {
                candidate = candidate[creativeLabel.Length..].TrimStart();
                if (candidate.Length == 0) { pending = ""; decidingLabel = false; skipLeading = true; return; }
            }
            pending = "";
            decidingLabel = false;
            safeText = creativeLabel + " " + candidate;
        }
        else if (skipLeading)
        {
            safeText = safeText.TrimStart();
            if (safeText.Length == 0) return;
            safeText = creativeLabel + " " + safeText;
            skipLeading = false;
        }
        if (!emitted) output.WriteLine();
        emitted = true;
        inLine = true;
        output.Write(safeText);
        output.Flush();
        Observer?.Invoke(safeText);
    }
    public void EndLine()
    {
        if (!inLine) return;
        output.WriteLine();
        inLine = false;
    }
    public bool Finish()
    {
        EndLine();
        var hadText = emitted;
        emitted = false;
        creativeLabel = null;
        pending = "";
        decidingLabel = skipLeading = suppressCreative = false;
        return hadText;
    }
}
