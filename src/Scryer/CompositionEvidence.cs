namespace Scryer;

// Only these explicitly selected fields cross into the composition role.
public sealed record CompositionEvidence(string Title, string Heading, string Text, string[]? Aliases = null)
{
    public bool IsPrimaryRecord { get; init; }
}
