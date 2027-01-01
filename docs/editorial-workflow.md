---
purpose: "Current editorial turn workflow, boundaries, and implementation status."
primary_audience: [scryer-dev, scryer-designer, scryer-ux]
when_to_read: "Before designing, changing, or presenting editorial turns."
when_to_update: "When editorial behavior, integration, or verification changes."
---

# Editorial workflow

For the optional local stderr timing experiment, activation and limitations,
see [EDITORIAL-TIMING](invariants.md#editorial-timing--opt-in-local-structured-timing-experiment).
The independent opt-in [usage experiment](invariants.md#editorial-usage--opt-in-local-provider-usage-experiment)
includes the selected adapter and exact configured model when safely representable.
Identifiers can reveal configuration or sensitive misconfigured text: review stderr
before sharing. Timing and usage lines cannot reliably be joined across concurrent
runners, and neither establishes live provider billing or visible rendering time.

This is the current reference for the experimental C# editorial workflow. The
[invariants and test trace](invariants.md) record detailed guarantees and gaps.
The older [protocol](archive/editorial-protocol.md) and
[experiment](archive/editorial-turn-experiment.md) describe historical
checkpoints; their statements that desktop or CLI integration is absent are
superseded by the implementation and invariants.

## Entry points and ownership

- CLI: ordinary input or `editorial_scry <question>`; `editorial_turn` is an
  alias. This is not model-directed command routing. The command asks for
  permission once per exact provider/model per session, and separately for
  transferring prior packet context to a different selection. It shows
  read-only Oracle topic labels and citation labels resolved from the accepted
  response's own stage projection. Duplicate labels do not establish identity;
  unavailable or ambiguous mappings are labeled `Source unavailable`.
- Desktop: the Editorial mode uses the optional `IEditorialInquirySession`;
  availability is host-owned and may be unavailable or require recovery. Its
  existing startup disclosure authorizes editorial turns. The desktop snapshot
  exposes sanitized stage outcomes, structured accepted citations and session-owned
  Oracle offers, not full packets or raw exceptions. Citations retain their
  display label and nullable article and subsection titles in both current responses
  and transcript history; null denotes unavailable, and an article without a heading
  uses its title as the subsection title. The view presents offers through the
  research graph and selected echo
  and groups resolved citations by their opaque session-local article identity in
  accepted responses and history. Citations without an identity remain separate;
  citations missing either title remain plain text. Synthetic frontend checks do not
  establish native rendering, interaction or live behavior.
- The desktop stage display presents recognized sanitized failure reasons and
  uses a generic fallback for unknown reasons; it does not expose raw provider
  errors. These messages do not by themselves establish a root cause.
- `EditorialRunner` owns packet orchestration; `IEditorialSources` supplies
  package-backed search, graph and bodies, and `IEditorialGeneration` supplies
  proposals. The host owns their lifetimes, authorization and provider lease.
  The separate synthetic package demo uses scripted generation, not a provider.

This is separate from legacy commands, shell history and color counters. Packets
are immutable snapshots, retained in memory without a retention cap; recent chat
and research are derived views, not persisted logs. The current policy considers
the last ten packets including the current one. A runner accepts only one turn
at a time. Hosts must drain accepted work before releasing its resources.

## State machine and provisional policy

`Dowsing → Augury → Scry → Apocrypha → Speculate → Oracle → Null Reading → terminal`

Each stage records pending, running, succeeded, skipped, failed or cancelled
with a bounded reason. A turn ends completed, partial, failed or cancelled.
Skipped stages are not successful generated answers.

| Stage | Current behavior |
| --- | --- |
| Dowsing | Deterministic package section search produces bounded fresh offers. |
| Augury | Combines fresh offers and recent direct sections, deduplicated by identity, fresh first. Candidates can include bounded article aliases; prior-only sections have title, heading and aliases but no body. At most eight fresh bodies are previewed. Selects handles and classifies the question as determinate or interpretive, or null when selection is empty. |
| Scry | Answers from selected sections and structural context, assessing evidence as weak, partial or strong. No selection has evidence state none. |
| Apocrypha | Requires partial or strong Scry evidence and eligible connected adjacent material that fits the budget. Only explicit article-level `apocrypha_allowed: true` qualifies; missing, invalid and false do not. |
| Speculate | Runs for interpretive questions with non-none evidence, or determinate questions with partial evidence. Its direct evidence is the current selection and context. |
| Oracle | Local deterministic navigation, not generation: up to five adjacent articles outside the recent direct core. Each candidate is assigned to the most recent turn whose cited articles connect to it. Newer turns rank first; within a turn, rank by distinct connections to that turn's core, inverse core degree, then stable article path. |
| Null Reading | Generates only after a normal empty combined pool or validated empty selection and completed Oracle; otherwise skipped. |

An empty combined pool or an empty validated selection requests a generated
Null Reading after Oracle; operational failures are not Null Readings.
The CLI labels these `[Null Reading]`, rather than `[Scry]`. The session contract
exposes `EditorialResponseOrigin` on each `EditorialTurnResponse.Origin` and on
historical `InquiryLine.EditorialOrigin`: `NullReading` is generated for that outcome,
`Generated` is a model response (including provisional or interrupted fragments),
`StaticOpening` is the local opening, and `Unknown` is the safe default for
externally constructed or older responses. `EditorialOrigin` is null on
non-editorial transcript lines. Null Readings retain mode `Scry` for compatibility;
their origin, not their text, identifies them. Current responses and transcript
lines retain the origin on late attachment. Provisional Null Reading fragments
also carry this origin; failed or cancelled fragments are interrupted.

For an ordinarily completed no-evidence turn, Augury is `Skipped` with
`no_offers` when the **combined** pool is empty; if Augury selected nothing,
it is `Succeeded` with `empty_selection`. Scry is skipped with
`no_selected_evidence` in both cases. Dowsing's own `no_offers` refers only to
fresh search and does not establish an empty combined pool. Failures instead
report the failed stage and its sanitized reason (for example `provider_failure`
or `augury_selection_scope`), and later stages can be skipped with
`upstream_failure`; these do not create a Null Reading. Stage outcomes belong to
the current turn view and are not retained on historical transcript lines.
Cancellation and recovery have their own statuses and can interrupt the normal
stage sequence.
Policies and thresholds are experimental, not evidence of editorial quality.
No accepted citations contributes no newer core; older candidates can fill remaining
places. All articles directly researched in the recent window remain excluded.
Degree counts distinct article neighbors in the full package graph, regardless of
relationship direction; repeated relationships and self-links do not add weight.
Stage failure stops later generation, but local Oracle can still run; previously
accepted output and validated selection remain. Cancellation discards late
results and stops remaining stages. Recovery latches across turns and takes
precedence over cancellation. No automatic retry or provider fallback occurs;
noncooperative dependencies can delay cancellation or drain.

## Protocol, evidence and validation

`EditorialJsonProtocol` sends `editorial.v1` requests for Augury, Scry,
Apocrypha, Speculate and Null Reading. Ordinary requests project the literal query, ordered prior
conversation, accepted current-turn response prefix, and offered evidence
handles, titles, headings and text. Conversation and prefixes are untrusted
context, **not evidence**; prior citations are omitted. Local source identities,
graphs, permissions and retrieval diagnostics are not sent, but source text
itself is not scrubbed of authored content.

Ordinary input contains `protocol`, `task`, `query`, `conversation_context`,
`response_prefix` and `evidence`; each offered evidence object has `handle`,
`title`, `heading` and `text`. Augury evidence also has an `aliases` array;
other stages do not receive this field. Tasks are `augury`, `scry`, `apocrypha` and
`speculate`. Null Reading instead sends `task: null_reading`, the query,
`reason`, recent conversation, `research_titles` and the actual ordered
`oracle_labels`. It sends no current evidence bodies, source identities, raw
graph, scores, question type or evidence state. Recent titles and conversation
can be omitted under the aggregate context limit; Oracle labels must all fit.
Research titles come from prior accepted citations and the static opening, not
uncited Augury selections.
Prior conversation may itself contain earlier generated claims and remains
untrusted context, not evidence. The response shapes are:

```json
{"handles":["e1"],"question_type":"determinate"}
{"text":"A bounded answer.","citations":["e1"],"evidence_state":"partial"}
{"text":"A creative response.","citations":["e1"]}
{"text":"A null reading.","citations":[]}
```

These are respectively Augury, Scry, either creative stage, and Null Reading. All shown
fields are required; question type is null exactly for an empty selection.
Empty selection and citation arrays are allowed. The response schemas
use a portable strict subset with no additional properties; cardinality,
uniqueness and string lengths are enforced locally.

Augury returns handles and question type; Scry returns
text, citations and evidence state; creative stages return
text and citations. Local parsers and shared runner validation reject malformed,
extra or missing fields, invalid or duplicate handles, unsafe or oversized
text, and complete projected-source copying. Schemas assist the provider but
do not replace local validation. A valid citation is an offered handle, not
proof that the source supports the answer; prompts cannot guarantee grounding
or resistance to hostile source text.

After validated Augury, the packet retains the exact selected identities separately
from expanded direct evidence. For each selected section, the SQLite adapter adds
its nonblank preamble and enclosing heading sections, not siblings or descendants.
Each remains a separate citable source with its own bounded body and handle;
shared context is deduplicated by identity.
Scry and Speculate use the current expansion; Apocrypha uses
only expanded sections permitted by its existing article eligibility filter.
Selected sections precede added context in current-turn projection budgets.
Omitted context is recorded as usual. Other source
adapters without structural context retain selection-only behavior. Context is
additional provider-visible source text, not proof of grounding.

The cross-turn research view is instead built from accepted citations in Scry,
Apocrypha and Speculate, resolved against each response's own stage projection.
Only the exact cited sections become direct research; an uncited selection or
structural ancestor is not automatically promoted. A cited Apocrypha neighbor can
become a direct core. Local adjacency is rebuilt around those cited articles;
adjacent sections are not themselves direct research. Accepted citations are
available to the same turn's Oracle as well as later turns. A later failure or
cancellation does not erase earlier accepted citations, while rejected or
provisional output contributes none. The static opening remains an article-level
seed and ages out under the existing packet window. Packet selection graphs remain
turn-local records, not the cross-turn research view. A citation does not prove
that a claim is supported.

The CLI labels do not expose package paths or source bodies, and do not provide
selection. The desktop presents the latest ordered session offers as selectable
links and retains accepted structured citations in transcript history. The view
groups citations with both titles by opaque session-local article identity, not by
title or by parsing the display label. Equal titles can represent distinct sources;
citations without an identity remain separate. A citation missing either title is
plain text. A resolved citation link submits
`Tell me more about {article title}: {subsection title}`; the host-owned offer
inquiry is `Tell me about {label}`. Each link's hint identifies
the exact inquiry. Both start ordinary editorial inquiries through Dowsing and
Augury; neither pins, directly opens or automatically promotes the original
source as evidence. Topic and citation names are not identities or proof of a
claim; duplicate titles can lead to different evidence. Distinct offers can
have identical labels. Offers expire on
another accepted command or session drain, not on a timer; settings changes
alone do not invalidate them. Availability and transfer checks still apply.

Default policy bounds include 20 fresh Dowsing offers, three selections, eight
projected bodies, 1,000 UTF-16 units per body or response, 500 per query and 8,000
aggregate input text. Raw response JSON is capped at 65,536 units and depth
eight; serialized input is capped at 131,072 units. Instructions and schema are
outside the input-text budget. Projections record omissions and truncation.
Augury's combined pool is not capped at 20: fresh entries are projected first,
then prior-only entries while the aggregate budget permits. A source present in
both is treated as fresh and appears once; only the first eight fresh entries
that fit receive body previews. Bodies and labels consume the same text budget,
so a full budget can still omit later history.
Augury aliases are article-scoped and may be shared or ambiguous. SQLite sources
provide up to 16 distinct safe aliases of at most 256 UTF-16 units each; unsafe
or oversized values are omitted. Other source adapters may provide none. Aliases
consume the same aggregate budget after the candidate's body preview; aliases
that do not fit are omitted without an omission marker. They can reveal naming
connections even when a candidate has no body preview. This is additional
provider disclosure, not a secrecy or grounding guarantee.
Package graph identities and provenance remain local; filtering for creative
eligibility removes excluded nodes and incident/provenance edges. The SQLite
adapter loads article Markdown, section bodies for structural parsing, and graph at startup and materializes search
matches before limiting them: projection bounds are not total package I/O bounds.
The adapter holds a read-only SQLite transaction for a consistent package
snapshot until disposal. This can block rollback-journal writers or prolong WAL
retention; it does not protect against hostile replacement or writes outside
SQLite. Article membership and article-level semantic edges are distinct:
an edge does not assert a relationship between every pair of sections.

## Consent, provider and streaming boundaries

The host binds the approved exact provider/model, holds the cooperative lease,
and checks health/recovery around calls. A change of provider or model before
transferring prior packet context requires separate confirmation; desktop uses
a confirmation bound to the question and identities and, for selection, the
offer ID. Dialog denial makes no new search or provider call; it does not
explicitly revoke the pending host token, which has no timer. These controls
are not an OS network sandbox. Desktop rechecks the approved `From` and `To`
at runner start before packet creation or search. If the identity or prior
context no longer matches, the accepted action returns `InvalidConfirmation`
without a new approval proposal or automatic retry; any originating offer has
expired. This does not serialize uncoordinated changes after runner start.
ChatGPT's CLI wrapper refreshes credentials and checks visible model
availability per protocol call; OpenRouter uses an explicitly selected model.
Both have bounded streaming adapters and sanitized failures. One synthetic
ChatGPT Augury smoke succeeded for a selected account/model; broad provider,
account and schema compatibility is not established.
The current ChatGPT and OpenRouter adapters each impose a 60-second deadline,
a 1 MiB request bound and a 512 KiB response bound. These transport byte limits
are separate from the protocol's character budgets and model token limits.

Incremental answer fragments are **provisional display only**, not accepted
responses, packet history or evidence. The guard decodes only a supported
first root `text` string from structured JSON; unsupported order or malformed
prefixes stop incremental projection without bypassing final validation. A
validated final answer replaces provisional text as accepted; failure or
cancellation marks remaining provisional text interrupted. Previously displayed
text cannot be retracted. Buffered generation remains possible on the same
adapter without switching provider or retrying.

Model-facing prompt files are `src/Scryer/prompts/editorial/contract.md` and
`augury.md`, `scry.md`, `apocrypha.md`, `speculate.md` in that directory.
They are embedded resources: rebuild after editing. Fixed protocol instructions,
selection limits and validation remain application-owned; Dowsing and Oracle
have no editorial model prompt.

## Opening turn

The CLI and Desktop create one local static packet when a session opens. Its
query is `initialize scryer.`; its Scry response contains startup information,
and its citations identify the package's knowledge articles marked
`starting_research: true`. Oracle offers are empty and model stages are skipped:
the opening is application-authored, not a validated model answer. It makes no
provider request. The first user inquiry is turn 1.

The opening remains in local packet and transcript history and its selected
articles contribute to the recent research graph. It does not add selected
sections or automatically provide article bodies as evidence. Startup text is
not sent in model-facing chat history; subsequent user turns follow the ordinary
consent, context and provider-transfer rules. The opening counts toward the
recent-packet research window. Its text has a separate 32,768-character bound.
`src/Scryer/prompts/editorial/turn_0.md` remains unused provisional copy.

## Verification and limits

Focused offline checks include `tests/EditorialRunnerChecks`,
`tests/EditorialPackageChecks`, `tests/EditorialProtocolChecks`,
`tests/EditorialGuardChecks`, `tests/EditorialChatGptChecks`,
`tests/EditorialOpenRouterChecks`, and `tests/EditorialDesktopChecks`.
Run a project with `dotnet run --no-restore --project tests/<name>` after local
restore. They use synthetic sources, generators or mocked HTTP; consult
[invariants](invariants.md) for named traces and scope. They do not establish
retrieval relevance, grounding, real-vault consistency, provider compatibility,
native UI behavior or disclosure safety. This reference does not claim those
tests were rerun as part of its documentation update.
