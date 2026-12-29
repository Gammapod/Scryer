namespace Scryer;

// Missing and invalid are distinct diagnostics, but neither grants permission.
public enum ApocryphaPermission { Missing, Allowed, Denied, Invalid }

// Local package-scoped source path is the lookup key, not the possibly ambiguous
// authored RecordId. Callers must retain the package identity alongside this catalog.
// No independent section override or directory/relationship inheritance is defined.
public sealed record ArticleEditorialMetadata(string Path, string RecordId, ApocryphaPermission Apocrypha)
{
    public bool ApocryphaAllowed => Apocrypha == ApocryphaPermission.Allowed;
    public bool StartingResearch { get; init; }
}
