# Scryer — Product & Architecture Specification

Version 0.1 · Draft

## Status and document ownership

**Requirements (A-xx)** express established product intent. **Proposals** are provisional designs, not approved implementation decisions. **Open decisions** require resolution before their dependent work is finalized. The four documents form one specification set; each owns its subject matter. See [Functional](02-functional.md), [Knowledge & Disclosure](03-knowledge-disclosure.md), and [Verification](04-verification.md).

Basis: the standalone redesign discussed by the author, the previous Product & Architecture draft, `3.1 - Scryer - Functional Spec (v3.0).pdf` (legacy behavior and examples), and `0-Metaphysics-merged.md` (sample authoring data). The old custom GPT is a behavioral reference, not a binding implementation contract.

## 1. Product identity

Scryer is a downloadable, standalone, diegetic interactive encyclopedia for a user-provided setting. It presents curated descriptions of the setting rather than exposing its source documents. It favors intentional exploration over exhaustive information transfer, with short entries for ordinary discovery and longer treatments where appropriate.

The user operates an interactive command shell. The application may invoke an LLM to interpret an inquiry, retrieve knowledge, compose an entry, or request further application commands. The application—not the model—owns the world data, operational state, permissions and execution rules.

### Non-goals

- General-purpose chatbot, unrestricted OS shell, or autonomous computer-use agent.
- Collaborative canon authoring or automatic promotion of generated content into canon.
- Direct runtime browsing of raw source articles by ordinary users.
- A game engine or generic agent framework as an MVP deliverable. Reuse for those purposes is a future opportunity, not an architectural obligation.
- Guaranteed secrecy of data distributed to a machine controlled by the user.

## 2. Architectural invariants

| ID | Requirement |
| --- | --- |
| A-01 | Distribute Scryer as a compiled executable with any necessary packaged resources; no separately installed agent harness is required. |
| A-02 | The executable owns authoritative application state, command semantics, capability decisions and transitions. The model cannot redefine them. |
| A-03 | The user drives the shell by default. Only application-defined operations or events may initiate bounded agent delegation. |
| A-04 | Human and agent commands use the same validated operation contracts; their permissions may differ. Principal identity is supplied by the runtime, never trusted from command text or model output. |
| A-05 | Operations not requiring model reasoning execute deterministically and remain usable without a model connection. |
| A-06 | All substantive encyclopedia knowledge shown to ordinary users is mediated through generated presentation; raw records, protected metadata and retrieval results are not user-facing output. See K-01–K-12. |
| A-07 | Model integration is replaceable. Users can configure a supported provider/model; application semantics must not depend on a specific provider. |
| A-08 | Delegation is bounded by runtime-owned capabilities, termination conditions and execution limits. Completion, failure or cancellation returns control to the user. |
| A-09 | Generated outputs cannot modify canon, grant capabilities or become authoritative state merely by asserting that they have done so. |
| A-10 | Deterministic behavior is independently testable with a simulated model adapter. Model-dependent behavior is evaluated separately. |
| A-11 | The interface preserves Scryer's in-world identity; technical setup and diagnostics are distinguishable from diegetic encyclopedia operations. |
| A-12 | Failure must not expose raw records, corrupt authoritative state or leave control permanently delegated. |

## 3. Logical components and ownership

| Component | Owns | Does not own |
| --- | --- | --- |
| Shell/presentation | Input, display, public prompt, cancellation | Canon or permission decisions |
| Command registry/dispatcher | Command schemas, validation, execution routing | Semantic inquiry interpretation |
| State/capability controller | Session state, transitions, principal rights | Generated prose |
| Agent controller | Invocation, delegation lifecycle, budgets, model requests | Authority to override dispatcher |
| Context assembler | Stage-specific prompts, relevant history, eligible evidence | Canon authoring |
| Knowledge compiler/store | Import, stable record identity, indices, links, runtime retrieval | User-facing editorial voice |
| Disclosure controller | Eligibility and disclosure profile; response acceptance policy | Invention of new canonical facts |
| Model adapter | Provider-specific transport, structured results, cancellation | Application workflow |
| Diagnostics | Traces and verification evidence | Public access to protected content |

These are logical boundaries, not prescribed services or libraries. Components may coexist in one process.

## 4. Execution contract

```mermaid
flowchart TD
    U[User] --> D[Command dispatcher]
    D --> S[Authoritative state and capabilities]
    D -->|AI-dependent operation| C[Agent controller]
    C --> M[Model adapter]
    M -->|Proposed commands| D
    D -->|Authorized results| C
    C -->|Candidate entry| V[Disclosure and response validation]
    V -->|Accepted output| P[Presentation]
    P --> U
```

**Proposal:** represent command requests as typed envelopes with operation ID, arguments and runtime-assigned principal/delegation ID. The model may emit structured requests or text parsed into the same contract. Tool requests and final prose must be distinguishable. Never evaluate model-generated text as arbitrary host commands.

A delegation has a purpose, permitted operations/resources, state-transition constraints, context scope, limits and exit conditions. Runtime validates every request, including requests made after retries. A model-generated command is a request, not an authoritative transition. Output is accepted only through the applicable response path.

## 5. State and trust boundaries

**Proposal:** keep session state (mode, current subject, last inquiry, navigation history, active delegation, access profile and budgets) distinct from configuration, immutable compiled canon, and generated conversation history. The runtime owns all state mutations. The model can request permitted mutations only. No requirement for persistence across restarts is assumed.

Public and privileged operations may share a dispatcher but cannot share unrestricted output sinks. A retrieval result must reach the intended model context, not the ordinary terminal, menu, error message or public log. Development traces may contain protected information and should be excluded from ordinary distribution or explicitly restricted.

Local packaging can discourage casual inspection, not ensure secrecy. Users controlling the executable, debugger or model endpoint may extract data. Remote providers receive whatever context is transmitted to them. If strong confidentiality becomes necessary, protected data and mediation need a trusted boundary outside the user's machine. This is not required for the initial fictional encyclopedia.

## 6. Model and distribution

**Proposal:** use a provider-neutral adapter accepting messages, available command schemas and generation limits, returning structured commands or candidate text. Include cancellation, timeouts and typed errors. Assess model capability using the verification suite rather than assuming a particular model is sufficient.

A default free model is desirable where available, not a guaranteed dependency. Provide explicit configuration and actionable errors when the selected model is unavailable. Do not distribute private provider credentials. A separate authoring/build pipeline may compile the Obsidian corpus before release.

## 7. MVP and deferred work

MVP: shell, model configuration, validated commands, separate principals, bounded delegation, compiled sample corpus, inquiry and navigation lifecycle, shallow/deep editorial profiles, failed inquiry and speculation behavior, response mediation, cancellation and verification harness.

Defer multiple agents, arbitrary external tools, writable agent memory, game progression and a reusable public runtime API. Illustrations may be explored independently of the basic disclosure behavior.

## 8. Open decisions

- Language, runtime, target platforms, distribution packaging and libraries.
- Default model/provider and minimum supported model features.
- Exact public command syntax, durable session persistence, and authoring/build tooling.
- Stronger confidentiality threat model, if any.
- Whether to extract a reusable application runtime after Scryer proves the abstraction.

Functional and knowledge-specific decisions are owned by documents 02 and 03. Verification gates and traceability are owned by document 04.
