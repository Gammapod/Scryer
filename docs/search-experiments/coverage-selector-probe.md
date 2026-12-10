# Coverage-aware deterministic selection probe

## Scope

This offline prototype tests whether a simple coverage-aware selector improves a bounded evidence package over lexical search. It builds on the [graph](query-aware-graph-probe.md) and [three-section](three-section-graph-probe.md) probes. It does not call a provider, generate answers, change Scryer, or apply an access/disclosure filter.

The test uses the same fresh v5 package as those probes (SHA-256 `C7BE4CE54D3CAD084D54D1E54C5DF4E32A03AF9859B9724303100B8CEDB32931`) and:

- The existing 16 development questions and their 28 labeled body sections.
- Six newly written check questions in [`coverage-holdout.json`](coverage-holdout.json), with 11 labeled body sections. These questions were written before running this selector, but the author knew the corpus and prior experiments and the selector author could see the questions. They are a **small, non-blind check set**, not a rigorous independent holdout.
- The Vlaakith–Heaven question as an unlabeled diagnostic, not included in recall totals.

Labels indicate passages relevant to the specified answer criteria, not the only possible support. Frontmatter-only aliases are not counted as text anchors. The scores below do not credit equivalent passages and are not answer quality or grounding scores.

## Prototype

The selector is in `scripts/GraphRetrievalExperiment/coverage.py`. Its parameters were fixed before examining the check-set results:

1. Create a candidate pool from the existing lexical top 20 and substantive overviews for exact article-title/alias matches. The graph variant additionally considers up to 50 ranked one-hop candidates from authored relationship sources and wiki-link sources/targets, seeded from exact names and the top three lexical articles.
2. Greedily select sections using a weighted combination of lexical rank, newly covered meaningful query words weighted by corpus rarity, newly covered exact names, a small semantic-source bonus, and a penalty for text similarity with already selected sections. It may select multiple sections from an article.
3. Compare the same selector **without graph candidates** and **with graph candidates**. The graph version can also apply a semantic-source bonus to a candidate already present lexically, so the comparison tests the complete graph-enabled variant, not candidate expansion in isolation.

Name coverage is heuristic: a section receives credit for a name if it belongs to a matching article **or merely contains that name**. Likewise, matching query words does not establish that the section answers the question. Names are not reliably resolved to a unique person or concept. Scores are not probabilities and no semantic understanding is implied. The selector fills the budget even if its next available candidate is weak.

Baselines are current lexical search; lexical search after removing standalone `will`, `go`, and `to`; and the previous two-lexical-plus-one-graph-slot rule. The cleanup is intentionally narrow and can remove meaningful words. For the character-budget version, graph-slot inserts one expansion candidate after the first two lexical results and then fills in lexical order.

Two budgets were used:

- **Three sections**, with no additional character cap.
- **6,000 UTF-16 characters** for the combined article titles, headings, and text. Strategies greedily skip sections that do not fit; no additional three-section limit applies. Serialization, prompt, inquiry, and alias overhead are excluded, so this is not a provider token or context-window measurement.

## Results

### Development set

| Strategy | Three-section anchors | Three-section all-essential cases | 6,000-char anchors | 6,000-char all-essential cases |
| --- | ---: | ---: | ---: | ---: |
| Lexical | 23/28 | 12/16 | 25/28 | 14/16 |
| Cleaned lexical | 23/28 | 12/16 | 25/28 | 14/16 |
| Graph slot | 23/28 | 12/16 | 25/28 | 14/16 |
| Coverage, no graph | 22/28 | 11/16 | 25/28 | 14/16 |
| Coverage, with graph | 22/28 | 11/16 | 25/28 | 14/16 |

### New check set

| Strategy | Three-section anchors | Three-section all-essential cases | 6,000-char anchors | 6,000-char all-essential cases |
| --- | ---: | ---: | ---: | ---: |
| Lexical | 7/11 | 3/6 | 8/11 | 4/6 |
| Cleaned lexical | 7/11 | 3/6 | 8/11 | 4/6 |
| Graph slot | 8/11 | 4/6 | 8/11 | 4/6 |
| Coverage, no graph | 7/11 | 3/6 | 8/11 | 4/6 |
| Coverage, with graph | 7/11 | 3/6 | 8/11 | 4/6 |

At 6,000 characters, the strategies selected different numbers and lengths of sections: across the six check cases, lexical averaged 9.3 sections, coverage without graph 6.7, and coverage with graph 7.0. Equal anchor counts therefore do not imply equal distractor load or equivalent answers.

## Failure inspection

- **Vlaakith–Heaven:** the coverage variants selected Hades / `Narrative Weight`, Vlaakith's early history, and Crystal Elevator—the same three sections as lexical, in a different order. Hades received credit for the name Heaven because its text says “Hades is not Hell, nor Heaven.” The selector treated mention as coverage without understanding the distinction. It did not select Heaven / `Overview` or the lich section.
- **R07:** the graph-slot baseline recovered the Trust's transformation section via an authored relationship source, but neither coverage variant selected it. After covering words in the first two sections, the graph-enabled variant retained the unrelated Gith revolt result.
- **R14:** both coverage variants chose the alias glossary, an Ethereal Plane section, and a damaged `Imprint of Tragedy` heading containing embedded metadata. They missed the two labeled Aethernet sections. The section's accidental query-word matches helped make it attractive; this demonstrates that word coverage is not reliable concept coverage.
- **H01:** the graph-slot approach recovered Pandemonium's labeled description in addition to the exile source. Both coverage variants instead chose unrelated material after the exile source.
- **H02:** the query named both Lolth and the collapsed megastructure. The station section mentioned both, so the heuristic considered both names covered and did not retrieve the separately labeled Lolth section.
- **H05:** both coverage variants retained the labeled Realspace and Astral passages. This is a positive case, but ordinary lexical search already found both.

As a coarse diagnostic, counting selections whose paths contain `TODO.md`, `Authorship Guide.md`, `Session Log/`, or `Underdark_map.md`, the three-section lexical baseline included one such result across the 22 labeled questions; each coverage variant included three. This hand-picked path check is **not** a complete or authoritative disclosure classification. The corpus has no implemented publication filter.

## Assessment

This particular heuristic does **not** outperform lexical search on the labeled sets. Graph expansion also did not improve the aggregate coverage-selector result, despite the separate graph-slot success on R07. The more important finding is *why*: query-word and name mention are too weak to represent an evidence requirement, and the heuristic can satisfy all apparent names using a tangential passage.

Do not ship these weights or infer that coverage-aware selection is impossible. Before another ranking experiment, better characterize subject identification and per-question evidence requirements, preserve provenance and field-level match reasons, and address the absence of disclosure eligibility. A useful next test would distinguish **an article about an entity** from **an incidental mention**, and evaluate independently reviewed questions and equivalent support rather than tuning solely to the existing labels.

## Reproduction

Use a newly compiled package and run, from the repository root:

```powershell
dotnet run --project scripts/GraphRetrievalExperiment -- <package.sqlite> docs/search-experiments/retrieval-evaluation.md docs/search-experiments/coverage-holdout.json | Set-Content -Encoding utf8 <search.jsonl>
python scripts/GraphRetrievalExperiment/coverage.py <package.sqlite> <search.jsonl> docs/search-experiments/retrieval-evaluation.md docs/search-experiments/coverage-holdout.json | Set-Content -Encoding utf8 <results.json>
```

The analyzer verifies that all 39 labeled sections exist uniquely. The output includes selected paths, headings, scores, and match reasons and may expose setting metadata.
