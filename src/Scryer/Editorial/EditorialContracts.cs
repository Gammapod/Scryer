using System.Collections.Immutable;

namespace Scryer.Editorial;

public enum EditorialStage { Dowsing, Augury, Scry, Apocrypha, Speculate, Oracle, NullReading }
public enum StageStatus { Pending, Running, Succeeded, Skipped, Failed, Cancelled }
public enum TurnStatus { Running, Completed, Partial, Failed, Cancelled }
public enum Judgment { Unknown, False, True }
public enum EditorialQuestionType { Determinate, Interpretive }
public enum EditorialEvidenceState { None, Weak, Partial, Strong }
public sealed record SourceKey(string Package, string Article, long? Section = null);
public sealed record SourceNode(SourceKey Key, string RecordId, string Title, string Heading,
    ApocryphaPermission Apocrypha);
public sealed record SourceEdge(string Identity, SourceKey Subject, SourceKey Object,
    string Kind, string Origin, ImmutableArray<SourceKey> Sources, bool Membership = false);
public sealed record SourceGraph(ImmutableArray<SourceNode> Nodes, ImmutableArray<SourceEdge> Edges)
{
    public static SourceGraph Empty { get; } = new([], []);
    public SourceGraph Filter(Func<SourceNode, bool> predicate)
    {
        var nodes = Nodes.Where(predicate).ToImmutableArray();
        var keys = nodes.Select(n => n.Key).ToHashSet();
        return new(nodes, Edges.Where(e => keys.Contains(e.Subject) && keys.Contains(e.Object) &&
            e.Sources.All(keys.Contains)).ToImmutableArray());
    }
}
public sealed record ResolvedSource(string Text, bool Truncated);

// Adapter owns a stable package view throughout this runner's lifetime.
// Source relationships and metadata come from the application, never the model.
public interface IEditorialSources
{
    string PackageId { get; }
    SourceGraph Graph { get; }
    ImmutableArray<SourceKey> Search(string query, int limit);
    ResolvedSource Resolve(SourceKey section, int maxCharacters);
}

// Optional package-owned opening selection; identities are validated against Graph.
public interface IEditorialStartingResearch
{
    ImmutableArray<SourceKey> StartingResearch { get; }
}

// Optional package-owned structural context, ordered per selected section.
public interface IEditorialSectionContext
{
    ImmutableArray<SourceKey> ContextFor(SourceKey section);
}

// Optional article-scoped naming metadata for Augury's selection context.
public interface IEditorialAliases
{
    ImmutableArray<string> AliasesFor(SourceKey section);
}

public sealed record EditorialResponse(EditorialStage Mode, string Text, ImmutableArray<string> Citations)
{
    public EditorialResponseOrigin Origin { get; init; } = EditorialResponseOrigin.Unknown;
}
public sealed record EditorialChat(int Turn, string Query, ImmutableArray<EditorialResponse> Responses)
{
    public bool IsStaticOpening { get; init; }
}
public sealed record OfferedEvidence(string Handle, string Title, string Heading, string Text)
{
    public ImmutableArray<string> Aliases { get; init; } = [];
}
// Data only. Provider adapters must label conversation/prefix as untrusted context,
// not evidence; they must not serialize local Projection.Source/graph/permissions.
public sealed record EditorialRequest(string Query, ImmutableArray<EditorialChat> History,
    ImmutableArray<EditorialResponse> ResponsePrefix, ImmutableArray<OfferedEvidence> Evidence)
{
    public string? NullReason { get; init; }
    public ImmutableArray<string> ResearchTitles { get; init; } = [];
    public ImmutableArray<string> OracleLabels { get; init; } = [];
}
public sealed record SelectionProposal(ImmutableArray<string> Handles, Judgment FollowUp, Judgment Hypothetical)
{
    public EditorialQuestionType? QuestionType { get; init; }
}
public sealed record AnswerProposal(string Text, ImmutableArray<string> Citations,
    Judgment Sufficient = Judgment.Unknown, Judgment Interpretation = Judgment.Unknown)
{
    public EditorialEvidenceState EvidenceState { get; init; }
}

public interface IEditorialGeneration
{
    Task<SelectionProposal> SelectAsync(EditorialRequest request, CancellationToken cancellationToken);
    Task<AnswerProposal> ComposeAsync(EditorialStage stage, EditorialRequest request, CancellationToken cancellationToken);
}
// Optional generation capability. Each callback is a new answer-text fragment,
// not a cumulative snapshot or structured JSON. Text is provisional only; callers
// must validate the returned proposal before treating it as an accepted response.
public interface IIncrementalEditorialGeneration : IEditorialGeneration
{
    Task<AnswerProposal> ComposeIncrementallyAsync(EditorialStage stage, EditorialRequest request,
        Action<string> onText, CancellationToken cancellationToken);
}
public interface IEditorialSelectionIdentity
{
    // Non-secret approved provider/model tuple, never a credential or endpoint.
    string? SelectionIdentity { get; }
}

// Explicit injection only; there is no provider factory, automatic selection,
// retry, fallback or credential access in the runner.
public enum EditorialFailure { InvalidProposal, MissingSource, ContextBudget, Provider, Safety, Recovery, Adapter, ContextTransferRequired }
public sealed class EditorialException : Exception
{
    public EditorialException(EditorialFailure failure, string? diagnosticCode = null, string? diagnosticReference = null) : base(failure.ToString())
    {
        if (diagnosticCode is not null && (diagnosticCode.Length is < 1 or > 48 ||
            diagnosticCode[0] is < 'a' or > 'z' ||
            diagnosticCode.Any(c => c is not (>= 'a' and <= 'z') and not (>= '0' and <= '9') and not '_')))
            throw new ArgumentException("Invalid safe diagnostic code.", nameof(diagnosticCode));
        if (diagnosticReference is not null && (diagnosticReference.Length is < 5 or > 128 ||
            !diagnosticReference.StartsWith("req_", StringComparison.Ordinal) ||
            diagnosticReference.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not '_' and not '-')))
            throw new ArgumentException("Invalid safe diagnostic reference.", nameof(diagnosticReference));
        Failure = failure;
        DiagnosticCode = diagnosticCode;
        DiagnosticReference = diagnosticReference;
    }

    public EditorialFailure Failure { get; }
    // Application-authored allowlisted identifier only; never provider text.
    public string? DiagnosticCode { get; }
    // Validated provider request ID, useful for support without retaining response content.
    public string? DiagnosticReference { get; }
}
public sealed record StageOutcome(EditorialStage Stage, StageStatus Status, string Reason, string? DiagnosticReference = null);
public sealed record ProjectedSource(string Handle, SourceKey Source, string Text, bool Truncated);
public sealed record EditorialProjection(EditorialStage Stage, EditorialRequest Request,
    ImmutableArray<ProjectedSource> Sources, ImmutableArray<SourceKey> Omitted);
public sealed record OracleSuggestion(SourceKey Article, int ConnectedCore, string InverseDegree);
public sealed record EditorialPacket(int Turn, string Query, string Package, EditorialPolicy Policy)
{
    public int Schema { get; init; } = 1;
    public TurnStatus Status { get; init; } = TurnStatus.Running;
    public ImmutableArray<StageOutcome> Stages { get; init; } = Enum.GetValues<EditorialStage>()
        .Select(s => new StageOutcome(s, StageStatus.Pending, "awaiting_stage")).ToImmutableArray();
    public ImmutableArray<SourceKey> Offers { get; init; } = [];
    public ImmutableArray<SourceKey> Selected { get; init; } = [];
    public ImmutableArray<SourceKey> DirectEvidence { get; init; } = [];
    public SourceGraph Direct { get; init; } = SourceGraph.Empty;
    public SourceGraph Adjacent { get; init; } = SourceGraph.Empty;
    public Judgment FollowUp { get; init; }
    public Judgment Hypothetical { get; init; }
    public Judgment Sufficient { get; init; }
    public Judgment Interpretation { get; init; }
    public EditorialQuestionType? QuestionType { get; init; }
    public EditorialEvidenceState EvidenceState { get; init; }
    public Judgment EffectiveSufficiency => Stages.Single(s => s.Stage == EditorialStage.Scry).Status == StageStatus.Skipped
        ? Judgment.False : Sufficient;
    public ImmutableArray<EditorialResponse> Responses { get; init; } = [];
    public ImmutableArray<EditorialProjection> Projections { get; init; } = [];
    public ImmutableArray<OracleSuggestion> Suggestions { get; init; } = [];
    public string? ProviderSelection { get; init; }
    public bool ContextTransferConfirmed { get; init; }
    public ImmutableArray<string> ContextTransferFrom { get; init; } = [];
    public bool IsStaticOpening { get; init; }
    // Optional local diagnostics, finalized only after the runner turn ends.
    public EditorialMetricTurn? Metrics { get; init; }
}
public sealed record ResearchContribution(int Turn, string Role);
public sealed record NodeProvenance(SourceKey Source, ImmutableArray<ResearchContribution> Contributions);
public sealed record EdgeProvenance(string Identity, ImmutableArray<ResearchContribution> Contributions);
public sealed record EditorialResearch(SourceGraph Graph, ImmutableArray<NodeProvenance> Nodes,
    ImmutableArray<EdgeProvenance> Edges, ImmutableArray<SourceKey> DirectSections);
