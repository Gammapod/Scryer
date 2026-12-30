using System.Collections.Immutable;
using System.Globalization;

namespace Scryer.Editorial;

internal static class EditorialText
{
    internal static bool Safe(string? text, int maximum)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > maximum) return false;
        for (var i = 0; i < text.Length; i++)
        {
            if (char.IsSurrogate(text[i]))
            {
                if (!char.IsHighSurrogate(text[i]) || i + 1 >= text.Length || !char.IsLowSurrogate(text[i + 1])) return false;
                if (CharUnicodeInfo.GetUnicodeCategory(text, i) is UnicodeCategory.Control or UnicodeCategory.Format or
                    UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator) return false;
                i++;
                continue;
            }
            var c = text[i];
            if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') continue;
            if (c is '\n' or '\t') continue;
            if (char.GetUnicodeCategory(c) is UnicodeCategory.Control or UnicodeCategory.Format or
                UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator) return false;
        }
        return true;
    }
}

// Sole model-facing projection owner. Local identities and eligibility never
// appear in EditorialRequest. Limits count UTF-16 text, not serialization/tokens.
internal sealed class EditorialProjectionBuilder(IEditorialSources sources, SourceGraph graph, EditorialPolicy policy)
{
    internal EditorialProjection Build(EditorialStage stage, EditorialPacket packet,
        ImmutableArray<EditorialChat> history, IEnumerable<SourceKey> requested, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        long ResponseSize(EditorialResponse r) => r.Mode.ToString().Length + (long)r.Text.Length + r.Citations.Sum(c => (long)c.Length);
        var remaining = policy.MaxContext - packet.Query.Length -
            history.Sum(c => (long)c.Query.Length + c.Responses.Sum(ResponseSize)) - packet.Responses.Sum(ResponseSize);
        if (remaining < 0) throw new EditorialException(EditorialFailure.ContextBudget);
        var nodes = graph.Nodes.ToDictionary(n => n.Key);
        var evidence = ImmutableArray.CreateBuilder<OfferedEvidence>();
        var projected = ImmutableArray.CreateBuilder<ProjectedSource>();
        var omitted = ImmutableArray.CreateBuilder<SourceKey>();
        var previews = 0;
        foreach (var key in requested.Distinct())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (key.Section is null || !nodes.TryGetValue(key, out var node) ||
                (stage == EditorialStage.Apocrypha && node.Apocrypha != ApocryphaPermission.Allowed))
                throw new EditorialException(EditorialFailure.MissingSource);
            var handle = $"e{evidence.Count + 1}";
            var overhead = handle.Length + node.Title.Length + node.Heading.Length;
            var historyOnly = stage == EditorialStage.Augury &&
                (!packet.Offers.Contains(key) || previews >= policy.MaxItems);
            if ((stage != EditorialStage.Augury && projected.Count >= policy.MaxItems) ||
                remaining < overhead || (!historyOnly && remaining == overhead))
            {
                omitted.Add(key);
                continue;
            }
            var bound = (int)Math.Min(policy.MaxBody, remaining - overhead);
            var body = historyOnly ? new ResolvedSource("", false) : sources.Resolve(key, bound);
            if (stage == EditorialStage.Augury && !historyOnly) previews++;
            cancellationToken.ThrowIfCancellationRequested();
            if (!historyOnly && !EditorialText.Safe(body.Text, bound)) throw new EditorialException(EditorialFailure.MissingSource);
            var aliases = ImmutableArray.CreateBuilder<string>();
            var aliasBudget = remaining - overhead - body.Text.Length;
            if (stage == EditorialStage.Augury && sources is IEditorialAliases names)
            {
                var available = names.AliasesFor(key);
                if (available.IsDefault) throw new EditorialException(EditorialFailure.MissingSource);
                foreach (var alias in available.Take(16))
                    if (EditorialText.Safe(alias, 256) && alias.Length <= aliasBudget)
                    {
                        aliases.Add(alias);
                        aliasBudget -= alias.Length;
                    }
            }
            evidence.Add(new OfferedEvidence(handle, node.Title, node.Heading, body.Text) { Aliases = aliases.ToImmutable() });
            projected.Add(new(handle, key, body.Text, body.Truncated));
            remaining -= overhead + body.Text.Length + aliases.Sum(a => (long)a.Length);
        }
        return new(stage, new(packet.Query, history, packet.Responses, evidence.ToImmutable()),
            projected.ToImmutable(), omitted.ToImmutable());
    }

    internal static void ValidateSelection(SelectionProposal? value, EditorialProjection projection, EditorialPolicy policy)
        => ValidateSelection(value, projection.Request, policy);

    internal static void ValidateSelection(SelectionProposal? value, EditorialRequest request, EditorialPolicy policy)
    {
        if (value is null || value.Handles.IsDefault || !Enum.IsDefined(value.FollowUp) || !Enum.IsDefined(value.Hypothetical))
            throw new EditorialException(EditorialFailure.InvalidProposal, "augury_selection_shape");
        if (value.Handles.Length > policy.MaxSelected || value.Handles.Distinct(StringComparer.Ordinal).Count() != value.Handles.Length ||
            value.Handles.Any(h => h is null || !request.Evidence.Any(e => e.Handle == h)))
            throw new EditorialException(EditorialFailure.InvalidProposal, "augury_selection_scope");
        if ((value.Handles.IsEmpty && value.QuestionType is not null) ||
            (!value.Handles.IsEmpty && (value.QuestionType is null || !Enum.IsDefined(value.QuestionType.Value))))
            throw new EditorialException(EditorialFailure.InvalidProposal, "augury_question_type");
    }

    internal static void ValidateAnswer(AnswerProposal? value, EditorialProjection projection, EditorialPolicy policy)
        => ValidateAnswer(value, projection.Request, policy);

    internal static void ValidateAnswer(AnswerProposal? value, EditorialRequest request, EditorialPolicy policy)
    {
        if (value is null || !EditorialText.Safe(value.Text, policy.MaxResponse) ||
            value.Citations.IsDefault || !Enum.IsDefined(value.Sufficient) || !Enum.IsDefined(value.Interpretation) ||
            value.Citations.Distinct(StringComparer.Ordinal).Count() != value.Citations.Length ||
            value.Citations.Any(h => h is null || !request.Evidence.Any(e => e.Handle == h)) ||
            request.Evidence.Any(e => e.Text.Length > 0 && value.Text.Contains(e.Text.Trim(), StringComparison.Ordinal)))
            throw new EditorialException(EditorialFailure.InvalidProposal);
    }
}
