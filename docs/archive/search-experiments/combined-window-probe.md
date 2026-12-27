# Offline prefix + sentence-window probe

## Outcome

The combined excerpt is a useful tradeoff to investigate, **not a recommended
replacement**. On the same 583 candidate instances for the same 30 familiar
questions, it sometimes preserves an opening and a later qualification together
that neither previous arm shows together. It also loses context, including
antecedents and complete tactical details. Sentence-like boundaries are not
semantic boundaries. No model, selector, or provider was evaluated; the lexical
counts below are not selection relevance or answer quality.

## Method

Reused the exact package and query set of [the previous probe](query-window-probe.md):
package SHA-256 `6A0E2CA1FEAE75146174225EA166295690749279B25D499929F0165AC99EDCF8`,
query JSON SHA-256 `7A49583FD04B30DF1E73E2D6E9AEBBEEBE04DBCC11B91B798CF4C8A103ED5AFA`.
The package is the earlier compiled snapshot, not a claim about today's vault.
Search and `TwoCall.Candidates` run once per inquiry; all arms use those same
hits, order, aliases, preceding-H1 context and independent production aggregate
budget projection. Each excerpt, including omission markers, has at most 500
UTF-16 units; H1, title and aliases are separately budgeted, as in the previous
probe. All 85 non-null projected introductions were identical across all arms.
This does not guarantee equality for a different dataset or aggregate budget.

The prefix and prior window are unchanged from the previous probe. The third
arm reserves up to 200 units for the prefix: it ends at the latest punctuation
plus whitespace or newline boundary within 200, or cuts at 200 if none exists.
It then chooses a later boundary-started span fitting the remaining budget
after reserving two `[truncated]` markers. It maximizes distinct exact inquiry
tokens, then occurrences, breaking ties by earliest start. It prefers the
longest sequence of whole *sentence-like blocks* fitting from each start; if
the first block is too long, it takes a bounded fragment. If no later token
matches, production prefix projection is used. Contiguous spans are joined
without a marker; omitted intervals are marked. This fixed 200-unit split is
one exploratory choice, not a tuned optimum; conservative marker reservation
can leave unused space.

Boundaries are regex approximations, not sentence or Markdown parsing.
Headings, abbreviations, lists, links, code, punctuation and line breaks can
produce fragments, orphaned list labels or missing antecedents even when the
algorithm reports no oversized-block fallback. Prefix cuts can also be
mid-sentence, and UTF-16 surrogate-safe cuts do not preserve grapheme clusters.
The original window can begin or end mid-sentence. Neither method guarantees
complete claims, qualifiers or coherent context.

Run from the repository root after an offline build:

```powershell
dotnet build experiments/combined-window/combined-window.csproj
dotnet run --no-build --project experiments/combined-window -- <package.sqlite> docs/search-experiments/queries.json
```

Synthetic assertions run first, including short/no-match fallback, late
hyphenated terms, determinism, Markdown lines, oversized sentence fragment,
500-unit bounds and surrogate boundaries. Output contains sensitive raw
excerpts, introductions and paths; redirect only to protected local storage.
No provider calls, canon edits or production changes were made.

## Measurements

Candidate instances, not unique sections; repeated candidates count repeatedly.
The exact-token proxy uses the prior probe's stop words and case-folding,
without stemming or Unicode normalization. It excludes titles, H1 and aliases;
hyphens split tokens, and negation may be discarded. The algorithms optimize
closely related lexical counts, so these are not independent relevance scores.

| Measure | Prefix | Prior window | Combined |
| --- | ---: | ---: | ---: |
| Sum distinct inquiry tokens per candidate | 658 | 803 | 783 |
| Matching token occurrences | 980 | 1,187 | 1,176 |
| Candidates with at least one token | 432 | 491 | 491 |
| Total projected excerpt units | 246,344 | 245,460 | 231,719 |

Combined had more distinct matching tokens than prefix in 90 instances, tied
in 485, fewer in 8; versus prior window, more in 6, tied in 552, fewer in 25.
It used its combined construction in 269 instances. No selected span used the
explicit oversized-block fallback in this corpus; **this is not a count of
complete sentences or claims**. The output maximum was 500 units. Shorter total
length is not a token-cost or model-performance estimate.

## Manual review of targeted examples

These are unblinded observations on previously inspected, non-held-out cases,
not an independent annotation of all 583 candidates or a completeness rate.
Candidate numbers refer to the common offer order.

- **R06, candidate 1, Cosmic Cognitive Background:** prefix includes the
  distinction between natural background and mortal-made Aethernet but cuts
  before the historical-record qualification. Prior window contains the
  qualification but begins mid-sentence and loses that opening distinction.
  Combined includes the complete opening distinction and the later sentences
  that historical echoes do not persist and searches reflect current belief.
  It omits the intervening explanation of thought echoes and their propagation;
  the H1 is not assumed to restore it.
- **R08, candidate 1, Apotheosis and Revolt:** combined retains the opening
  sentence about stolen research and lich transformation and the explicit
  qualification that the Fey attack did not aim to free the Gith, but stops
  after “She organized a revolt by:” and omits the listed means, including
  tactical alignment. Prior window exposes the alignment and qualification
  but loses the research/lich opening; prefix retains the opening and
  qualification but cuts into the list. A complete sentence or negation alone
  is not the complete causal chain.
- **U03, candidate 2, Consequences:** combined keeps the first battle
  description and later sentences about return to the star, but starts that
  later passage with “These civilizations” after omitting its antecedent.
  Prior window includes the encounter that identifies them but loses the
  opening; prefix instead includes rebirth and early setup. Candidate 3 fits
  unchanged in all arms and gives the local Fornax/elemental-core context.
  Candidate 4's combined opening retains the wars and combatants, but omits
  the later reference to other planes visible in the prior window. None of
  this establishes a comparison with external D&D canon.
- **U07:** all three candidates are identical across arms. Candidate 1 fits
  and mentions yuan-ti worship in a theological passage; that is not a
  general identity account. The two other candidates do not match the proxy
  tokens. This does not prove absence elsewhere or justify an invented answer.
- **R07, candidate 2, Stolen Hoard:** prefix shows the theft and begins the
  dragon-sickness account; combined jumps from the theft to disposal of the
  hoard, omitting the explanation of the sickness and why relief was sought.
  This is a concrete loss even though the later sentence is complete.

These observations distinguish evidence potentially useful to a selector from
actual selection: a selector might select a different offer, and full selected
sections subsequently go to synthesis. No causal effect on model behavior is
established. Retrieval misses remain outside all three arms.

## Next decision

Before considering production, use new questions and blinded independent
review against full source sections to assess selection-relevant complete
claims, qualifications, antecedents and displaced context, with explicit
uncertain/not-applicable labels. Compare alternative budget splits and
boundary handling; separately obtain consent for any live selector experiment.
