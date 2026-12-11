# Offline grouped search-snippet probe

## Outcome

This is an isolated comparison of a search-result-like title/section offer with
one or up to two fixed, contiguous grouped snippets, not a production proposal.
Two groups expose more of the exact query-token proxy than one on this familiar
dataset, but often sacrifice opening context and can still lose antecedents.
Labels, omission markers, and short fragments make the result less natural to
scan than an ordinary web search result. No human selection task, selector,
model, provider, answer quality or grounding was evaluated.

## Reproduction and scope

The offline runner uses the earlier compiled snapshot, SHA-256
`6A0E2CA1FEAE75146174225EA166295690749279B25D499929F0165AC99EDCF8`,
and `queries.json`, SHA-256
`7A49583FD04B30DF1E73E2D6E9AEBBEEBE04DBCC11B91B798CF4C8A103ED5AFA`.
It is not a claim about the current vault. The same 30 non-held-out inquiries
each invoke SQLite search and `TwoCall.Candidates` once; all arms receive the
same 583 candidate instances in the same order, title, section heading, aliases
and preceding-H1 inputs. Each arm independently uses production candidate
projection with `80000 - inquiry.Length`. All 583 projected H1 values agree,
including 85 non-null instances; this equality is dataset-specific, not a
general guarantee under aggregate budget competition.

```powershell
dotnet build experiments/search-snippets/search-snippets.csproj
dotnet run --no-build --project experiments/search-snippets -- <package.sqlite> docs/search-experiments/queries.json
```

Assertions run before output. JSON includes full source sections, titles,
paths, introductions, excerpts, modes and source offsets; it may disclose
author-facing material. Keep it in protected local storage. The full sections
are retained in the probe output for inspection and represent what would
remain available for subsequent synthesis, subject to the existing synthesis
projection limits; the experiment does not actually select or synthesize.
No vault edits, production changes or live provider calls were made.

## Policy

For sections longer than 500 UTF-16 units, segment **before query matching**:
split at punctuation followed by whitespace or line breaks, retaining
separators in the preceding piece. Hard-split pieces longer than 230 UTF-16
units at surrogate-safe boundaries. Pack consecutive non-fragment pieces into
maximal consecutive groups of at most 230 units. This fixed cap is one
exploratory choice, not an optimized or language-aware sentence size. A
hard-split piece is a fragment, not necessarily a sentence or complete claim.
Groups partition the source without overlap; matching never assembles
individual sentences across their group boundaries.

Select at most one or two groups respectively. Enumerate all eligible single
groups or pairs in source order, requiring each selected group to contain an
exact inquiry token and the complete rendering to fit 500 UTF-16 units.
Maximize distinct matched tokens, then occurrences; iteration order breaks ties
in favor of the earliest single or pair. Both arms can select only one group;
the two-group arm need not use two. Short sections are returned whole without
labels. Longer sections without an eligible match use the ordinary projected
prefix. Render each selected group with `[chunk 1] ` or `[chunk 2] ` and insert
`[truncated]` for every omitted source interval, including leading and trailing
omissions. Adjacent groups have separate labels but no omission mark.
Labels and omission marks count toward the same 500-unit excerpt budget as the
baseline prefix. H1 and metadata use their existing separate limits.
JSON `Start`/`End` are zero-based, end-exclusive UTF-16 source offsets. A
fallback has no snippet boundaries; production projection makes the prefix.
Projected fields could be additionally truncated by aggregate budgets on other
data, so source offsets identify the selected input groups, not necessarily
the surviving final output in every possible run.

This approximates search-result presentation with existing title, section and
snippets, not Google's ranking, interface or semantic relevance. The labels
and marks are mechanically explicit, but run directly into neighboring text
and can interrupt even adjacent prose; authored marker-like text is visually
ambiguous. A future UI could visually separate groups, but that was not tested.
Regex boundaries are not Markdown or linguistic parsing: headings, bullets,
abbreviations, code, links and tables can attach to unrelated text or split
claims. Surrogate safety does not preserve grapheme clusters. The fixed size,
two-label overhead, requiring each group to match, and deterministic tie-break
can waste budget or exclude important nonmatching context. Two nonadjacent
groups may suggest a connection despite the omission marker.

Matching uses the earlier probe's case-folded exact Unicode letter/number
tokens and stopwords, without stemming, Unicode normalization, synonym or
alias expansion. Hyphens split words; negation can be excluded. Search itself
uses different matching. A no-match fallback is not proof of irrelevance.
Excerpts cannot repair missed retrieval candidates.

## Proxy measurements

Per candidate instance, not unique section. The lexical proxy excludes title,
aliases and H1, and counts tokens in projected excerpt text, including any
marker text that happens to match. It is closely aligned with the selection
objective and is neither an independent relevance assessment nor a measure of
claims, human usability or model performance. Lengths include labels and
omission marks, in UTF-16 units, not model tokens.

| Measure | Prefix | One group | Up to two groups |
| --- | ---: | ---: | ---: |
| Sum distinct inquiry tokens | 658 | 720 | 817 |
| Matching occurrences | 980 | 968 | 1,183 |
| Candidates with at least one token | 432 | 491 | 491 |
| Total excerpt units | 246,344 | 161,418 | 194,571 |
| Maximum excerpt units | 500 | 500 | 500 |

One group has more/tied/fewer distinct tokens than prefix in **74/474/35**
instances; two versus prefix in **104/476/3**, and two versus one in
**92/491/0**. This last non-decrease follows from including every eligible
one-group choice in the two-group search, barring further projection effects.
Each group arm has 233 whole short sections, 60 long no-match fallbacks and
290 group-selected instances. Of the latter, the two-group arm uses two groups
in 182 and one in 108. Selected hard-split fragments occur in 5 one-group and
7 two-group instances. These are not counts of incomplete claims: ordinary
groups also lose context. Shorter output does not prove lower model cost.
The previous greedy individual-sentence arm reported 825 distinct and 1,304
occurrences; differences reflect a different policy and presentation, not
independent quality measurements.

## Targeted manual review

Unblinded inspection compared full sections and all three current excerpts
against the earlier [individual-chunk](chunk-window-probe.md) and
[combined](combined-window-probe.md) observations. These familiar cases are
neither representative nor an independent annotation. Candidate numbers are
the shared offer order.

- **R06 candidate 1, Cosmic Cognitive Background:** one group only gives the
  historical-echo qualification. Two groups also provide propagation and the
  living-population setup, but “those thoughts” loses the preceding description
  of mortal thinking, and both omit the natural background versus mortal-made
  Aethernet distinction retained by prefix. Unlike the prior greedy result,
  two groups retain the living-population setup. They are adjacent but a label
  interrupts the flow; the H1 is not assumed to repair omitted context.
- **R07 candidate 2, Stolen Hoard:** one group shows the theft but no sickness.
  Two show theft and sickness symptoms, but skip the intervening motivation
  and omit the explicit sentence identifying the treasure as the source of
  affliction, as did the prior greedy arm. Prefix includes theft and symptoms
  but cuts that causal explanation; the previous combined arm omitted the
  sickness explanation altogether. Two matching chunks do not preserve the
  entire causal chain.
- **R08 candidate 1, Apotheosis and Revolt:** one group contains the attack's
  negative qualification and its creation of chaos but loses the stolen
  theory and lich transformation. Two also retain the exploitation of chaos
  and first two revolt means, but omit the third tactical-alignment bullet
  and opening transformation. Prior greedy retained the transformation and
  qualification but lost the chaos antecedent and showed only the first
  listed means; prefix includes the opening and chaos but cuts the list.
- **U03 candidate 2, Consequences:** one group starts “These civilizations”
  without their identification. Two also show the star's core but still omit
  the civilization antecedent and the battle/rebirth opening; these separate
  snippets are far apart. The earlier greedy arm instead showed elemental
  threat and an orphaned re-imprinting sentence, also with orphaned
  civilizations. Candidate 3 fits unchanged in all arms; candidate 4's two
  groups retain combatants, perception and the other-planes qualification,
  but omit the opening that names the wars. No external-canon comparison is
  established.
- **U07:** all three offers are unchanged across arms. The first mentions
  yuan-ti in a limited theological passage, not a general identity account;
  the other two lack proxy matches. This does not prove corpus absence or
  justify invention.

The excerpts are potentially useful evidence for a human or hypothetical
selector, not observations of what anyone would select. These examples show
that grouped contiguous material can improve local readability relative to
scattered sentences while still producing orphaned references, irrelevant
groupmates, long omissions and loss of critical framing.

## Verification and next decision

The runner's synthetic assertions cover short and 500-unit sections, a
501-unit no-match fallback, punctuation, Markdown lines, Unicode surrogate
boundaries, long-sentence splitting, hyphen tokens, duplicate tie-breaking,
determinism, one/two limits, 500-unit bounds, partition/non-overlap and exact
rendering with explicit omission and group boundaries. They do not establish
semantic completeness, grapheme safety or full Markdown handling. Build
succeeded with existing NU1903 warnings for `Microsoft.Bcl.Cryptography`
10.0.2.

The most useful next step is a blinded human selection exercise on new
questions, using full sections as reference and explicitly rating context,
qualifications, uncertainty and natural scanability; compare presentation
overhead and allow “insufficient” judgments. This would test usability, not
model performance. Any live selector evaluation requires separate consent.
