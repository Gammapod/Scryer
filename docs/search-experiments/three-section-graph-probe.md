# Three-section graph retrieval probe

## Purpose and method

This continues the [20-section graph probe](query-aware-graph-probe.md), using the same v5 package, 16 labeled seed questions, and the additional Vlaakith–Heaven inquiry. It is an offline candidate-selection experiment: no model calls, answer generation, production changes, or access filtering.

Each strategy has a budget of **three sections**, not a fixed token budget:

1. **Lexical:** current search's top three.
2. **Cleaned lexical:** run current search after removing the standalone words `will`, `go`, and `to`. This deliberately narrow control tests the observed query, not a recommended general stop-word list; those words can carry important meaning.
3. **Entity slot:** keep the first two lexical sections, then prefer the overview (or longest section) of an exact title/alias match for the third slot; if none is available, use the next lexical section.
4. **Semantic slot:** keep the first two lexical sections, then select the highest-ranked entity or one-hop authored-relationship source candidate.
5. **Semantic + wiki slot:** as above, also considering source and target sections from one-hop wiki links.

The graph and entity candidate generation, seed cap, and query-overlap/bridge heuristic are described in the previous probe. Here the reserved third slot competes with the original third lexical result. Query cleanup is a separate search baseline, not an input to the other strategies. The heuristics were designed and inspected on this same corpus and question set; this is not a held-out evaluation.

## Exact labeled body-section coverage

| Strategy | Labeled sections in top 3 | Cases with every labeled body section |
| --- | ---: | ---: |
| Lexical | 23/28 | 12/16 |
| Cleaned lexical | 23/28 | 12/16 |
| Entity slot | 25/28 | 13/16 |
| Semantic slot | 25/28 | 13/16 |
| Semantic + wiki slot | 23/28 | 12/16 |

As before, the 28 labels exclude frontmatter-only aliases; alternative supporting passages are not credited. Finding a labeled section does not establish that an answer is correct or grounded. A three-section limit also does not equalize token counts. No exhaustive relevance or precision review was performed, and these small differences are not estimates of general performance.

### Notable cases

- **R07, stolen hoard and Trust:** the semantic and semantic + wiki strategies selected `The Trust Transformed` as the third section, replacing an unrelated Gith revolt section. It is cited as a source by the authored `influenced` relationship between the theft and the Trust. Both previously top-ranked essential sections remained. The plain lexical and entity-only approaches missed this third labeled section.
- **R14, Dream Realm and Aethernet:** entity-only and semantic variants selected Aethernet / `Overview`, recovering one of two missing sections, but still missed `The Cosmic Cognitive Background`. The wiki variant selected `Magick.md` / `Terminology` instead, recovering neither labeled Aethernet section.
- **R05, deliberate messages versus thought reservoir:** lexical search already returned all three labeled sections. The wiki variant displaced Aethernet / `Overview` with an Illithids wiki-source section, reducing labeled coverage.
- **R16, Guild leadership:** entity-only promoted the Guild's `Overview`; the graph variants instead promoted other linked faction articles, so did not recover that labeled section.
- **V01, Vlaakith and Heaven:** the original lexical top three were Crystal Elevator, Hades narrative weight, and Vlaakith's early history. The entity slot replaced the Vlaakith section with Heaven / `Overview`; the semantic slot instead selected the Gith Revolt / `Apotheosis and Revolt` source about her lich status; the wiki variant selected the Heavenly Process / `Overview`. Each graph or entity candidate is potentially useful context, but the fixed first two lexical slots leave substantial noise and no variant guarantees a sufficient answer. There is no labeled gold answer for this case.
- **V01 cleanup:** removing `will`, `go`, and `to` produced Vlaakith's Nyx Operation, Vlaakith's early history, and Heaven's **bare title heading**. This avoids the original top two distractors but still does not supply Heaven's useful `Overview`. Cleanup did not change the aggregate labeled coverage above.

## Interpretation

Authored relationship sources can materially improve a tightly bounded evidence package, as R07 shows. A generic reserved graph slot is not a reliable selection policy: it may select a loosely connected section and displace essential evidence. Even entity-overview promotion can omit other necessary aspects of a multi-entity inquiry. Better candidate generation must be paired with selection for question coverage and a way to avoid low-information headings.

The next experiment should compare a **coverage-aware selector** against these baselines: identify multiple query subjects/aspects, favor complementary evidence rather than preserving the first two lexical results unconditionally, and evaluate distractors and source eligibility. New held-out questions and human review are needed before extrapolating these results.

## Reproduction

Use the commands in the previous probe. The exporter now includes both original and cleaned lexical searches; the analyzer emits both 20-section and three-section results, including candidate reasons and anchor positions. Output contains setting metadata and is not an access-controlled artifact.
