# BM25 title and alias weight comparison

## Method

Offline comparison against the frozen v5 seven-question package, SHA-256
`6a0e2ca1feae75146174225ea166295690749279b25d499929f0165ac99edcf8`.
No provider calls, vault edits, model reranker, or production search changes.
The 16 development questions and six non-blind check questions use the existing
28 and 11 reviewed labeled body-section anchors respectively. The seven user
questions and V01 are additional unlabeled diagnostics; these questions have all
been inspected in previous experiments and are not an untouched holdout.

The Python probe reproduces production's token construction, FTS query,
per-article section suppression, ordering and 50-hit limit. Its baseline was
checked against **every returned section ID in order for all 30 queries**, using
the actual C# search exporter on the same package. This is a parity check for
these inquiries, not proof of equivalence for arbitrary Unicode or ties.
Identical headings are distinguished with package-local section IDs.

Only title and alias weights were changed, together. Heading stays at 8, body at
3, frontmatter at 0.1; the primary query does not match frontmatter. Profiles:
baseline 0.5/0.5, medium 4/4, near-heading 6/6, equal-heading 8/8.
FTS5 weights are ranking parameters, not relevance probabilities.

## Results

Entries show labeled body anchors found / total, followed by cases containing
all labeled anchors / cases. Alternate evidence is not credited.

| Set | Title/alias | Top 3 | Top 12 | Top 20 |
| --- | ---: | --- | --- | --- |
| Development (16) | 0.5 | 23/28; 12/16 | 25/28; 14/16 | 26/28; 15/16 |
| | 4 | 23/28; 12/16 | 26/28; 15/16 | 26/28; 15/16 |
| | 6 | 23/28; 12/16 | 26/28; 15/16 | 27/28; 15/16 |
| | 8 | 23/28; 12/16 | 25/28; 14/16 | 27/28; 15/16 |
| Check (6) | 0.5 | 7/11; 3/6 | 10/11; 5/6 | 11/11; 6/6 |
| | 4 | 7/11; 3/6 | 9/11; 5/6 | 11/11; 6/6 |
| | 6 | 7/11; 3/6 | 9/11; 5/6 | 11/11; 6/6 |
| | 8 | 7/11; 3/6 | 9/11; 5/6 | 11/11; 6/6 |

Across all 30 queries, the ordered top three changed for 7, 7, and 8 cases at
weights 4, 6, and 8 respectively. The actual set of three changed for 5, 5,
and 6 cases. Among the seven user questions, only U05 changed its top-three
set: `Molecular Physics / Overview` was replaced by `Mortal Chemistry`; the
two differently bodied sections named `Sample Molecular Sequences` remained.
This observation is not a relevance or answer-quality judgment.

Top-12 and top-20 lexical rankings are useful diagnostics, but they are **not**
the exact `--two-call` candidate pool: that workflow also adds exact-name and
graph candidates and fills remaining slots. No end-to-end selection or answers
were evaluated here. Anchor recall does not measure distractors, alternate
support, retrieval precision, latency, or grounding.

## Interpretation

Boosting title and alias weights did not improve aggregate top-three labeled
coverage in either set. It moved a small number of anchors in both directions at
larger cutoffs. The experiment does not justify a new default weight, nor show
that title weighting is useless: title and alias boosts were tied together, the
suppression rule remained fixed, and the evaluation set is small and familiar.
Investigate article-identification and suppression separately before tuning more
weights. A local cross-encoder should be tested as a separate ranking experiment.

## Reproduction

Generate the existing C# exporter output for the 16 seed questions, V01, and six
check questions against the same package:

```powershell
dotnet run --project scripts/GraphRetrievalExperiment -- <package.sqlite> docs/search-experiments/retrieval-evaluation.md docs/search-experiments/coverage-holdout.json | Set-Content -Encoding utf8 <seed-export.jsonl>
python scripts/GraphRetrievalExperiment/bm25_weights.py <package.sqlite> docs/search-experiments/retrieval-evaluation.md docs/search-experiments/coverage-holdout.json <seed-export.jsonl> <user-search-export.jsonl>
```

The user export is the previously generated `user-eval-search-v2-20261209.jsonl`
in local OpenCode temporary storage. Exports and detailed output contain setting
metadata; they are not access-controlled. Package identities and question
sets must match, or baseline parity aborts.
