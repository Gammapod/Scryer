# Single-call and iterative retrieval experiment

## Setup

On 2026-12-08, the 16 questions in [`retrieval-evaluation.md`](retrieval-evaluation.md) were run against the same freshly compiled package identified in [`retrieval-baseline.md`](retrieval-baseline.md), using the configured ChatGPT model `gpt-5.6-luna`. A temporary local harness called the existing Scryer provider implementation; it did not alter the application. It ran each question independently, without session history, color, automatic speculation, or apocrypha.

- **Top three:** send the existing search's first three section bodies to the existing edge-walk composer in one decision, with no relationship offers. No model selection or graph traversal. This is a test adaptation of the edge-walk protocol, not a new dedicated synthesis prompt.
- **Iterative:** run `ScryLookup.LookupOutcome`, including the current model start selection, bounded edge walk, and application entry validation.

The two paths therefore differ in selection, available graph research, and validation. The top-three harness checked that the model returned an entry rather than a handle; it did **not** apply the full production entry validator. An empty list of offers does not prevent the existing prompt from requesting a handle. Each question and mode was run once, so model variability is not measured.

## Observations

| Measure | Top three | Iterative |
| --- | ---: | ---: |
| Valid entry returned | 14/16 | 15/16 |
| Selection/decision calls attempted, all cases | 16 | 37 |
| Mean elapsed time, 14 cases with valid entries in both modes | 5.4 s | 9.7 s |
| Median elapsed time, same 14 paired cases | 5.4 s | 9.1 s |
| Selection/decision calls, same 14 paired cases | 14 | 30 |

Call counts are application-level model selection and decision calls, not all HTTP requests: `ChatGptSavedComposer` also checks the model catalog and may refresh credentials. The pilot and an unintended extra `quit` inquiry were outside the table. Timings include local execution and provider overhead. The current stream reader does not expose token usage; neither token cost nor monetary cost was measured.

A manual, criterion-focused review of the **14 paired valid answers** found:

- R01 was conditional in both modes: neither could verify the Lighthouse Port alias from the supplied body evidence. Search had used metadata that the composer did not receive.
- R07's top-three answer accurately described the founding but said it lacked evidence of what the Trust became. Iterative selection included `The Trust Transformed` and answered that part.
- R13's top-three answer met the stated answer criteria even though one labeled section was absent: the supplied Aethernet section provided equivalent support. This illustrates why exact-section recall is not the same as answer coverage.
- R14's answers in both modes treated the terms as broadly synonymous and did not surface the labeled tension between the glossary and the Aethernet article. Both models nevertheless reported sufficient evidence. This is an important counterexample to treating that assessment as a calibrated confidence score.
- The other ten paired answers substantially met the stated minimum criteria on a brief review. This is not an exhaustive claim-by-claim grounding audit.

The iterative R09 answer correctly described Guild membership and governance but could not verify the frontmatter-only alias. Its top-three attempt failed with an invalid provider response. For R15 the top-three model returned a handle despite no offers, so no answer was accepted; the iterative run also failed with an invalid provider response after four model calls. Error messages did not establish the underlying cause of the invalid responses. R15's evidence only establishes local insufficiency, not that the requested name is absent throughout the corpus.

These results are exploratory: the set is small and not held out, and one answer per case is insufficient for a reliable quality comparison. The higher valid-entry rate in the iterative path is not a controlled test of validation or reliability because the protocols differ.

## Offline relationship-source expansion

A separate, deliberately simple candidate-generation probe used the same search results, without provider calls:

1. Retain the top 10 lexical sections.
2. For the distinct articles in the top three, inspect incident authored semantic relationships in compiled relationship order. Add their cited source sections when the source has an exact, resolvable heading; deduplicate and stop at 20 candidates.
3. Fill remaining slots with lexical results in rank order.

This is a fixed **20-section candidate budget**, not a three-section synthesis budget. It does not follow wiki links, select endpoint articles, use relationship relevance, or include sources without headings. On the exact labeled body-section measure, it found **26/28 sections and all labeled sections for 15/16 cases**, identical to the ordinary top-20 baseline. R14's two missing Aethernet sections remained absent. R16's second labeled section moved from lexical rank 13 to candidate position 11. No equivalent passages or precision judgment were included in this offline score.

This probe does **not** establish that graph retrieval cannot help: it tests only one simple rule, and source sections already in lexical results can consume no extra slot. It also does not show that the added candidates are relevant or improve synthesis. A useful next experiment would test query-aware entity and graph expansion against a broader held-out set, while separately evaluating a purpose-built one-call synthesis protocol that cannot request nonexistent handles.

The detailed generated answers and evidence were retained in the local temporary run file `scryer-eval-live.jsonl` under the OpenCode temp directory. They may contain setting text and should be handled accordingly; temporary files are not a durable benchmark archive.
