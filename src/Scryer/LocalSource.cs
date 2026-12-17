namespace Scryer;

// Local source classification is deliberately separate from provider-facing
// evidence. It describes the current adapters, not a vault authoring format.
internal enum LocalSourceKind
{
    Knowledge,
    Record
}

internal static class LocalSource
{
    public static LocalSourceKind Kind(KnowledgeSection section) =>
        section.IsPrimaryRecord ? LocalSourceKind.Record : LocalSourceKind.Knowledge;

    public static LocalSourceKind Kind(LocalEvidence evidence) =>
        evidence.IsPrimaryRecord ? LocalSourceKind.Record : LocalSourceKind.Knowledge;
}
