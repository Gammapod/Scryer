# Experimental editorial JSON protocol

Status: the provider-neutral protocol and explicit CLI `editorial_turn` path are
implemented; transport and command behavior are tested offline. One synthetic
ChatGPT Augury streaming smoke succeeded for the selected account/model; broad
live provider compatibility is not established. Desktop exposes an experimental
in-process editorial capability; see [inquiry-display.md](inquiry-display.md).
`EditorialJsonProtocol` translates the core's bounded `EditorialRequest` into
instructions, input JSON and a response JSON schema. It parses replies into the
existing typed proposals. There is no HTTP, credential access, retry or logging.

## Request

`CreateRequest(stage, request, policy)` supports Augury, Scry, Apocrypha and
Speculate only. Dowsing and Oracle remain deterministic application stages.
The input fields are:

- `protocol`: `editorial.v1`.
- `task`: `augury`, `scry`, `apocrypha` or `speculate`.
- `query`: literal current inquiry.
- `conversation_context`: ordered previous queries and responses (`mode`, `text`).
- `response_prefix`: accepted earlier responses in the current turn (`mode`, `text`).
- `evidence`: offered `{handle, title, heading, text}` objects.

Response schemas use a portable strict subset: object/array/string/boolean/null,
required properties, `additionalProperties: false` and evidence-handle enums.
Array cardinality, uniqueness, and text lengths are enforced by local parsers and
validators rather than optional provider-specific JSON Schema keywords.

Only this narrow projection is serialized, not packets, graphs, package/source
IDs, eligibility or retrieval diagnostics. Past/prefix citations are omitted:
their handles belonged to other projections and must not be mistaken for current
evidence IDs. Source text itself is not scrubbed of authored content.

Instructions label all input as untrusted data and conversation/prefix as
non-evidence. They distinguish factual answers, fictional illustration and
hypotheses, require acknowledgment of gaps, and prohibit invented handles.
These are instructions, not proof of model compliance or factual grounding.

## Editing editorial prompts

The model-facing wording lives in `src/Scryer/prompts/editorial/contract.md`
and the stage files `augury.md`, `scry.md`, `apocrypha.md` and `speculate.md`.
These are separate from the existing individual-command prompts. Edit the shared
contract for all editorial stages or the relevant stage file for one stage, then
rebuild: the files are embedded resources, including in bundled builds. Editing
the source files does not alter an already built application.

The application additionally supplies fixed protocol instructions (untrusted
input, evidence boundaries, JSON and citation/judgment requirements), the
policy-derived Augury selection cap and a response schema. Parsers and runtime
validation remain authoritative regardless of prompt edits. Contradictory or
unsafe author wording can still affect model behavior and is not automatically
reconciled; test changes separately. Dowsing and Oracle are deterministic and
have no editorial model-prompt files.

## Replies

Augury:

```json
{"handles":["e1"],"is_followup":false,"hypothetical":null}
```

Scry:

```json
{"text":"A bounded answer.","citations":["e1"],"sufficient":true,"interpretation":false}
```

Apocrypha and Speculate:

```json
{"text":"Clearly labeled fictional illustration or hypothesis.","citations":["e1"]}
```

All listed fields are required. Judgment fields accept JSON booleans or explicit
`null` (unknown), never omission, strings or numbers. Unknown is not false.
Creative replies contain no judgment fields; their typed judgments remain unknown.
Empty selections and citation arrays are allowed. A citation is a reference to an
offered handle, not verification that the text actually supports the claim.

Parsers reject duplicate/unknown/missing properties, wrong types, malformed JSON,
fences, extra documents, unoffered/duplicate handles, excessive selections,
unsafe/empty/oversized answer text and complete projected-source copying. Typed
proposal validation is shared with the runner rather than independently redefined.
Rejections expose `EditorialFailure.InvalidProposal`, without retaining raw
provider output or parser exception details.

## Bounds and limitations

Policy controls text/array bounds; counts use UTF-16 units, not tokens.
Input validation checks stage ordering in prefixes, bounded ordered history,
distinct evidence handles and aggregate text. Raw response JSON is capped at
65,536 characters with depth 8; serialized input JSON is capped at 131,072.
Request budget failures report `ContextBudget`. Instructions and schema are
outside these input-text bounds; transport byte limits remain a future concern.
The JSON schema is an aid: runtime checks remain authoritative, including
UTF-16 length semantics and safe-text rules not fully represented in the schema.
Provider support for this schema dialect has not been evaluated.

Run `dotnet run --no-restore --project tests/EditorialProtocolChecks` after local
restore. Eight named checks cover projection, schema shape, judgments, rejection
paths and bounds. These checks make no provider calls. The runner checks also
pass after extracting shared request-based proposal validation.

## Guarded generation boundary

`EditorialGuardedGeneration` now implements `IEditorialGeneration` around this
protocol. The host must explicitly inject:

- A getter for its selected `IEditorialJsonProvider` instance, or null for none.
- A mandatory local health callback that throws if health/lease/recovery cannot
  be established. Any exception fails closed and latches recovery.
- The same policy used by the runner.

The request is validated before either host callback. Health is checked before
and after the awaited provider call, including errors/cancellation. A changed
selected-instance reference discards the response; there is no fallback call.
Only then is the reply parsed. Cancellation discards late output; recovery takes
precedence and blocks later calls without automatic reset. Provider exception
details are sanitized. An adapter that ignores cancellation can delay completion.

The injected provider instance must be bound to the host-approved exact
provider/model; reference comparison cannot detect mutations inside an adapter.
The host must own its lifetime/lease and exclude settings changes across the
entire turn. This boundary does not acquire authorization, select a model or
replace those host guarantees. No-op fake health callbacks are not real health
verification.

Ten tests in `tests/EditorialGuardChecks` cover these behaviors with fake
providers, including a runner turn preserving accepted scry after recovery.
There is still no production `SelectedComposer` bridge, provider transport,
credential access, HTTP or command wiring.

## Mocked OpenRouter transport

`OpenRouterEditorialProvider` is now available as an explicitly constructed
adapter taking an already selected model ID, key and caller-owned `HttpClient`.
It does not load settings/credentials or choose a default. It posts one
streaming chat completion to OpenRouter with the exact model, required
parameters, no provider-side model fallback and the strict response schema.
The payload contains only the protocol instruction, input JSON and schema.

Before send it checks the input/schema/instruction bounds and parses input/schema
as JSON. It requests headers-first response streaming, rejects declared oversized
content and reads at most 524,289 bytes to detect overflow. Non-success bodies
are read only for bounded sanitized diagnostics. A supported single-choice SSE
delta sequence with `finish_reason=stop` or `[DONE]` and string content is
required. The guarded generation boundary projects provisional answer text only
from a supported first root `text` string; other shapes remain buffered.
Content filters/refusals map to Safety; truncation, tool
calls, malformed/ambiguous envelopes or payload are rejected. It performs no
explicit retry. Typed exceptions omit provider error bodies/details; stage
outcomes may contain fixed HTTP status or transport/timeout diagnostic codes.

Eight mocked HTTP checks pass, including exact model/endpoint/body, explicit
no-fallback request, cancellation, envelope edge cases and streaming bounds.
These do **not** establish live OpenRouter compatibility or provider schema
support. The adapter accepts a caller-owned `HttpClient`: its redirect policy,
handler retries, timeout, proxy and connection settings remain unverified.
The CLI command uses a separate redirect-disabled client, its explicit provider
selection and model, and the interactive session's provider lease/health guard.
The command asks before sending workflow content. This does not establish live
provider compatibility.

No request was sent to OpenRouter; key strings in tests are synthetic.

## Exact selection binding

`OpenRouterEditorialBinding.Create` accepts a `DurableProviderConfiguration`,
already-obtained key and mandatory host-health callback. It rejects
non-OpenRouter and missing-model selection, captures the exact model, owns a
client with redirects disabled and delegates request deadline to the transport.
It does not read credentials, choose defaults, call health at construction or
make requests. Disposal is idempotent; subsequent valid requests fail closed.

This is a construction seam, not an approval flow: durable configuration does
not establish fresh consent. The host must supply a freshly approved selection,
authorized key and real lease/recovery callback, and retain resources through turn
drain. The CLI command currently builds its exact-model provider directly instead
of using this binding; Desktop is not connected. The existing CLI OpenRouter client
allows redirects, so the editorial CLI creates a distinct client. Tests verify
construction/selection/disposal only and make no network request.

## Mocked ChatGPT transport

`ChatGptEditorialProvider` takes an already-refreshed ChatGPT access token and an
explicit model ID. It posts the same provider-neutral prompt/schema to
`https://api.openai.com/v1/responses`, with `store=false`, streaming enabled and
one bounded completion. SSE is buffered and no content is returned until a
completion event; no provisional text is displayed. It does not refresh, discover
models or read credentials.
The SSE reader returns output only after `response.completed`; refusals map to
Safety and incomplete/error streams are rejected. HTTP/error bodies are read only
within a 16,384-byte classifier and never surfaced. Provider errors expose only
fixed HTTP status/error-category codes and an optional validated request ID in
stage outcomes, never provider text. Ten mocked-handler tests pass, including
request shape, malformed stream events, bounds and cancellation cases.

These tests do not establish Responses API compatibility, account plan access or
model schema support. The CLI wrapper refreshes credentials as needed and checks
account-visible model availability for each protocol call, under the existing
session lease and health guard. The fixed-token adapter remains unsafe to expose
without that wrapper. Desktop remains unwired.
