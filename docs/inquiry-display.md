# In-process inquiry display (experimental)

The frontend-facing `IInquirySession` interface and display types are in
[`src/Scryer.Contracts`](../src/Scryer.Contracts/README.md), a project with no
engine dependency. The host supplies an implementation; the contract alone
does not configure a running session. The offline synthetic Avalonia view in
[`experiments/AvaloniaProbe`](../experiments/AvaloniaProbe/README.md) exercises
this contract without loading the vault or configuring a provider. It is a
display probe, not the production desktop application. Its view project uses
only the contract; a separate synthetic executable composes the engine.
These projects are an architectural boundary, not access control. Moving the
experimental types to a different assembly changes binary identity; rebuild
existing consumers.

`PackageWorkflow.CreateShell` supplies the same package-backed search, graph,
record integration and workflow wiring as the CLI. It takes an existing
package path, a caller-owned `SelectedComposer` and optional record session;
load a packaged record catalog and create a fresh record session separately if
record support is wanted. A host can pass the supplied handoff sink to this
factory from `RunningInquirySession`'s shell factory. Construction does not
validate the package eagerly, select a provider or authorize disclosure. The
caller owns the package lease, composer, output and any provider clients and
must keep them alive through all actions. A live host must separately obtain
explicit provider/model choice and disclosure and consent; neither this factory
nor saved CLI settings supply that authorization.

`HostedInquirySession.CreateOfflineForTesting(lease, fixture, fixtureResource)`
is a narrow host-ready composition boundary for synthetic experiments. It loads
the supplied package's record catalog, creates the shared workflow and exposes
`Session` for a view. After argument validation, it owns the lease and optional
disposable fixture resource, including if startup fails. Existing-package leases
do not own the underlying file. On `DisposeAsync`, it refuses new work, drains
the session and disposes the fixture resource and lease once, including for
concurrent disposal calls. The caller must not independently dispose transferred
resources. A fixture is trusted executable code: the testing API is **not a
network sandbox** and must not be supplied a live provider. It rejects the
built-in live composer types and mutable `SelectedComposer` fixture, but cannot
prove arbitrary code is offline.

`HostedInquirySession.CreateLive()` always fails without starting a session.
This boundary does not yet implement provider/model configuration, a disclosure
interaction or authorization. It does not use saved CLI provider selections.
No live capability is implied by the testing factory. The separate
[experimental saved-ChatGPT desktop host](desktop-host.md) implements a narrow
explicit-choice and consent path; it is not a general provider settings UI.
Broader close and cancellation UX remain open.

`RunningInquirySession` takes a factory for a fresh, exclusively owned `Shell`;
connect its `handoffUpdate` to the supplied sink. Use `TextWriter.Null` if no
terminal mirror is wanted. The host still configures providers and permissions.
`SubmitInquiryAsync(text)` takes literal scry text, not command syntax.
`SubmitActionAsync(new InquiryAction(kind, query))` accepts `Scry`, `Oracle`,
`Speculation`, `Apocrypha` or `Scour`. Inquiry questions are literal data,
including quotes and option-looking text. `Scour` interprets its query using
the [record search grammar](cli.md#records-and-choices). `Scry` requires nonblank text. The others accept an empty
question and preserve the corresponding shell's default/latest-query behavior
and apocrypha eligibility checks. The API does not yet expose a creative
start-label option. Submissions return false if busy, and a true result means
the action completed, not that its response succeeded. The player-input line
records its action kind separately from its literal query. This experiment presents ordinary validated scry
answers and automatic scry-to-oracle handoffs. It is **not** an offline mode
or a guard on provider calls. An accepted scry contributes one final answer,
even if the terminal already streamed it; it adds no oracle fallback trace.
For factual errors, the final scry line has `IsError` set. Its `ScryError`
distinguishes a returned response rejected by validation (`Rejected`) from
a handled exception during lookup (`LookupFailed`, including provider or
protocol errors). The snapshot gives recovery text rather than the rejected
draft or exception message; terminal diagnostics are unchanged. Neither
case automatically resubmits the inquiry.
If automatic speculation or apocrypha follows, its distinct activity and
final response appear after the factual answer in the same turn. A handled
creative error is shown as a generic error response without its exception
message. If apocrypha trigger relationship selection fails,
`Diagnostics` contains a turn-tagged `ApocryphaRelationshipFailure`; no
apocrypha response is invented. The factual answer remains visible.
Normal shell workflow runs; if it takes an unmigrated path, the task reports
`NotSupportedException` after execution, without replaying it. Do not retry
automatically. Ready means another inquiry can start, not that the answer succeeded.
An unexpected exception still faults the submission task; if no response was
yet shown, the snapshot contains a generic interrupted response instead of
leaving an apparently unanswered turn. Exception details are not projected.

`Attach()` gives a disposable view: render `Initial`, then render each snapshot
from `Updates.ReadAllAsync()` on the UI's own dispatcher. `Transcript` is an
alias of the existing ordered `Conversation` sequence, not a second history.
It contains action lines, responses, and structured record-search blocks tagged
with their turn; a block remains after its active selection expires. Its
`RecordSearch` data is display metadata, not source evidence. A historical
`MenuId` is not proof of an active choice: compare it to the current snapshot's
`RecordSearch.MenuId` and let the shell validate selection. Snapshots also contain
revision, activity and fallback trace. An
inquiry is visible from submission. For factual scry and automatic oracle,
speculation and apocrypha, enabled provisional fragments appear in one
turn-and-response-scoped line with `Status = Provisional`;
the final accepted result replaces that text, while rejection or interruption
replaces it with a safe error. `Status` is not a grounding guarantee. A view
must label provisional text and replace its displayed response when a new
snapshot arrives. Older snapshots already received by a consumer can retain
drafts; replacing a response does not retract anything a consumer displayed,
copied or logged. Session logging also records terminal fragments when enabled.
Explicit oracle and creative actions use the same provisional lifecycle.
`RelatedTopics`, when present, contains the offered titles, originating turn
and an opaque session-local menu ID. `SelectRelatedTopicAsync(id, number)` uses
the shell's current offer and starts a literal scry for a valid one-based choice.
It returns false for busy, stale or invalid choices. A stale ID leaves a newer
menu intact; an out-of-range number consumes the matching menu without starting
a turn. Any accepted action dismisses the previous menu. These typed-API
failure semantics differ from entering an invalid number in the CLI, which
prints an error and advances a command turn. `RecordSearch` contains the latest
scour's result status, ordered configured display columns, lock flags, and
omission indicators; it clears on the next accepted action. It contains no
record body or undisplayed metadata columns. When rows exist, the report contains
an opaque session-local `MenuId`. `SelectRecordAsync(id, number)` validates the
current offer in the shell, opens the chosen record without a key, and adds the
safe payload as a distinct `Record` response in session scrollback. A false
result means busy, stale or invalid selection; stale IDs do not dismiss a newer
offer, while an invalid number consumes its matching offer without a turn.
Other accepted actions dismiss the offer. Failed or unsafe opens show an error,
not the body. Search queries, displayed metadata, and opened record bodies remain
in in-memory snapshots for the session, including on later attachment; earlier
copies cannot be erased by the application. Search itself does not open records.
An accepted `Record` response has a `RecordSelection` reference with the original
session-local `MenuId` and one-based `Number`; failed and interrupted responses
have none. A consumer can match it to a historical search row to present its
retained body without submitting another read. This reference is not a current
offer, record identity, or permission to select an expired menu. The session
still retains the body in the response; whether it is printed in a transcript is
a view decision. The shell's existing terminal output is unchanged.
Explicit reads by ID and key-bearing reads are not yet exposed by this API.
Existing shell logging can record payload output; snapshots and packaged data
are not an access-control guarantee.
`Stages` records the search, selection, composition and validation stages
reported by the lookup, tagged by turn. It contains neither the diagnostic
details nor a guarantee that a provider's answer is grounded. Other lookup
adapters may report fewer stages.
For host shutdown, `RunningInquirySession.DrainAsync()` permanently refuses
new actions and choices and asynchronously waits until the accepted shell action
has finished using its resources. Await it before disposing the caller-owned
package and provider resources. Repeated drains are safe; faults remain on the
original submission task. Drain does not cancel an operation, so it can wait
indefinitely, and does not dispose resources or detach views. The UI's close,
waiting and cancellation policy remains undecided. A Ready snapshot does not
mean a drained session accepts another action.

Dispose the view to detach without cancelling the inquiry. A reader that falls
behind its 128-snapshot buffer is disconnected with an error; reattach for the
current snapshot. Display history stays in memory for this session's lifetime
and has no scrollback cap or save/load support. The Avalonia desktop foundation
is in `src/Scryer.Desktop` and is not yet a production release; see
[desktop-host.md](desktop-host.md).

## Editorial turns (optional capability)

Coordinated desktop sessions may implement `IEditorialInquirySession`; ordinary
or explicitly offline sessions need not. `EditorialAvailability` distinguishes
available, unavailable and recovery-required states; a settings change may alter
it between reads. Re-read it after provider-settings operations and immediately
before offering/submitting an editorial action; it is not a snapshot update
stream. The desktop startup disclosure covers
editorial turns and their separate in-memory packet history. Provider choice
remains application-owned with no fallback. `SubmitEditorialTurnAsync(question)`
returns typed busy, unavailable, recovery and terminal statuses. Its task
completes only after the turn has drained. Cancellation requests stop work where
the active adapter honors the token; the task still waits for cleanup, and the
session does not become ready until then.

The revisioned snapshot stream publishes a sanitized `EditorialTurn` projection
with fixed stage/status enums, application-authored reason codes and validated
diagnostic references. For generators that emit answer-text fragments, the projection
can be revised during the turn with cumulative provisional response text.
Guarded ChatGPT and OpenRouter editorial transport projects answer text only when
the structured response starts with a literal root `text` string. Other valid
field orders or escaped property names remain buffered until validation.
`Attach()` captures the current snapshot and subscription
together, so a late attachment starts from the latest projection; attached
subscribers receive the same successive snapshots. Updates replace the response
with the same identity, not append another response. That identity is the
containing `EditorialTurnView.Turn` plus `EditorialTurnResponse.Mode`, which maps
one-to-one to the `Scry`, `Apocrypha` or `Speculate` response-producing stage.
Dowsing and Augury remain stage-progress-only.

`EditorialTurnResponse.Status` distinguishes `Provisional`, `Accepted` and
`Interrupted`. Provisional text is cumulative display-only text and is not
validated, cited as accepted, added to packet history or evidence, or proof of
grounding. Only the completed proposal is validated. On acceptance, the final
validated response and citations replace provisional text at the same identity
and status becomes `Accepted`. On validation rejection, rejected proposal text
is not projected; the stage reports a sanitized failure and any provisional
response is resolved as `Interrupted`. Cancellation or another failed turn also
resolves remaining provisional responses as `Interrupted`; previously accepted
responses remain accepted. The status enum has no `Rejected` value. A failed or
cancelled turn may still contain accepted responses from earlier stages.

The projection contains no packet internals, source graph, evidence projection,
raw provider payload, exception text or diagnostic internals. Final response
text and citations are player-facing content, not proof of grounding. Consumers
must render provisional status distinctly and replace their displayed response
when a later snapshot changes its status or content. Earlier snapshots,
screenshots, copies or logs may retain provisional text; updates cannot retract
what a consumer already displayed or retained. The snapshot retains the latest
editorial turn projection for later attachments.

When packet context would cross an exact provider/model identity, the first
submission returns `ContextTransferRequired` without starting a turn or making a
provider call. Its opaque confirmation ID is single-use and binds a second
submission to the same `From`/`To` identities. Stale, mismatched or reused IDs
return `InvalidConfirmation`; settings changes are checked again before
generation. There is no automatic confirmation or fallback.

`ContextTransferRequired` includes `ContextTransfer` and no `Turn`; accepted
work returns `Turn` with a terminal status (`Completed`, `Partial`, `Failed` or
`Cancelled`). Other submission statuses include neither. Failed or cancelled
turns can still contain validated partial responses in their `Turn`.
