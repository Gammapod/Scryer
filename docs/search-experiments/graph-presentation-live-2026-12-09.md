# Flat versus graph two-call selection: initial live comparison

## Setup

With the user's authorization, on 2026-12-09 the seven [user-authored questions](user-questions-2026-12-09.json) were run once each through flat `--two-call` selection and once through `--two-call --graph-view`, using ChatGPT model `gpt-5.6-luna`. Both used the same frozen v5 package as the [earlier seven-question run](user-question-retrieval-2026-12-09.md), SHA-256 `6a0e2ca1feae75146174225ea166295690749279b25d499929f0165ac99edcf8`, and the current uncommitted two-call implementation. Aliases were off.

The harness called the actual `ScryLookup` and provider composer directly in fresh contexts, without the interactive shell, color, speculation, or apocrypha. It alternated which presentation ran first across questions. The same candidate handles, labels, excerpts, and introduction excerpts were verified per pair by hashing the serialized candidate arrays. The graph presentation additionally grouped sections into article nodes, included bounded edges and source pointers, and used graph-specific instructions. Thus this is a comparison of two **presentations and prompts**, not a controlled test of graph edges alone.

No candidate pool, excerpt, or model output was manually changed during the run. Both modes sent any selected full sections and available introductory context to the same synthesis protocol; graph edges themselves were not synthesis evidence. Reviews below are targeted inspections against the [candidate evidence criteria](user-question-evidence-review.md), not exhaustive grounding audits or independently verified quality scores. Each variant ran once per question: stochastic variation, order, graph structure, and prompt differences are not isolated.

## Operation and cost

| Measure | Flat | Graph |
| --- | ---: | ---: |
| Validated entries | 7/7 | 7/7 |
| Model decisions | 14 | 14 |
| Mean total elapsed per question | 10.0 s | 9.0 s |
| Mean selection-decision elapsed | 4.3 s | 3.8 s |
| Mean serialized selection input, excluding instructions | 10,678 UTF-16 characters | 12,005 UTF-16 characters |

Graph input was about 12% larger by this measure. Counts do not include model-catalog or credential HTTP requests; token usage and monetary cost were not recorded. These timings are one small live sample and do not establish that either presentation is faster. Entry validation checks format and limits, not factual accuracy.

Four of the seven pairs selected the same **set** of section handles, though sometimes in different order. Three pairs selected different sets. The graph does not itself supply additional candidates in this comparison.

## Cases

| Case | Flat selection and answer | Graph selection and answer |
| --- | --- | --- |
| U01 — Trust | Selected theft, founding, and transformation sections. Explained the chain and did not claim the causal connection was definitive. | Selected theft and transformation, omitting founding. Said no supplied evidence connected the electrum to the Trust. The offered graph included a theft-to-origin relationship with pointers to both theft and founding, but the model did not select the founding section. |
| U02 — weird Orr | Selected Orr's narrative, the Far Realms closed-system section and a magic section. Explicitly described the closed-system claim as exploratory. | Selected Orr's narrative, the same Far Realms section and a soul-cycle section. Also explicitly described the closed-system claim as exploratory. In both cases the relevant article introduction was supplied as separate evidence. |
| U03 — elemental origins | Selected the Fornax World and Primordial Wars overviews plus a system map. Described Fornax as an elemental-planes analogue but omitted the Ethereal soul-formation qualification. | Selected the same two overviews plus a Taffy Pull section. Also omitted the Ethereal soul-formation qualification. |
| U04 — fire | Selected the same three sections as graph and explained Orr's fire-atom model. | Selected the same three sections as flat and gave a similar Orr-specific answer. |
| U05 — water | Selected the same three sections as graph: molecular examples, particle atoms and symbol glossary. It gave numeric counts for variable air and earth in the ocean-water example. | Selected the same three sections as flat, but described the ocean-water example as pure water and also converted variable subscripts to numbers. Exact glyph rendering is not a current priority; the distinction between a variable ocean-water example and a pure-water claim remains relevant to factual accuracy. |
| U06 — breathing | Selected ship life support, Deep Space, and Astral mortal experience. Distinguished breathing in the Astral from uncertain ordinary deep-space breathability. | Selected the **same three sections**, in a different order, but answered about life support and uncertainty without mentioning the supplied Astral breathing rule. |
| U07 — yuan-ti | Selected the Far Realms theology section, with the article's exploratory introduction included as evidence. Said the identity was unknown but stated details of the exploratory model without the qualification. | Selected the same section and introduction, gave the same basic insufficiency response, and likewise presented the exploratory details without qualification. |

For U01, the user has stated that the intended canonical answer is yes; the agreed factual-scry criterion is to present the individual details and acknowledge that the supplied text does not definitively establish the connection. This run did not test speculation.

## Selection bottleneck observed

Both selectors were offered the Primordial Wars / `Consequences` section for U03, which contains the reviewed Ethereal soul-formation account. Neither selected it. Its selection excerpt was the **first 500 characters**, ending in the preceding discussion of wars; the relevant soul-formation prose occurs later. Similarly, U01's theft excerpt cuts off before the treasure handoff, while the founding excerpt begins “That party,” whose referent is in the earlier passage.

This identifies a specific limitation of leading-character snippets: a relevant section can be in the pool while the selection model cannot see the passage that makes it relevant. It does not prove that longer excerpts, query-focused windows, or article splitting would solve the issue. Any corpus changes require separate editorial review and authorization.

## Assessment

This initial run does **not** show a reliable benefit from graph presentation. Flat selection retained an important founding section that graph selection omitted for U01; both presentations missed the important U03 section; and U06 demonstrates that selecting the same evidence does not ensure synthesis will use it. The U02 and U07 contrast also shows that supplying a qualifier is useful context but does not enforce that the model respects it.

Keep the graph view opt-in. The most useful next comparison is likely **better selection excerpts**, while holding the candidate pool and presentation constant: compare leading snippets with bounded query-relevant windows, and inspect whether qualifications and connecting antecedents survive. Separately evaluate any proposed article restructuring with the author; do not infer narrative facts from link counts or graph edges.

The detailed requests, choices, evidence, answers, and traces remain in the local OpenCode temporary file `graph-view-ab-20261209.jsonl`. It contains setting content and is not a durable benchmark archive. No model-quality, access-control, or secrecy guarantee follows from this run.
