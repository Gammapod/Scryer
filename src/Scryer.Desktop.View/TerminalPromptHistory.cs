namespace Scryer.Desktop.View;

// Session-local prompt history, independent of model-facing context.
public sealed class TerminalPromptHistory
{
    private readonly List<string> entries = [];
    private int position;
    private string draft = "";

    public void Add(string prompt)
    {
        if (!string.IsNullOrWhiteSpace(prompt)) entries.Add(prompt);
        position = entries.Count;
        draft = "";
    }

    public string Previous(string current)
    {
        if (position == entries.Count) draft = current;
        if (position > 0) position--;
        return position < entries.Count ? entries[position] : draft;
    }

    public string Next()
    {
        if (position < entries.Count) position++;
        return position < entries.Count ? entries[position] : draft;
    }
}
