namespace Scryer;

/// <summary>Optional host-provided application identity, not a view assembly version.</summary>
public interface IApplicationVersionSession
{
    /// <summary>Full application informational version, or null if unavailable.</summary>
    string? ApplicationVersion { get; }
}
