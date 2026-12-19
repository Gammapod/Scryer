using Scryer;

// Entirely fictional, built-in text: neither search nor lookup reads files.
sealed class ArticleFixture : IKnowledgeSearch
{
    public const string Inquiry = "What is the Glassway Guild?";
    public const string GuildText = """
        The Glassway Guild is a cooperative of river pilots, boatwrights, and signal keepers serving the settlements along the Eren River. It maintains shared navigation marks and publishes seasonal notices about shifting channels. The guild is not a government: its advice is voluntary, and each settlement decides whether to follow it.

        The guild began as a loose exchange of ferry reports after an unusually severe flood disrupted travel. Several years later, the participating crews adopted a common set of signal shapes and established a rotating council. Early records disagree about which landing first proposed the council, so its precise birthplace is uncertain.

        Today members inspect river markers, train apprentices, and pool reports from working crews. A small workshop repairs signal lamps, while local pilots retain responsibility for their own voyages. Membership gives crews access to the notices and training, but it does not guarantee safe passage: floods and newly formed sandbars can make a published route obsolete.

        Some communities use the guild's signals without joining, and not every river crew considers the guild authoritative. Its practical influence therefore varies from landing to landing.
        """;
    public const string GardenText = """
        The Lantern Garden is a public greenhouse in the town of Bellmere. Volunteers grow cold-season herbs there and teach visitors how to collect seeds for the following year.

        The greenhouse was assembled from donated windowpanes after the old market hall closed. It is managed by a committee of gardeners, not river pilots, and its weekly seed exchange is open to residents without a fee.

        Its glass roof is often mistaken for a navigation landmark, but the garden publishes no river notices and does not maintain channel markers.
        """;

    public IReadOnlyList<SearchHit> Search(string inquiry) =>
    [
        new(new KnowledgeSection("g1", "Glassway Guild", "Overview", GuildText,
            "synthetic/glassway-guild.md", [], []), 2, []),
        new(new KnowledgeSection("g2", "Lantern Garden", "Overview", GardenText,
            "synthetic/lantern-garden.md", [], []), 1, [])
    ];
}
