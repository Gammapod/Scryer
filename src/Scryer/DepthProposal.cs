namespace Scryer;

public sealed record InquirySection(string Path, string Heading, double Score, string? Salience, bool InvalidSalience);
public sealed record ProposedEvidence(string Path, string? Heading);
public sealed record DepthProposal(string Profile, string Reason, IReadOnlyList<ProposedEvidence> Evidence);

// Offline experiment only; this does not select the interactive scry profile.
public static class DepthExperiment
{
    public static DepthProposal Evaluate(IReadOnlyList<InquirySection> sections)
    {
        var top = sections.Take(ScryWorkflow.EvidenceLimit).ToArray();
        if (top.Length == 0)
            return new("none", "no matching sections; no composition", []);
        var repeated = top.GroupBy(s => s.Path, StringComparer.Ordinal)
            .Where(group => group.Count() >= 2).Select(group => group.Key).ToHashSet(StringComparer.Ordinal);
        if (repeated.Count > 0)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var evidence = new List<ProposedEvidence>();
            foreach (var section in top)
            {
                if (repeated.Contains(section.Path))
                {
                    if (seen.Add(section.Path)) evidence.Add(new(section.Path, null));
                }
                else evidence.Add(new(section.Path, section.Heading));
            }
            return new("deep", "multiple sections match the same article", evidence);
        }
        var selected = top.Select(s => new ProposedEvidence(s.Path, s.Heading)).ToArray();
        if (top.All(s => !s.InvalidSalience && s.Salience is not null &&
            s.Salience.Equals("high", StringComparison.OrdinalIgnoreCase)))
            return new("deep", "all selected sections are high salience", selected);
        return new("shallow", "not all selected sections are high salience", selected);
    }
}
