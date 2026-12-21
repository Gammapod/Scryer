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
Dispose the view to detach without cancelling the inquiry. A reader that falls
behind its 128-snapshot buffer is disconnected with an error; reattach for the
current snapshot. Display history stays in memory for this session's lifetime
and has no scrollback cap or save/load support. No Avalonia frontend is bundled.
