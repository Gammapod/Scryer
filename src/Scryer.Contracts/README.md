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
`IEditorialInquirySession` is an optional capability; views must not infer
authorization from saved settings. Its `EditorialAvailability` distinguishes
available, unavailable and recovery-required states; reread after provider
settings operations and before offering the action because it is not included
in snapshot updates. Editorial stage progress is projected into
`InquirySnapshot.EditorialTurn`. Its typed result carries terminal outcomes and,
when needed, a single-use context-transfer confirmation ID. Await submission
through cleanup even after requesting cancellation. See the editorial-turn
section in [`docs/inquiry-display.md`](../../docs/inquiry-display.md) for
result-shape and sanitization rules.
Detailed host integration behavior and limitations are in
[`docs/inquiry-display.md`](../../docs/inquiry-display.md); invariant-to-test traces are in
[`docs/invariants.md`](../../docs/invariants.md).
