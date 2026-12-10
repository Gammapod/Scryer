# Local Qwen selector: first two candidate sets

## Method

The in-process Qwen3-1.7B Q8 selector was run locally on the **saved flat
two-call requests** for U01 and U03 from the earlier
[ChatGPT comparison](graph-presentation-live-2026-12-09.md). The inquiry,
20 candidates, handles and excerpts were the same recorded request for each
case. The previous provider selection is a historical single run, not a
contemporaneous or independently repeated measurement. No provider calls,
answer synthesis, vault edits, or fresh retrieval were performed.

The official model was pinned to revision
`90862c4b9d2787eaed51d12237eafdfe7c5f6077`; the downloaded GGUF SHA-256
matched `061b54daade076b5d3362dac252678d17da8c68f07560be70818cace6590cb1a`.
Tests ran on an Intel i5-4590 CPU with 23.9 GB RAM using the CPU backend.
Timing includes local selection; U01 also includes initial model load. It
does not include synthesis. The shell wrapper reported exit code 1 while
redirecting native diagnostics; both JSON result records completed normally.
The separate full real-model test run exited successfully.

## Results

| Question | Local selection | Previous flat provider selection | Local elapsed |
| --- | --- | --- | ---: |
| U01 — Trust | `c7`: Trust / The Trust | `c1`, `c2`, `c3`: theft, founding, transformation | 163.3 s |
| U03 — elemental origins | `c1`, `c2`, `c4`: Orr narrative and two Primordial Wars sections | `c3`, `c4`, `c10`: Fornax World overview, Primordial Wars overview and a system map | 137.7 s |

The local Trust selection omitted the reviewed theft, founding and
transformation sections, and the local elemental selection omitted the
reviewed Fornax World overview. The latter did select the Primordial Wars
Consequences section containing a relevant later passage that had not been
selected by either provider presentation in the previous run. That passage
was beyond the leading excerpt, so the reason for selecting the section is
unknown. Handle validity does not establish factual sufficiency or grounding.

## Assessment

These two selected cases are too few and familiar to establish general model
quality. They nevertheless show that on this CPU, full candidate selection can
take **minutes**, despite the approximately 10-second small synthetic smoke.
The local selector picked useful material but also omitted important evidence.
There was no answer-quality evaluation. Keep the selector opt-in; assess CPU
latency and selection quality together before relying on it. Native diagnostics
may expose operational details, and model files must be trusted.
