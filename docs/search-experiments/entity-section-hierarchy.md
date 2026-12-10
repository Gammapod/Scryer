# Entity and section hierarchy probe

## Scope

This offline experiment tests separating article identification from section selection. It uses the same 16 development questions, six **non-blind** check questions, and unlabeled Vlaakith diagnostic as the [coverage-selector probe](coverage-selector-probe.md). No provider was called and production retrieval was not changed. The questions and prior results were known while this hierarchy was designed, so neither set is an independent held-out test.

The evaluation used the earlier v5 package, SHA-256 `C7BE4CE54D3CAD084D54D1E54C5DF4E32A03AF9859B9724303100B8CEDB32931`, built **before** adding the search-friendly guidance to the authorship guide. That guidance changes the local corpus; rebuilding produces a different package and may change lexical rankings. The exact results require the original package snapshot.

## Prototype

`scripts/GraphRetrievalExperiment/hierarchy.py` compares current lexical search, cleaned lexical search, the prior graph-slot rule, and this hierarchy with and without graph candidates:

1. Identify whole, exact filename-title and alias matches; keep all matching article paths rather than assuming aliases are unique.
2. Consider up to eight substantive sections per matched article, including its overview where available, in addition to lexical and optional graph candidates. If a top-10 lexical result is an empty heading, offer a substantive section from the same article.
3. Rank sections using original lexical rank; a boost for a matched article not yet represented; a smaller overview preference; heading-term and newly covered body-term signals; and a modest similarity penalty. In the graph variant, authored relationship sources also receive a small bonus.
4. Treat a section as substantive only when roughly 40 non-formatting characters remain after heading text is removed.

The name boost is based on the matched **article path**, not an incidental mention in a different article. This is not an ontology or entity resolver: there is no standalone Vlaakith article, partial title matches can identify an operation rather than a person, and an article can cover multiple distinct subjects. The numeric scoring and 40-character cutoff are experimental, not established standards. A short, useful section can be wrongly excluded.

Budgets and baselines match the previous probe: three sections, or 6,000 UTF-16 characters for titles, headings and text. Prompt, inquiry, aliases and serialization overhead are excluded. Counts measure exact labeled body sections, not independently verified equivalent evidence, grounding, or answer quality.

## Results

### Development questions

| Strategy | Three-section anchors | Three-section all-essential cases | 6,000-char anchors | 6,000-char all-essential cases |
| --- | ---: | ---: | ---: | ---: |
| Lexical | 23/28 | 12/16 | 25/28 | 14/16 |
| Cleaned lexical | 23/28 | 12/16 | 25/28 | 14/16 |
| Graph slot | 23/28 | 12/16 | 25/28 | 14/16 |
| Hierarchy, no graph | 25/28 | 13/16 | 26/28 | 14/16 |
| Hierarchy, graph | 24/28 | 12/16 | 26/28 | 14/16 |

### Non-blind check questions

| Strategy | Three-section anchors | Three-section all-essential cases | 6,000-char anchors | 6,000-char all-essential cases |
| --- | ---: | ---: | ---: | ---: |
| Lexical | 7/11 | 3/6 | 8/11 | 4/6 |
| Cleaned lexical | 7/11 | 3/6 | 8/11 | 4/6 |
| Graph slot | 8/11 | 4/6 | 8/11 | 4/6 |
| Hierarchy, no graph | 9/11 | 5/6 | 9/11 | 5/6 |
| Hierarchy, graph | 9/11 | 5/6 | 9/11 | 5/6 |

These are small, development-informed examples. Counts do not measure distractor relevance or establish general improvement. At the 6,000-character budget, check-set lexical averaged 9.3 sections, versus 8.2 without graph and 8.5 with graph; the material supplied differs even at the same size limit.

## Case review

- **Vlaakith–Heaven:** both hierarchy variants selected Heaven / `Overview`, Vlaakith's early history, and Crystal Elevator. This improves the Heaven evidence over the original lexical top three, but still misses the section stating Vlaakith is a lich and retains a distractor. There is no labeled gold answer for this question.
- **R14:** both hierarchy variants selected Aethernet / `Overview` and the alias glossary, but still missed `The Cosmic Cognitive Background`. The original lexical top three had only the glossary.
- **R16:** both variants selected the Guild's `Overview` as well as `Culture`, recovering the labeled overview omitted by lexical top three.
- **H01 and H02:** exact subject matching added Pandemonium and Lolth respectively alongside their other labeled sources. In H02 the alias “collapsed gnomish megastructure” identifies Underdark Station; Lolth's article provides a distinct relevant account.
- **R07:** neither hierarchy variant recovered the Trust transformation source, though the earlier graph-slot baseline did.
- **R08:** adding graph candidates displaced one labeled Vlaakith section in this run; the no-graph hierarchy retained both. Graph-source bonuses are not intrinsically beneficial.
- **H04:** hierarchy selected Hades and Heaven overviews but neither specifically labeled judgment section. Those overviews may provide partial support; equivalence and sufficiency were not reviewed as part of this exact-label score.

Using the previous probe's coarse path check (`TODO.md`, `Authorship Guide.md`, `Session Log/`, and `Underdark_map.md`), each hierarchy variant and lexical search selected one flagged result across 22 questions at three sections. This is neither an exhaustive relevance judgment nor a disclosure policy.

## Corpus observations and guidelines

`scripts/GraphRetrievalExperiment/audit.py` examined the same compiled snapshot:

- Of 577 compiled sections, 122 have no non-formatting text once the heading line is removed, spanning 89 articles; 124 have fewer than 40 such characters. This crude check includes empty preambles and ordinary parent headings. It does not mean 122 articles need filler: compilation/search should understand heading hierarchy and avoid offering empty headings as evidence when useful child content exists.
- Two case-insensitive alias strings occur on multiple article paths: `cuttlefolk` and `brine survivors`, both on the two Cuttlithids articles. This flags ambiguity for editorial review, not proof of an error. This simple audit found no exact case-insensitive alias-to-filename-title collisions across different articles; it does not resolve contextual or partial-name ambiguity.
- As a concrete qualification issue, the Heaven article lists “The High Court” and “Hall of Light” as aliases, while its `Phenomena` section describes a tribunal and archive within Heaven. Under the proposed alias rule this deserves **editorial review**; no lore or aliases were changed here.

The [authorship guide](../../Contents/Orr/Authorship%20Guide.md) now suggests descriptive filenames and section headings, aliases for genuine alternative names of the same subject, checking for ambiguous aliases, and enough context in substantive sections. It explicitly allows shared names when warranted and normal parent headings without filler. These are forward-looking guidelines, not a corpus migration or a replacement for compiler improvements.

## Assessment and next step

This hierarchy is a **promising experimental candidate**, especially the distinction between article identity and an incidental mention. It is not ready to replace production search: known relationship evidence remains missed, graph expansion can regress, and the tests are small and non-independent. Neither ranking nor the authoring guidance establishes disclosure eligibility.

Before changing live retrieval, evaluate on independently authored questions and review equivalent supporting passages and distractors. Separately test compiler-side handling of empty parent headings and heading hierarchy without requiring authors to add boilerplate.

## Reproduction

Use the exporter commands in the [coverage probe](coverage-selector-probe.md) to produce a 23-question search JSONL for the same package. Then:

```powershell
python scripts/GraphRetrievalExperiment/hierarchy.py <package.sqlite> <search.jsonl> docs/search-experiments/retrieval-evaluation.md docs/search-experiments/coverage-holdout.json | Set-Content -Encoding utf8 <hierarchy-results.json>
python scripts/GraphRetrievalExperiment/audit.py <package.sqlite> | Set-Content -Encoding utf8 <audit-results.json>
```

Both scripts are read-only against the package; their outputs contain article paths and headings and are not access-controlled.
