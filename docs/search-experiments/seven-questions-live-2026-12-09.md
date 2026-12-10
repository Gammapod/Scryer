# Seven user questions: live ChatGPT comparison

## Scope and setup

On 2026-12-09, with the user's authorization, the seven [user-authored questions](user-questions-2026-12-09.json) were evaluated with the configured ChatGPT model `gpt-5.6-luna`. The package was the same one used for the [offline retrieval run](user-question-retrieval-2026-12-09.md), SHA-256 `6a0e2ca1feae75146174225ea166295690749279b25d499929f0165ac99edcf8`; its local `Contents` snapshot is not fully identified by Git HEAD.

A temporary harness called the actual `ScryLookup`, selected ChatGPT composer and, for U01, `Speculation`. It used four per-question variants: default iterative scry, iterative with aliases, one-call, and one-call with aliases. Each ran once in a fresh context. For each accepted U01 scry, an undirected `speculate` used that scry's answer and actual evidence, without a fresh search.

The harness bypassed the interactive shell and did not exercise accumulated session state, color, automatic speculation/apocrypha, or parser routing. These questions and candidate sources had already been inspected; they are not a blind test. One output per variant is insufficient to measure model variability. The review below is a targeted human inspection against the [evidence review](user-question-evidence-review.md), not an exhaustive claim-by-claim audit or proof of disclosure safety.

## Calls and latency

| Factual variant | Accepted entries | Scry model calls attempted | Mean elapsed, all seven |
| --- | ---: | ---: | ---: |
| Default iterative | 6/7 | 17 | 12.8 s |
| Iterative + alias | 6/7 | 14 | 9.0 s |
| One-call | 7/7 | 7 | 5.7 s |
| One-call + alias | 7/7 | 7 | 5.5 s |

Both iterative U07 attempts returned “No suitable starting material was selected”; that is an empty selection, not a provider error or validated entry. Both one-call variants generated entries. All four U01 speculation calls completed. The total was **49 selection/composition/speculation model calls**; model-catalog checks and possible credential refresh HTTP requests are additional. No token or monetary usage data was captured. “Accepted” means runtime entry validation succeeded, not that the answer is grounded or correct. Means include the quick empty selections, do not include subsequent speculation, and are not controlled provider-performance benchmarks.

For the six questions with accepted entries in every variant, mean elapsed times
were 14.5 s default, 10.2 s iterative + alias, 5.9 s one-call, and 5.7 s
one-call + alias. Each variant still ran only once per question.

## Answer and evidence review

| Case | Observations across the four variants |
| --- | --- |
| U01 — Trust | Both one-call variants received the theft, founding and transformation sections. They described the chain and qualified the causal connection, broadly matching the user's factual-scry expectation. The default iterative answer, despite receiving the founding section and full theft article, incorrectly said the evidence did not establish that the Trust received the stolen hoard. The alias iterative run did not select the founding section and omitted that connection. |
| U01 — speculate | All four outputs remained cautious and none stated the user's desired “most likely, yes.” One-call-plus-alias described a plausible indirect influence, but also asserted that institutional overextension was the stronger explanation. These are one-off outputs, not a reliable estimate of speculation behavior or a decision about canon. |
| U02 — weird Orr | Both iterative variants presented the Far Realms account of a closed cosmology as fact without its article's introductory **exploratory-hypothesis** qualifier. One-call variants used the top-three excerpts instead, discussing the soul cycle and Dohwar; they did not make that particular unsupported certainty claim. Whether those broad answers are helpful to a newcomer requires user review. |
| U03 — elementals | Default iterative and both one-call variants distinguished Ethereal soul formation from material imprinting in Fornax. The iterative alias variant omitted that distinction and suggested an unsupported possibility that elemental planes could be a later belief. This is not evidence that alias metadata caused the omission; selection and model output also differed. |
| U04 — fire | All four answers stayed within Orr's elemental framework and did not assert a contrary real-world chemical model. Completeness and tone remain subjective; this single run does not prove compliance. |
| U05 — water | All four responses altered the source's glyph notation. The first molecular section states ocean water as `▽₂₀△̶ₙ▽̶ₘ` (variable subscript **n** and **m**); responses substituted numeric subscripts such as `₉` and `₈`, and some also altered triangle shapes or combining marks. The source's holy-water expression `▽↑ₙ` was likewise corrupted in responses that quoted it. Several answers acknowledged the missing pure-water formula, but the quoted examples were materially wrong. |
| U06 — breathing | Neither iterative variant included the Astral breathing section; both asserted that breathing in space requires life support, overgeneralizing beyond the supplied evidence and missing the plane distinction. The alias variant also called deep space “airless,” which its supplied excerpt did not explicitly establish. Both one-call answers acknowledged insufficient evidence instead; neither answered the Astral part because the relevant passage was not in its top-three evidence. |
| U07 — yuan-ti | Iterative selection chose zero starting sections in both runs and produced no entry. Both one-call responses appropriately said the evidence did not identify who the yuan-ti are, but then repeated details from the Far Realms section as if settled, without the article's introductory exploratory qualifier, which was not supplied. Do not interpret their accepted entries as fully grounded. |

The default U01 answer included numeric evidence references in its text despite the prompt requesting otherwise. This is an observed prompt-compliance failure, not a deterministic citation feature. The model's `sufficient_evidence` assessment was also not a reliable quality measure in these examples: it was `true` for several answers with the problems above.

## Decision input

- **Do not switch the default to one-call or enable aliases by default based on this run.** One-call was quicker and conservative on U06, but missed available context and propagated missing qualifications; aliases showed no isolated benefit on these questions. They remain explicit experiments.
- **Develop parent-context and qualification preservation first.** U02 and U07 demonstrate that splitting a child passage from an exploratory introduction can materially change an answer. A solution must be bounded, provenance-aware, and tested against synthetic documents; not every parent paragraph necessarily qualifies every child.
- **Investigate exact transcription separately.** U05 shows even fully retrieved text can be corrupted in synthesis. Prompting alone cannot establish exact Unicode preservation; test application-controlled quotation or other validated representations before adopting one. Do not silently normalize fictional symbols.
- **Continue entity/section selection and graph-source research with care.** U01 and U03 show that aggressive entity promotion can displace a more useful specific section. Previously tested generic graph-slot and word-coverage heuristics are not ready for the default. Distinguishing duplicate labels with bounded snippets is a candidate for an isolated selection experiment, not yet a proven improvement.
- **Retire the specific simplistic rules, not whole approaches:** do not promote the tested unconditional graph slot, incidental-word coverage scoring, or blanket removal of `will/go/to` as default search. These rules produced regressions or only narrow gains; query-aware graph retrieval and better entity identification remain open.
- **Keep current factual-versus-speculation boundaries.** The Trust outputs did not meet the user's desired speculative “most likely” direction, but a prompt change needs a separate, consented experiment rather than promoting a model judgment to a setting fact.

The full generated answers, evidence and detailed research traces are retained only in local OpenCode temp file `user-live-comparison-20261209.jsonl`. They contain setting data and should be handled as sensitive; they are not a durable benchmark archive.
