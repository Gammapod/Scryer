# Empty parent-heading probe

## Goal and scope

This offline prototype tests how to avoid presenting an empty Markdown parent heading as substantive evidence. It does **not** modify the production compiler, package schema, search implementation, or vault; it substitutes a search result after ordinary search as a way to evaluate a possible compiler/search design.

The run used the same v5 package as the earlier [hierarchy probe](entity-section-hierarchy.md), SHA-256 `C7BE4CE54D3CAD084D54D1E54C5DF4E32A03AF9859B9724303100B8CEDB32931`. This snapshot predates the authorship-guide changes. The 16 development and six check questions are the same previously examined, non-independent sets. Vlaakith–Heaven is an unlabeled diagnostic. No model calls or answer-quality assessment were performed.

## Prototype behavior

`ParentHeadingResolver` in `scripts/GraphRetrievalExperiment/` reads the package's existing, ordered section bodies and uses the same Markdown parser family as compilation to infer heading levels. For an empty heading section:

1. Inspect subsequent sections of the **same article**.
2. Stop before the next heading at the same or a higher level.
3. Substitute the first descendant with a non-heading, non-thematic-break Markdown block.
4. If no such descendant exists, retain the original result unchanged. Do not resolve headings with ambiguous duplicate section names.

This rule preserves short but real body text; it does not impose the previous hierarchy experiment's 40-character threshold. The substitution records the original matched heading and the actual replacement heading. The text remains the child's text; the parent heading is not presented as an authored relationship or as factual evidence.

Only the first 50 results already returned by production search are considered. After substitution, repeated section IDs are deduplicated, preserving their earliest rank; the prototype does not fetch additional results to refill the list. Substitution inherits the parent's rank—it does **not** rerun BM25 with child text, and matching the parent does not prove the first child answers the question.

**Correction, 2026-12-09:** path and heading are not always unique: two distinct sections in `Molecular Physics.md` are both headed `Sample Molecular Sequences`. The initial prototype incorrectly deduplicated by that pair and its Python analyzers could conflate such sections. The experiment now identifies sections by package-local SQLite section ID (recovered from path, heading, and exact body), preserves distinct IDs during deduplication, and fails closed if an older export has ambiguous labels. Re-running the reported seed/check aggregates against the original package produced the same numbers below; individual candidate selections can differ. IDs are local to a compiled package, not durable authored identities.

The structural self-test covers nested descendants, stopping at siblings and article boundaries, ambiguous duplicate headings, an empty terminal heading, short prose, setext headings, and code blocks. It is a focused prototype check, not a full compiler test suite.

## Results

Exact labeled body-section coverage:

| Set and budget | Lexical | Lexical + substitution | Hierarchy | Hierarchy + substitution |
| --- | ---: | ---: | ---: | ---: |
| Development, top 3 | 23/28; 12/16 complete | 24/28; 13/16 | 25/28; 13/16 | 25/28; 13/16 |
| Development, 6,000 chars | 25/28; 14/16 | 25/28; 14/16 | 26/28; 14/16 | 26/28; 14/16 |
| Non-blind check, top 3 | 7/11; 3/6 | 7/11; 3/6 | 9/11; 5/6 | 9/11; 5/6 |
| Non-blind check, 6,000 chars | 8/11; 4/6 | 8/11; 4/6 | 9/11; 5/6 | 9/11; 5/6 |

“Complete” means all labeled body sections for a question appeared; labels do not exhaustively identify equivalent supporting passages. The 6,000 UTF-16 character budget counts titles, headings and text, not prompt or token overhead. These small, previously seen sets do not establish general quality.

Eight of 23 queries had at least one substitution among their up-to-50 returned sections, with 10 substitutions total. For R16, lexical rank three was the empty Thieves Guild title heading; it became `Overview`, recovering the labeled section. The hierarchy strategy had already selected that overview, so its labeled score did not change.

For the **original** Vlaakith–Heaven query, the empty Heaven heading was originally at rank 10. Substitution turned that result into Heaven / `Overview` at the same rank; the top three did not change. For the separately tested shortened query `vlaakith heaven`, substitution changed the third result from the empty Heaven heading to Heaven / `Overview` and the first result from an empty Nyx Operation heading to its overview. This supplies more substantive context, but still does not establish Vlaakith's lich status or answer her fate.

## Risks and next step

The first substantive descendant is a structural fallback, not necessarily the most relevant one. It can over-promote an unrelated first subsection, and inheriting the parent's rank can misrepresent relevance. Empty headings without descendants remain; the prototype does not establish what to do with them. It also does not handle all possible authoring structures, disclosure eligibility, graph provenance, or prompt-injection concerns. A production change would require explicit package/source provenance, heading-level or parent-section data, and regression tests for links, relationship sources, headings, package compatibility, and ranking—not merely this post-search substitution.

The observed improvement is useful but modest. Before implementing it, evaluate with **independently authored and reviewed questions** and inspect both relevant and displaced passages. The six existing check questions are not independent; no independent evaluation was completed in this run.

## Reproduction

Run `dotnet run --project scripts/GraphRetrievalExperiment -- --self-test`, then export and compare using the original package:

```powershell
dotnet run --project scripts/GraphRetrievalExperiment -- <package.sqlite> docs/search-experiments/retrieval-evaluation.md docs/search-experiments/coverage-holdout.json --resolve-headings | Set-Content -Encoding utf8 <search.jsonl>
python scripts/GraphRetrievalExperiment/headings.py <package.sqlite> <search.jsonl> docs/search-experiments/retrieval-evaluation.md docs/search-experiments/coverage-holdout.json | Set-Content -Encoding utf8 <results.json>
```

The output includes source paths, headings, and substitution provenance, which can reveal setting metadata.
