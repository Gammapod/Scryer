# Offline sentence-like chunk probe

## Outcome

Chunk-first selection exposes more exact inquiry tokens in this familiar snapshot,
but also creates conspicuous context and antecedent losses. It is **not a
recommendation to change production**. No selector, model, provider, selection
quality, answer quality or grounding was evaluated. Token counts are an
optimization-aligned diagnostic, not relevance or complete-claim scores.

## Scope and reproducibility

The isolated `experiments/chunk-window` runner uses the same package and 30
non-held-out queries as the [combined probe](combined-window-probe.md):
package SHA-256 `6A0E2CA1FEAE75146174225EA166295690749279B25D499929F0165AC99EDCF8`,
query JSON SHA-256 `7A49583FD04B30DF1E73E2D6E9AEBBEEBE04DBCC11B91B798CF4C8A103ED5AFA`.
The package is an earlier compiled snapshot, not a claim about the present vault.
Each query calls production SQLite search and `TwoCall.Candidates` once. All
four arms use the same 583 candidate instances, order, titles, aliases and
preceding-H1 inputs; each independently invokes production aggregate candidate
projection with `80000 - inquiry.Length`. All 85 non-null projected H1 instances
were identical across arms on this dataset, not necessarily on other datasets.
The experiment changes only hypothetical selector excerpts; in production the
full selected sections remain synthesis inputs subject to existing projection
limits, and H1 handling is unchanged. No production or vault edits or provider
calls were made.

```powershell
dotnet build experiments/chunk-window/chunk-window.csproj
dotnet run --no-build --project experiments/chunk-window -- <package.sqlite> docs/search-experiments/queries.json
```

Assertions run before the JSON output. Output includes full sections, paths and
introductions and can disclose author-facing material; keep it in protected
local storage. Build succeeded with existing NU1903 warnings for
`Microsoft.Bcl.Cryptography` 10.0.2. The probe does not use that warning as a
finding about search.

## Algorithm

Prefix, prior query window and 200-unit prefix-plus-window arms reproduce the
earlier probes. Each arm's excerpt, **including omission marks**, is capped at
500 UTF-16 units; H1 and metadata have separate budgets. See the earlier
[query-window](query-window-probe.md) and combined reports for their details.

For the new arm, split each section *before query matching* at punctuation
followed by whitespace or at line breaks. Include separators in preceding
chunks. Independently of the query, hard-split blocks longer than 478 units
(500 less two 11-unit `[truncated]` marks), without splitting surrogate pairs.
For sections of at most 500 units use the full section. For longer sections,
match the same case-folded exact Unicode letter/number tokens and stopword list
as the previous probe. Greedily add a matching chunk that fits the remaining
rendered budget, maximizing newly covered distinct inquiry tokens, then matching
occurrences, with earliest source position as tie-break. Repeat even when no
new distinct token is added, until no matching chunk fits. Render in source
order, with one `[truncated]` per omitted interval including leading/trailing
omissions; adjacent chunks join without a mark. Chunks do not overlap. If none
match, pass the full section to production projection for its ordinary marked
prefix. Matching a term split by a hard boundary may fail.

This greedy strategy is deterministic, not an optimal knapsack or semantic
ranker. Different matching chunks may be separated by skipped sentences; a
mark signals omission but does not explain missing relations. Authored
`[truncated]` text is indistinguishable visually from a synthetic mark in this
probe. Newline and punctuation boundaries are not sentence/Markdown parsing:
abbreviations, headings, lists, tables, code, links and nested structure can
fragment or attach text misleadingly. Hard-split oversized sentences are not
complete claims. Surrogate safety does not preserve grapheme clusters.

Terms split hyphens (`yuan-ti` becomes two), do not stem or normalize Unicode,
and do not expand aliases or synonyms. Search uses different stemming and
metadata, so a retrieved candidate can have no exact body match; fallback does
not imply no relevant content. Inquiry stopwords include negation; multiple
terms are scored independently without phrase, co-reference, relationship or
polarity understanding. Multiple-term coverage can therefore stitch together
unrelated statements or omit a qualifier even when all words match. Neither
this method nor any excerpt policy repairs missing search candidates.

## Measurements

Counts are per candidate instance, not unique sections; the same section can
repeat across inquiries. Exact-token counts exclude title, aliases and H1.
They use the same vocabulary as the chunk ranking and are not independent
evaluation. Length is UTF-16 units including synthetic marks, not model tokens.

| Measure | Prefix | Prior window | Prefix + window | Chunk-first |
| --- | ---: | ---: | ---: | ---: |
| Sum distinct matching inquiry tokens | 658 | 803 | 783 | 825 |
| Matching token occurrences | 980 | 1,187 | 1,176 | 1,304 |
| Candidates with at least one token | 432 | 491 | 491 | 491 |
| Total projected excerpt units | 246,344 | 245,460 | 231,719 | 180,858 |

Chunk-first had more/tied/fewer distinct tokens in **104/479/0** instances
versus prefix, **21/562/0** versus prior window, and **40/543/0** versus
combined. This is a property of this dataset and proxy, not a guarantee.
Chunk selection was used in 290 instances, with multiple selected chunks in
191; the remaining 293 comprise 233 short sections and 60 longer no-match
fallbacks. No selected chunk was an oversized-block fragment in this corpus;
that does not mean the selected text comprises complete claims. Maximum excerpt
length is 500 units. Shorter output is not proof of lower cost or better performance.

## Targeted manual review

Unblinded review compared full source sections with the four rendered excerpts;
these familiar cases are not an independent or exhaustive annotation. Candidate
numbers use common offer order.

- **R06, candidate 1, Cosmic Cognitive Background:** chunk-first includes the
  later historical-echo qualification and propagation sentence, but omits the
  natural-background versus mortal-made-Aethernet distinction present in the
  prefix and combined arm. “Those thoughts” lacks the immediately preceding
  account of mortal thinking; the living-population setup is also omitted.
  The prior window provides more of that intervening setup but begins
  mid-sentence. The H1 is not assumed to restore missing context.
- **R07, candidate 2, Stolen Hoard:** chunk-first shows sickness symptoms and
  later disposal, unlike combined which omits the sickness explanation; but it
  drops the actual theft and the sentence identifying the treasure as the source
  of the affliction. Prefix shows the theft and symptoms but cuts the source
  explanation. A heading is not a substitute for the missing causal chain.
- **R08, candidate 1, Apotheosis and Revolt:** chunk-first retains the stolen
  theory, lich transformation and explicit negative Fey-attack qualification,
  but omits “It created chaos” while retaining “that chaos”; it shows only the
  first listed means and omits tactical alignment. Prefix retains the chaos
  sentence but cuts the list; prior window shows tactical alignment but loses
  the opening. Combined also omits the list. No arm preserves the whole chain.
- **U03, candidate 2, Consequences:** chunk-first combines threat to elemental
  regions, “Instead, it re-imprinted” without the destruction antecedent, and
  “These civilizations” without their identification. The prior window
  identifies those civilizations, although it loses opening context; combined
  also loses that antecedent. Candidate 3 fits unchanged across arms. Candidate
  4's chunks show combatants and the other-planes qualification but omit the
  opening naming the wars and the intervening perception bullet.
- **U07:** all three candidates are identical across arms: candidate 1's
  yuan-ti mention is a limited theological statement, not a general identity
  account; the other two have no proxy-token matches. This neither proves corpus
  absence nor warrants invention.

These observations concern what is exposed to a hypothetical selector, not
what any selector would choose. Full selected sections, not snippets, would
subsequently be used in synthesis under existing context limits.

## Verification and next decision

Synthetic checks exercise exact/over-budget boundaries, no-match and short
fallback, deterministic output, hyphen tokens, disjoint omission marks,
long-sentence hard splitting and surrogate boundaries, plus prior-arm checks.
They do not validate semantic completeness or all Unicode/Markdown cases.
Before production consideration, use new questions and blinded independent
review against full sections, explicitly rating complete claims, qualifiers,
antecedents, omissions and uncertain/not-applicable cases. Consider
context-preserving chunk grouping rather than optimizing matching counts alone;
any live selector comparison requires separate consent.
