# Offline query-window probe

## Outcome

On the same production candidate pools for all 30 shared, non-held-out inquiries,
a deterministic query-aware window exposed more distinct exact inquiry tokens in
91 of 583 candidates, tied in 492, and lost in none. This is an intentionally
optimistic lexical proxy: the algorithm optimizes the same tokens it is measured
on. It does **not** establish relevance, selector behavior, answer quality,
grounding, or preservation of qualifications. The manual examples show useful
later context and material loss. Do not replace the prefix on this evidence.

## Snapshot and method

- Code HEAD `bbe1a0c2d0456c90ad50310a55d84b3dd586df13`; experiment files are
  separate from production. Query JSON SHA-256
  `7A49583FD04B30DF1E73E2D6E9AEBBEEBE04DBCC11B91B798CF4C8A103ED5AFA`.
- Reused the local v5 package from [the earlier retrieval run](retrieval-2026-12-10.md),
  SHA-256 `6A0E2CA1FEAE75146174225EA166295690749279B25D499929F0165AC99EDCF8`.
  That report records its 438-file corpus fingerprint
  `EB7BC0EADA8D5F1C54E3AA984E34F6003957D60AA81DA13A56091860A1A9AE27`.
  This identifies the **earlier compiled snapshot**, not necessarily today's
  working-tree vault; no rebuild or current-corpus equivalence is claimed.
- For each exact question, use `SqliteKnowledgeSearch.Search`, then
  `TwoCall.Candidates` once; both arms use those same hits and ordering.
  Construct offers as `ScryLookup` does, including the SQLite preceding-H1
  context and aliases, then invoke the production `ScryContext.Candidates`
  budget projection with `80000 - inquiry.Length`. The baseline passes the
  full section to this projection, which supplies the 500-UTF-16-unit marked
  prefix; this is not the unmarked `TwoCall.Excerpt` helper.
- The probe window splits Unicode letter/number tokens, folds case, removes a
  fixed English question/common-word list and one-character tokens, and uses
  exact tokens without stemming. It scans sentence-like starts (punctuation plus
  whitespace, or line breaks) **and** positions 160 UTF-16 units before hits.
  Within a maximum 500-unit excerpt including `[truncated]` omission markers,
  it maximizes distinct tokens, then occurrences, then chooses earliest start.
  Short sections are unchanged; long sections without a match use the normal
  prefix. A shifted span is not guaranteed to start or end at a sentence
  boundary; the hit-centered candidates can start mid-sentence. Newlines
  approximate Markdown blocks, not a Markdown parser; abbreviations, tables,
  code, links and list structure can break sentence interpretation. Cuts avoid
  splitting UTF-16 surrogate pairs, not grapheme clusters.
- Both arms retain H1 context rather than replacing it. All 85 non-null
  projected introduction instances were identical across arms; this does not
  imply the introduction covers missing section context. The probe applies the
  aggregate budget independently in each arm, so competing field sizes may
  affect other fields in other datasets.

The disposable runner is `experiments/query-window`. After an offline build,
run `dotnet run --no-build --project experiments/query-window -- <package.sqlite> docs/search-experiments/queries.json`.
Synthetic assertions run first and cover short sections, no-match fallback,
hyphen tokens, Markdown lines, no stemming, determinism, end bounds and a
surrogate boundary. The runner outputs per-candidate excerpts, introductions
and paths: redirect only to protected local storage, not the repository.
Build diagnostics can precede JSON; `--no-build` avoids those diagnostics in
the captured output. No provider or model was called, no canon edited, and no
production behavior changed.

## Measurements

Counts are over candidate instances, not unique sections; the same section can
appear for several inquiries. Terms count only excerpt text, not titles,
aliases or introductions. The proxy removes common inquiry words, including
negation and some broad verbs; meaningful concepts and false premises can
therefore be missed. Hyphenated `yuan-ti` counts as two tokens (`yuan`, `ti`),
which may inflate its apparent coverage. Exact matching differs from search's
Porter stemming and does not normalize Unicode; it can miss inflections,
equivalent names, diacritics and paraphrases. These are token matches, not
claims of semantic coverage.

| Measure | Prefix | Window |
| --- | ---: | ---: |
| Sum of distinct matching tokens per candidate | 658 | 803 |
| Matching token occurrences | 980 | 1,187 |
| Candidates with at least one matching token | 432 | 491 |
| Total projected excerpt length, UTF-16 units | 246,344 | 245,460 |

All 30 inquiries produced candidates: 583 total. Windows shifted off the start
in 114 instances. Of 293 fallback instances, 233 sections already fit and 60
long sections had no exact query-token match. The remaining non-fallback
windows include those whose best start was zero. Occurrence counts increased
in 111 candidates and tied in 472; no decreases were observed on this set.
Window projected lengths ranged from 12 to 500 units. Of shifted windows, 23
reached the section end without a trailing omission marker; the rest omitted
some trailing text. Prefixes and windows may both stop mid-sentence.

## Manual inspection

- **U07, yuan-ti:** three candidates; the first, Far Realms “7. Theology
  Without Agency,” already fits entirely in the prefix and contains the
  hyphenated mention. Both arms are identical. It discusses worship in a
  theological context, not a general account of who yuan-ti are; the other
  two candidates do not match the proxy tokens. This does not establish corpus
  absence or justify inventing an identity.
- **U03, elementals/Fornax:** the third candidate, Fornax World “Overview,”
  fits in both arms and describes the world as cradle and the origin of
  elemental cores. The second candidate, Primordial Wars “Consequences,” shifts
  far into the section to a passage about lost elementals returning to their
  star, displacing the opening on battle and rebirth. Candidate four shifts
  into the section and retains the combatants' origin while showing mention
  of other planes, but begins mid-sentence and loses the setup about the wars.
  Neither exact matches nor these excerpts establish a comparison to outside
  D&D canon.
- **R06, cognitive background:** the first candidate's window reveals the
  important later qualification that historical echoes do not persist and
  searches reflect current belief, which the prefix cuts off. But it starts
  mid-sentence and displaces the earlier distinction between the natural
  background and the mortal-made Aethernet. The adjacent Scryers candidate
  includes that distinction, but a selector might not select it; no model was
  run. The H1 context is not assumed to repair the omission.
- **R08, revolt:** the first candidate's shifted window retains the explicit
  qualification that the Fey attack did not aim to free the Gith and exposes
  the tactical alignment, but displaces the opening's account of stolen
  necromantic theory and lich transformation. More matched words or occurrences
  would not guarantee the causal chain is preserved.

These examples are targeted inspection, not independent annotation or an
exhaustive audit. Retrieval misses remain misses regardless of excerpt policy;
the probe does not change search or candidate selection. An informative next
step is a blinded, independently reviewed comparison on new inquiries that
scores complete claims, qualifications and displaced context, including a
prefix-plus-window budget tradeoff; any live selector comparison separately
requires explicit consent. The current heuristic is exploratory, not a
proposed production implementation.

## Sensitivity

The package and runner output may contain author-facing setting text, names,
paths, inquiries and introductions. They are not access-filtered; do not share
raw output or package without review. This report intentionally summarizes
examples rather than reproducing source passages.
