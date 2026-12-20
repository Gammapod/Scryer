namespace Scryer;

// Budgets are shared fairly between items and then between their fields.
internal static class ScryContext
{
    private const string Marker = "[truncated]";
    private const int AliasLimit = 16;

    private static int[] Shares(int[] sizes, int budget)
    {
        var result = new int[sizes.Length];
        var pending = Enumerable.Range(0, sizes.Length).ToList();
        while (pending.Count > 0)
        {
            var share = budget / pending.Count;
            var done = pending.Where(i => sizes[i] <= share).ToArray();
            if (done.Length == 0)
            {
                while (pending.Count > 0) { var i = pending[0]; var n = budget / pending.Count; result[i] = n; budget -= n; pending.RemoveAt(0); }
                break;
            }
            foreach (var i in done) { result[i] = sizes[i]; budget -= sizes[i]; pending.Remove(i); }
        }
        return result;
    }
    private static string Cut(string value, int limit)
    {
        if (value.Length <= limit) return value;
        if (limit < Marker.Length) throw new ScryException("Scry context cannot fit truncation indicators.");
        var length = limit - Marker.Length;
        if (length > 0 && length < value.Length && char.IsHighSurrogate(value[length - 1]) && char.IsLowSurrogate(value[length])) length--;
        return value[..length] + Marker;
    }
    private static string[]? Aliases(string[]? aliases)
    {
        if (aliases is null) return null;
        var retained = aliases.Take(aliases.Length > AliasLimit ? AliasLimit - 1 : AliasLimit)
            .Select(a => Cut(a, TwoCall.ContextLimit));
        return aliases.Length > AliasLimit ? retained.Append(Marker).ToArray() : retained.ToArray();
    }
    public static bool Changed(IReadOnlyList<CompositionEvidence> original, IReadOnlyList<CompositionEvidence> projected) =>
        original.Where((e, i) => e.Title != projected[i].Title || e.Heading != projected[i].Heading ||
            e.Text != projected[i].Text || !Same(e.Aliases, projected[i].Aliases)).Any();
    public static bool Changed(IReadOnlyList<TwoCallCandidate> original, IReadOnlyList<TwoCallCandidate> projected) =>
        original.Where((c, i) => c.Title != projected[i].Title || c.Heading != projected[i].Heading ||
            c.Excerpt != projected[i].Excerpt || c.Context != projected[i].Context || !Same(c.Aliases, projected[i].Aliases)).Any();
    private static bool Same(string[]? left, string[]? right) =>
        left is null ? right is null : right is not null && left.SequenceEqual(right);
    public static bool CopiesSource(string answer, string original, string projected)
    {
        // Remove only the suffix introduced by Cut, never an authored marker.
        var text = projected.AsSpan();
        if (!string.Equals(original, projected, StringComparison.Ordinal) && projected.EndsWith(Marker, StringComparison.Ordinal))
            text = text[..^Marker.Length];
        text = text.Trim();
        return !text.IsEmpty && answer.AsSpan().IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0;
    }
    private static string[] Fit(string[] fields, int budget)
    {
        var sizes = fields.Select(s => s.Length).ToArray();
        var shares = Shares(sizes, budget);
        return fields.Select((s, i) => Cut(s, shares[i])).ToArray();
    }
    public static SessionExchange[] History(SessionExchange[] history, int budget)
    {
        var fields = history.SelectMany(e => new[] { e.Kind, e.Query, e.Response }).ToArray();
        var fitted = Fit(fields, Math.Max(0, budget));
        return history.Select((e, i) => e with { Kind = fitted[i * 3], Query = fitted[i * 3 + 1], Response = fitted[i * 3 + 2] }).ToArray();
    }
    public static TwoCallCandidate[] Candidates(TwoCallCandidate[] candidates, int budget)
    {
        var prepared = candidates.Select(c => c with {
            Title = Cut(c.Title, EdgeWalk.MaxField), Heading = Cut(c.Heading, EdgeWalk.MaxField),
            Excerpt = Cut(c.Excerpt, TwoCall.ExcerptLimit),
            Context = c.Context is null ? null : Cut(c.Context, TwoCall.ContextLimit),
            Aliases = Aliases(c.Aliases)!
        }).ToArray();
        var shares = Shares(prepared.Select(c => c.Title.Length + c.Heading.Length + c.Excerpt.Length +
            (c.Context?.Length ?? 0) + c.Aliases.Sum(a => a.Length)).ToArray(), budget);
        return prepared.Select((c, i) => {
            var fields = new[] { c.Title, c.Heading, c.Excerpt, c.Context ?? "" }.Concat(c.Aliases).ToArray();
            var fitted = Fit(fields, shares[i]);
            return c with { Title = fitted[0], Heading = fitted[1], Excerpt = fitted[2],
                Context = c.Context is null ? null : fitted[3], Aliases = fitted.Skip(4).ToArray() };
        }).ToArray();
    }
    public static CompositionEvidence[] Evidence(IReadOnlyList<CompositionEvidence> evidence, int budget)
    {
        var prepared = evidence.Select(e => e with {
            Title = Cut(e.Title, EdgeWalk.MaxField), Heading = Cut(e.Heading, EdgeWalk.MaxField),
            Text = Cut(e.Text, ScryWorkflow.ArticleCharacterLimit), Aliases = Aliases(e.Aliases)
        }).ToArray();
        var shares = Shares(prepared.Select(e => e.Title.Length + e.Heading.Length + e.Text.Length +
            (e.Aliases?.Sum(a => a.Length) ?? 0)).ToArray(), budget);
        return prepared.Select((e, i) => {
            var fields = new[] { e.Title, e.Heading, e.Text }.Concat(e.Aliases ?? []).ToArray();
            var fitted = Fit(fields, shares[i]);
            return e with { Title = fitted[0], Heading = fitted[1], Text = fitted[2],
                Aliases = e.Aliases is null ? null : fitted.Skip(3).ToArray() };
        }).ToArray();
    }
}
