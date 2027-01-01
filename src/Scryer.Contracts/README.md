# Frontend session contract

This project contains the in-process frontend-facing session interface and
display data types. It has no engine or UI-framework dependency.
`IInquirySession` is implemented by the application and injected into the
frontend by a host. The interface is experimental and may evolve with frontend
work; changes require coordination with the application owner.

## Attach and submit

1. Call `Attach()` to obtain a view. Render `Initial` before reading
   `Updates`. The initial snapshot and subscription are captured together;
   subsequent snapshots carry increasing revisions. Dispatch UI updates on the
   frontend's UI thread.
2. Call `SubmitInquiryAsync` for a literal scry, or `SubmitActionAsync` for a
   `Scry`, `Oracle`, `Speculation`, `Apocrypha` or `Scour` action. The inquiry
   text for scry/oracle/creative modes is data, not command syntax. Scour uses
   its record-search grammar. Scry requires a nonblank query; other modes accept
   an empty query. `RecordSelection` is not submitted as a normal action.
3. A false return means the session was busy; true means the action completed,
   not that generation or a record search succeeded. Exceptions can still fault
   the task; do not automatically retry. `Activity == Ready` means another
   action can be submitted.
4. Dispose the view when it is no longer used. This stops observation, not an
   in-flight action. If a view falls behind its bounded update channel, it
   completes with an error; attach again to obtain the current snapshot.

## Display boundaries

- `Transcript` and `Conversation` are aliases of one ordered display sequence,
  not separate histories. Entries are tagged by turn and output kind. Record
  search entries carry structured metadata; opened records carry their body.
  Accepted editorial response entries retain resolved `Citations` display
  labels; they are not raw citation handles or source-opening capabilities.
- Research graph nodes' `ResolvedCitations` contain accepted, stage-resolved
  display occurrences in recent packet order, including the static opening.
  Duplicates remain; unresolvable identities are omitted. These detached display
  values do not expose source bodies or paths and do not establish grounding.
  Legacy node `Citations` references use runner-local turns, not transcript turn
  IDs; do not join them to transcript entries.
- `Provisional` is unvalidated output. Render it as such and replace the
  response when a later snapshot finalizes or rejects it. A retained earlier
  snapshot, screen capture or log may still contain a provisional draft.
- `RelatedTopics` and `RecordSearch` describe the **current** offers. Select a
  one-based number with the offer's opaque ID via `SelectRelatedTopicAsync` or
  `SelectRecordAsync`. False means busy, stale or invalid. A stale ID does not
  dismiss a newer offer; an invalid index consumes the matching offer without
  starting a turn. Other accepted actions dismiss existing offers. Historical
  transcript blocks are not themselves proof a choice is still active.
- Record results contain only configured display columns and omission flags.
  Record selection opens without a key; safe payloads remain in transcript
  scrollback in memory, including for later attaching views. Explicit reads by ID
  and key-bearing reads are not exposed. The contract is not an access-control
  guarantee.
  An accepted `Record` response's `RecordSelection` contains its originating
  session-local `MenuId` and one-based `Number`, so a view can associate its
  retained body with that historical row. Failed and interrupted responses have
  no reference. It is not a record identity or a live selection offer.
- `Stages`, `Trace` and `Diagnostics` are display observations, not source
  evidence, verified model reasoning or a guarantee of grounding. The engine
  retains its own bounded model-facing history separately.

Host construction, provider selection and consent remain application-owned.
When `IProviderSettingsSession` is available, inspect capability flags rather
than assuming every settings action exists. Refresh `Snapshot()` after an
operation: `PriorConfigurationState` is coarse, not a before/after record.
Recovery can suppress active and saved entries without proving credentials
were removed. A local credential indicator does not prove validity.

Provider discovery and activation require their own disclosures and approvals.
In the current coordinated backend, activation proposals are single-use and
expire; progress reports are notifications, not rollback guarantees. Commit
progress is reported non-cancellable, though cancellation may be observed at
later boundaries; cancellation after a request or write can require recovery.
`Busy` may precede validation and does not consume a proposal.
On `RecoveryRequired`, remain offline and seek independent review; do not retry
or bypass the marker through another entry point. See
[`docs/operations.md`](../../docs/operations.md).

`IEditorialInquirySession` is an optional capability; views must not infer
authorization from saved settings. Its `EditorialAvailability` distinguishes
available, unavailable and recovery-required states; reread after provider
settings operations and before offering the action because it is not included
in snapshot updates. Editorial stage progress is projected into
`InquirySnapshot.EditorialTurn`. This projection is updated in the same
revisioned `InquirySnapshot` stream while a turn runs; supported answer-text
fragments can publish snapshots before submission completes. Guarded ChatGPT and
OpenRouter editorial transports project only supported, unambiguous root answer
strings; other shapes remain buffered until validation. `Attach()` captures the
current projection and update subscription together, so late-attaching views
receive the latest state, and attached views converge on the same revisions.
Responses are cumulative, not deltas. Their stable identity is the pair
`EditorialTurnView.Turn` and `EditorialTurnResponse.Mode`; `Mode` maps directly
to the corresponding response-producing stage (`Scry`, `Apocrypha` or
`Speculate`). A later snapshot replaces that identity's response rather than
adding another response. Dowsing and Augury publish stage progress only.
Accepted response citations are resolved display labels, not evidence of
grounding or stable source IDs. `EditorialTurnView.OracleTopics` contains
read-only topic labels after a successful Oracle stage. Once the turn finishes,
`OracleOffers` supplies ordered `EditorialOffer` entries with distinct opaque
`EditorialOfferId`s, including when labels duplicate. Use
`SelectEditorialOfferAsync(id, confirmation, cancellationToken)`. Selection
submits its label as a normal editorial inquiry; no source is pinned.
The offer list is published atomically with Ready and is also present on
reattachment and the final submission result. It expires on any accepted
command or session drain, not on a timer. Unknown or expired IDs return
`StaleOffer`; `Busy` does not consume an offer. Transfer approval is separate,
single-use and bound to the same offer and exact identities: call again with
the returned confirmation only after explicit approval. Never automatically
confirm or retry. If an identity changes between session validation and runner
start, the already-accepted action fails closed with `InvalidConfirmation` and
no replacement confirmation; its offer is expired. Citations remain read-only.

`EditorialTurnResponse.Status` is `Provisional` while streamed text is
unvalidated, and `Accepted` only after the completed proposal passes host
validation; accepted text and citations replace the provisional response at
the same identity. A rejected final proposal is not exposed as response text:
the response-producing stage has its sanitized failure outcome, and any
remaining provisional response becomes `Interrupted`. Cancellation or another
turn failure likewise resolves remaining provisional text as `Interrupted`;
already accepted responses remain accepted. There is no `Rejected` member of
`EditorialTurnResponseStatus`. Treat provisional text as unvalidated and never
infer grounding from accepted status or citations.

The projection exposes response text, final citations, fixed stage/status
enums, application-authored reason codes and validated diagnostic references.
It does not expose packet internals, source graphs, evidence projections, raw
provider payloads, exception text or diagnostic internals. This is a
presentation/sanitization boundary, not an access-control guarantee: consumers
may retain earlier snapshots containing provisional text. Its typed submission
result carries terminal outcomes and, when needed, a single-use context-transfer
confirmation ID. Await submission through cleanup even after requesting
cancellation. See [`docs/frontend.md`](../../docs/frontend.md) for frontend
lifecycle details.
Detailed host integration behavior and limitations are in
[`docs/editorial-workflow.md`](../../docs/editorial-workflow.md); invariant-to-test traces are in
[`docs/invariants.md`](../../docs/invariants.md).

## Optional editorial metrics

When the session implements `IEditorialMetricsSession`, read its
`EditorialMetrics` property to pull a detached, session-local snapshot after
attachment or later. It does not publish notifications; refresh explicitly,
including after awaited editorial actions. Editorial runners collect metrics by
default, without an environment flag. Unavailable or failed snapshots report
`Enabled == false`.

The bounded window contains up to ten ended runner turns, including failed,
cancelled and interrupted turns; in-progress and pre-packet rejections are not
included. `RecentCompletedTurns` contains finalized entries in that window.
The comparison's baseline consists of preceding ended turns, excluding the
latest, and can include failures and interruptions. Its medians carry sample
counts; unavailable values are null, not zero. A disabled snapshot has no
comparison; an enabled empty snapshot has no latest turn and an empty baseline.
Reported cost is optional provider metadata, not verified billing.

The snapshot is in-memory, not persisted by the application, and requires no
additional provider request. It intentionally omits questions, responses,
sources, credentials, paths and exception details, but timings, usage and
selected model identifiers reveal activity and configuration. This is not a
privacy guarantee. See [EDITORIAL-METRICS](../../docs/invariants.md#editorial-metrics--optional-session-local-recent-turn-report)
for collection details, identity filtering, limitations and test traces.
