# BM25 article-level section suppression probe

## Question and method

On the same frozen package and 30 questions as the
[field-weight comparison](bm25-field-weights-2026-12-09.md), compare the
existing per-article section suppression rule with omitting that rule. This is
an offline lexical-retrieval probe: no production change, provider request,
model reranker, vault change, or generated answer.

The rule suppresses an article's title/alias-only matching sections **when any
section of that article matches an inquiry term in its heading or body**. It
does not suppress title/alias-only matches for an article with no direct
heading/body matches. Removing the rule retains all primary FTS matches in
BM25 order. The 50-result limit is applied after suppression in the baseline,
and to the unsuppressed list in the alternative.

We compared both policies at current title/alias weights 0.5 and at 6, holding
all other behavior fixed. The baseline reproduced every production search hit
and its order across all 30 questions. The comparison is not a proof of general
correctness; the data and labels have already been inspected.

## Results

Suppressing or retaining sections made **no difference to labeled anchor
coverage** at top 3, 12, or 20 in either the 16-case development set or the
six-case non-blind check set, at either weight. For example, at current weights
both policies found 23/28 development anchors in the top three and 7/11 check
anchors; at top 20 both found 26/28 and 11/11 respectively.

| Comparison | Queries with a changed ordered top 3 | Top 12 | Top 20 | Top 50 |
| --- | ---: | ---: | ---: | ---: |
| Current weights, suppression on vs off | 0/30 | 3/30 | 3/30 | 6/30 |
| Boosted weights, suppression on vs off | 2/30 | 6/30 | 9/30 | 16/30 |

Across the 30 inquiries, the numbers of returned sections with **no
heading/body query-term match** were:

| Configuration | Top 3 | Top 12 | Top 20 |
| --- | ---: | ---: | ---: |
| Current weights, suppression on | 0 | 0 | 0 |
| Current weights, suppression off | 0 | 3 | 3 |
| Boosted weights, suppression on | 0 | 1 | 2 |
| Boosted weights, suppression off | 2 | 8 | 17 |

These are aggregate section counts, not distinct articles or judgments of
irrelevance. A title/alias-only match can be relevant despite lacking the
query's words in its body, and some are still allowed under suppression.
Conversely, a body term match does not guarantee relevance.

At current weights, disabling suppression added the title-heading sections of
Pharos Station, the Thieves Guild, and Underdark Station to the top 20 for
R01, R09, and H02 respectively, displacing other sections. No labeled anchor
changed at that cutoff. At boosted weights, the no-suppression alternative
also admitted several Common Dohwar sections into R15's top 20, displacing
three different sections; the counts alone do not establish whether those
individual replacements help or harm an answer.

## Assessment

For these questions, the rule has little impact on the current-weight top
three, but removing it admits more title/alias-only sections into larger pools,
especially when title and alias weights are boosted. We found no measured
anchor-coverage benefit from removing it. This supports **keeping the rule for
now**, not declaring it generally correct: the small, non-independent labels
cannot measure every relevant section, distractor, qualification, or answer.

This comparison is of lexical search, not the final `--two-call` candidate
assembly, which also incorporates exact-name and graph candidates. Test the
local cross-encoder separately before changing application ranking.

## Reproduction

Use the package and exporter inputs described in the
[field-weight report](bm25-field-weights-2026-12-09.md), adding the final
`suppression` argument:

```powershell
python scripts/GraphRetrievalExperiment/bm25_weights.py <package.sqlite> docs/search-experiments/retrieval-evaluation.md docs/search-experiments/coverage-holdout.json <seed-export.jsonl> <user-search-export.jsonl> suppression
```

The detailed output contains setting metadata; treat it accordingly.
