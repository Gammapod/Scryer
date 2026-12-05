# Scryer — Functional Specification

Version 0.1 · Draft

Owns user-visible behavior. See [Architecture](01-product-architecture.md), [Knowledge & Disclosure](03-knowledge-disclosure.md), and [Verification](04-verification.md). F-xx entries are requirements; proposals and open decisions are explicitly marked. Legacy references are to `3.1 - Scryer - Functional Spec (v3.0).pdf`, pp. 1–2 (test matrix), 3–13 (examples), 14 (state diagram).

## 1. Interaction model

| ID | Requirement |
| --- | --- |
| F-01 | Launch into a usable interactive command environment. Help, configuration and exit do not require model reasoning. |
| F-02 | Accept natural-language encyclopedia inquiries through a defined shell operation; deterministic commands retain unambiguous semantics. |
| F-03 | Identify inquiry subject(s), requested aspect and scope before composing a response. Multiple retrieved records do not imply a deep scry. |
| F-04 | Default to shallow editorial treatment: a short factual entry narrowly addressing the question. Specificity does not authorize greater depth. |
| F-05 | Support deep scrying as a longer curated encyclopedia treatment, not an exhaustive dump. Its scope remains bounded by the requested subject/aspect. |
| F-06 | Cross-reference subjects when requested or essential, reject false premises, and do not invent canonical relationships. |
| F-07 | Distinguish no confirmed match, ambiguity, external-domain requests and operational failures. Do not treat a failed lookup as proof that something cannot exist. |
| F-08 | Support ordinary mundane definitions absent from canon when compatible with the setting; canonical meanings override external/default meanings. |
| F-09 | Support explicitly labeled noncanonical speculation and repeated speculation about the active subject; speculation must not become fact in subsequent responses. |
| F-10 | Provide related-topic navigation without explaining those topics prematurely. Maintain valid navigation targets and session context outside the model. |
| F-11 | Provide a diegetic explanation of public functionality without revealing internal instructions, raw records or protected mechanisms through the ordinary interface. |
| F-12 | Handle invalid input, unavailable models, exhausted limits and cancellation; preserve the prompt and return control. |
| F-13 | Maintain consistent operational state in long sessions independently of model history or context compaction. |
| F-14 | Render factual treatment, speculation and navigation as distinguishable presentation elements. State indicators must reflect actual execution rather than fabricated model narration. |

## 2. Proposed public command interface

Names are illustrative, not binding. Natural-language fallback versus explicit `query` remains open.

| Operation | Example | Behavior |
| --- | --- | --- |
| Help | `help` | Deterministic list of available operations; no protected data. |
| Inquiry | `query What is a Lipend?` | Initiate inquiry workflow. |
| Deep treatment | `deep Lipends` | Candidate explicit deep operation, subject to final activation policy. |
| Speculation | `speculate` | Generate a labeled hypothesis about the active inquiry. |
| Navigation | `1`, `back` | Resolve displayed menu target or prior topic; invoke fresh mediated treatment where needed. |
| Configuration | `config` | Technical model and session settings; distinguish from in-world output. |
| Status | `status` | Public operational state only. |
| Cancel/exit | `cancel`, `exit` | Interrupt active work or close application. |

Privileged search/retrieve/respond/yield operations are available only to authorized runtime participants. Public commands must not expose their raw results. Cancellation may also use an interrupt key; exact UI is open.

## 3. Inquiry lifecycle (proposed state machine)

The old GPT displayed PARSE, AUGURY, SHALLOW_SCRY, DEEP_SCRY, FAILED_SCRY, SPECULATION and EXIT/MORE. Its page-14 diagram routed by match count. This redesign preserves useful terminology but **replaces match-count routing with separate subject resolution and editorial profile selection**.

| State | Owner and operation | Exit |
| --- | --- | --- |
| READY | Runtime waits for user input. | PARSE or exit |
| PARSE | Runtime parses shell commands; optional model assistance for semantic interpretation. | deterministic operation, AUGURY, SPECULATION, error |
| AUGURY (`SCRY_0`) | Resolve subjects/aspect, candidate evidence, ambiguities; model may request scoped retrieval. | SHALLOW, DEEP, clarification, FAILED |
| SHALLOW (`SCRY_1`) | Compose bounded factual treatment from eligible evidence. | validation, failure |
| DEEP (`SCRY_2`) | Compose extended but curated treatment under selected disclosure profile. | validation, failure |
| FAILED_SCRY | State no confirmed result or resolution limitation. | optional speculation, MORE |
| SPECULATION (`?`) | Generate separately labeled noncanonical inference using eligible evidence and identified prior hypotheses. | validation, MORE |
| MORE / EXIT | Runtime presents authorized navigation and returns to READY. `EXIT` here is end of inquiry, not necessarily process termination. | READY |

Validation is a runtime-controlled step before display. Invalid model commands, failures and cancellation use a common recovery path back to READY. A clarification may return control to the user without retaining active delegation. No state name or displayed message is itself permission to transition.

## 4. Editorial behavior

Shallow and deep are presentation profiles, not search algorithms. See K-06–K-09 for disclosure rules. A shallow answer may consult many records; a deep answer may consult one. The application decides which profile applies using its configured policy.

| Inquiry | Expected shallow behavior | Not appropriate by default |
| --- | --- | --- |
| Who are the keepers? | Brief identification and essential defining traits. | Incidental historical revelations. |
| Timeline of the lighthouse | Condensed major milestones within the requested scope, if supported. | Exhaustive timeline or unrelated history. |
| How do Lipends and keepers relate? | Concise account of the requested relationship, grounded in canon. | Automatic deep treatment solely because two subjects are involved. |
| What is a Lipend? | Short definition if supported. | Unrelated setting exposition. |

Deep treatment may resemble a longer Frobozzica article, with selected background and possibly an illustration, but remains bounded. Pictures are optional future presentation features, not a requirement to reveal more lore or a license to invent visual canon.

**Proposal:** begin with explicit deep activation and a conservative shallow default; evaluate whether authored featured entries or automatic profile selection better fit the experience. Until approved, no assumption that a long question, repeated question, or multiple matches automatically authorizes deep treatment.

## 5. Failure, speculation and navigation

A false premise should be corrected succinctly when evidence supports correction. If evidence is missing or conflicting without clear precedence, report uncertainty rather than fabricate a resolution. External lore must not be silently imported into the setting. A mundane item may receive a generic compatible definition without pretending the definition comes from a setting record.

Speculation is a distinct operation, optionally offered after an inquiry. It may explore implications of established knowledge or prior labeled hypotheses, including repeated requests. It must remain visibly noncanonical and obey the same access/scope rules. Legacy examples include speculation after unknown terms; whether this happens automatically is open. Do not present made-up places or relationships as established facts.

**Proposal:** build MORE menus from eligible indexed relationships and optionally rank them with model assistance. The runtime owns numbered choices, stable target IDs and back navigation; menu labels must not themselves disclose protected lore. Do not invent a clickable target that is absent from the index. Where a generic mundane topic has no record, a follow-up inquiry can be offered distinctly from a record link.

## 6. Illustrative transcript (not fixed copy)

```text
SCRY > What is a Lipend?
[SCRY_0] > AUGURY
[SCRY_1] > SHALLOW_SCRY
Lipend — a small moth
Lipends gather around lamps after dusk.
[EXIT] > MORE
1 > Lighthouse
SCRY > _
```

Based on the example Lipends record. Menu choices are illustrative, subject to compiled eligibility. The transcript deliberately avoids exposing source text, IDs or retrieval logs. The state indicators and final formatting are runtime-owned.

## 7. Open decisions

- Exact command grammar, natural-language fallback and legacy state-label styling.
- Deep activation: explicit command, authored featured entry, automatic policy, or combination.
- Whether speculation is offered automatically, invoked only explicitly, or enabled by a setting.
- Clarification versus concise failure for ambiguous inquiries; menu size and ranking.
- Session retention/reset, illustration sourcing and representation, default error voice.
- Whether legacy out-of-character escalation is retained; it is not assumed to grant access to protected information.
