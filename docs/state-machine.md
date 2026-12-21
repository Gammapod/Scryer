---
purpose: "Current inquiry workflow, state responsibilities, and transition policies."
when_to_read: "When reviewing or changing inquiry stages and their transitions."
when_to_update: "When implemented stages, inputs, outputs, or transitions change."
---

# Inquiry state machine

This describes the **implemented prototype**, not a proposed release design.
The stage names are useful boundaries for discussion; not all are independently
implemented state objects. See [invariants](invariants.md) for implementation
details, limits and test traces, and the [CLI guide](cli.md) for commands.
Potential changes below are
experiments, not settings that necessarily exist today.

## Flow

```mermaid
flowchart TD
    READY[Ready / dispatch] --> SEARCH[Dowsing: search]
    SEARCH --> ASSESS[Assess candidates]
    ASSESS -->|no candidates| EARLY[Automatic oracle]
    ASSESS -->|candidates| SELECT[Augury: select evidence]
    SELECT -->|selected| COMPOSE[Scry: synthesize]
    SELECT -->|none selected| EARLY
    SELECT -->|failure or invalid selection| READY
    COMPOSE -->|response| VALIDATE[Validate]
    COMPOSE -->|provider failure| READY
    SEARCH -->|package or search failure| READY
    VALIDATE -->|accepted or rejected| COLOR[Color policy]
    COLOR -->|eligible speculation roll succeeds| SPECULATE[Speculation]
    COLOR -->|otherwise| APOCHECK[Apocrypha check]
    SPECULATE --> APOCHECK
    APOCHECK -->|eligible roll succeeds| APOCRYPHA[Apocrypha]
    APOCHECK -->|otherwise| DONE[Related topics / done]
    APOCRYPHA --> DONE
    EARLY --> DONE
    DONE --> READY
```

The color policy does not generate creative output for rejected responses. A
successful oracle can produce a related-topic menu; a failed oracle cannot.
Explicit oracle, speculation and apocrypha also run independently from ready,
subject to their own requirements. Scour and read are separate commands, not
steps in this scry path.

## Stages and policies

| Stage | Inputs | Outputs and current transition | Potential variables or experiments |
| --- | --- | --- | --- |
| **Ready / dispatch** | Player input, pending numbered menu, optional intent parser. | Runs explicit commands deterministically; otherwise defaults to a literal scry, or validates an opt-in parser proposal. A menu applies to the next input only. | Command presentation and optional parsing; preserve explicit-command semantics and recovery. |
| **Dowsing** | Literal inquiry, package search and session-opened records. Search does not receive conversation history. | Ranked section hits, bounded to 50; candidate preparation retains up to 20 fresh candidates using rank and title/alias promotion. Recent candidates are added separately. | Search ranking, fresh candidate count, and candidate granularity. Snippet presentation is already an explicit experimental option; it does not change the selected evidence granularity. |
| **Assess / routing** | Fresh and recent candidate availability, then validated augury selection. | No candidates or an empty selection invokes automatic oracle. Selected evidence proceeds to scry. Search, provider and invalid-selection failures return control rather than invoking oracle. | Different stop, retry or routing policies; additional bounded evidence-processing stages. |
| **Augury** | Fresh candidate excerpts and introductions, recent validated-scry evidence and reads, inquiry, greeting, and a restricted conversation projection. | Model selects zero to three distinct offered handles; the application validates them. Selected sections and deduplicated introductions proceed to synthesis. | Selection limit, candidate presentation and context; evaluate selection separately from retrieval and synthesis. |
| **Scry** | Selected evidence and introductions, inquiry, greeting and recent conversation. | Generates an entry, evidence references and a boolean model-reported sufficiency judgment. Conversation is instructed to be context, not evidence. | More granular judgments or different evidence assembly. The current boolean does not prove correctness or grounding. |
| **Validation** | Completed scry response, selected evidence and model references. | Checks response constraints and references; accepted responses can contribute to color eligibility and retained evidence. Rejected responses do not trigger creative generation. Provider and validation failures recover without provider fallback. | Validation rules and failure presentation; mechanical checks do not prove semantic grounding. |
| **Color** | Session unlock and chance counters, current scry validation and sufficiency, and a relationship-filtered session evidence count. | After four validated scrys, subsequent scrys enter the policy. An insufficient accepted scry can roll for speculation; a qualifying sufficient scry with more than four filtered knowledge evidence items can roll for apocrypha. Rolls are independent and chances change with outcomes. | Trigger signals, thresholds and randomness. The current count is not a measure of narrative richness; the policy does not assess whether prose needs editorializing. |
| **Oracle** | Effective inquiry, bounded graph projection, greeting and recent conversation. | Explicitly callable, or automatic on no candidates or empty selection. A successful response is recorded as conversation, not evidence; it may lead to related topics. Failure returns control. | Graph scope and routing criteria, including whether an unexplored direction is interesting. That criterion is not currently established. |
| **Speculation** | Inquiry, recent conversation, accumulated validated-scry evidence and recent reads. | Explicitly callable or invoked by color; generated conjecture is recorded as conversation, not evidence. It does not perform a new search. | Trigger policy, prompt and sampling, subject to provider compatibility and evaluation. Its evidence need not equal the current scry's selection. |
| **Apocrypha** | Inquiry and conversation, latest qualifying scry's selected knowledge, and up to three full directly connected knowledge articles. | Explicitly callable or invoked by color. Requires a validated latest scry assessed sufficient with selected knowledge; generated anecdote is conversation, not evidence. Neighbors are fetched for this invocation, not sent as a graph or retained as later evidence. | Qualification, neighbor selection and creative instructions. Connectedness alone does not establish rich lore. |
| **Related topics** | Original ranked search hits and current evidence paths after scry; after successful oracle, a local search of its effective query and graph anchors. | Up to three distinct directly connected knowledge titles, excluding anchors, are offered in rank order. A number on the next input starts a literal scry; other input dismisses the menu. Local failure suppresses the menu. | Limit and filtering, including a possible unexplored-only policy. Define what counts as explored first; current suggestions are ranked search matches, not arbitrary graph neighbors. |
| **Scour / read** | Record query; then a previously offered record ID or next-input menu selection. | Deterministic record search and direct read, without a model call. Successful reads may enter recent context for augury and speculation and supply an oracle anchor. | Display and search policies, record access and context handling. This is a separate workflow from dowsing. |

## Cross-cutting session and recovery

Recent conversation, validated-scry evidence, recent reads and oracle trail
are distinct views in a ten-nonempty-command window. Automatic calls share the
triggering command's slot. Opened-record state and color counters last for the
session. Generated text is not source evidence; instructions and validation do
not guarantee models respect that boundary.

### Implementation notes

Automatic oracle uses the exact triggering inquiry and the same graph report and
selected provider as explicit oracle. It can add a paid provider call and disclose
the graph and conversation described in the [CLI privacy guide](cli.md#responses-and-privacy)
and [oracle invariant](invariants.md#oracle-02--graph-only-interactive-oracle-and-preview).
Automatic speculation and apocrypha likewise add provider calls and may incur
cost. Failure preserves the scry and returns control; no provider fallback is
introduced. Provider, graph, search and validation errors have different recovery
paths.

A returned no-match or validation-failure message updates the active inquiry; a
thrown lookup error does not. No assessment is produced before a finished model
response. Rejected entries and provider failures do not trigger speculation.
See [invariants](invariants.md) for budgets, trace details and disclosure
limitations. Offline tests do not establish live relevance, grounding or provider
compatibility.
