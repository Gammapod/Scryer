---
purpose: "Maintained work queue: previous checkpoint, current priority, dependencies, and later ideas."
when_to_read: "Before choosing or planning work and when reviewing current project direction."
when_to_update: "When priorities or dependencies change, and at each checkpoint or commit boundary."
---

# Backlog

This is a prioritization aid, not a release schedule. The four
[draft specifications](design_spec/01-product-architecture.md) remain the
broader product-intent reference. Ideas below are not all approved designs.

## Previous

**Latest commit:** `f736eb5` — Some convenience/qol ui features.

## Now

**Editorial opening turn (in progress):** The provisional opening copy is in
`src/Scryer/prompts/editorial/turn_0.md`, embedded by the existing editorial
resource rule. It is not yet loaded, displayed, or added to packet history.
Next, implement a promptless turn-zero packet with package-resolved seed evidence
and authored Oracle suggestions, then project it to the frontend. Preserve
first-user-turn numbering and distinguish the static text from validated model
output and real diagnostics. Synthetic checks must cover missing or ambiguous
articles and history/projection behavior; frontend presentation requires UX
coordination. No provider requests or vault changes were made.

**Editorial prompt authoring (uncommitted):** The existing editorial instructions
are separated into embedded Markdown resources under `src/Scryer/prompts/editorial`.
Each model-facing stage has its own file and shares `contract.md`; deterministic
Dowsing and Oracle have no model prompt. Protocol safety/JSON instructions and
the dynamic selection limit remain application-owned. The prior CLI prompt files
are unchanged. Rebuild to incorporate edits; synthetic protocol checks establish
resource composition and local validation, not live model behavior.

**Editorial structured-stream safety correction (uncommitted):** Guarded
ChatGPT/OpenRouter editorial generation projects decoded answer fragments instead
of forwarding cumulative raw JSON. A bounded decoder supports a literal first
root `text` field; unsupported, ambiguous or malformed prefixes stop provisional
projection while the final proposal remains subject to validation. Synthetic
mock-HTTP adapter-to-session checks cover split escapes, incomplete streams and
invalid final proposals. No provider calls were made. This does not establish
live compatibility, grounding, or frontend behavior.

**CLI packet command slice (checkpointed):** Added explicit
`editorial_turn <question>` dispatch and an opt-in host that confirms disclosure
before each turn. It uses the current exact provider/model, ordinary CLI lease and
health checks, a separate in-memory packet history, and a second confirmation
before context crosses provider/model identities. OpenRouter uses a distinct
redirect-disabled client. ChatGPT refreshes credentials and validates its account
catalog before each protocol call under the session lease. Denial makes no
provider call; there is no retry or fallback. The synthetic/fake-provider consent
check and explicit command-routing checks pass. This does not test the production
provider factory or broad live provider/schema compatibility.
The user's session log showed two Augury failures with only `provider_failure`,
while ordinary scry reached its existing flow. The prior outcome intentionally
discarded all detail, so that log cannot identify whether the failure came from
HTTP, transport, or ChatGPT refresh/catalog. Adapters now propagate bounded
application-authored diagnostic codes (provider HTTP status, transport/timeout,
or ChatGPT auth/catalog) without response bodies or exception text. The classifier
now distinguishes unrecognized/non-JSON error envelopes and carries only a
validated `req_` request ID through to the CLI for support correlation. A rerun is
needed to identify the cause; this is not a compatibility fix by itself. The user
authorized live diagnostic attempts used a temporary synthetic vault and the
selected `gpt-5.6-luna` model only. With the expanded structural classifier, the
latest full Augury result is `chatgpt_http_400_error_missing_field`: the bounded
body was a JSON object without a top-level `error` field, and no validated
request ID was returned. A controlled same-model synthetic A/B accepted the
existing selector, accepted editorial input/instructions with the old streaming
envelope and minimal schema, and reproduced HTTP 400 when only `stream` changed
to false. A matching request with `stream` omitted also returned HTTP 400.
Low-reasoning was false in the comparisons. The adapter now streams while
buffering internally, and the full experimental Augury schema passed one direct
synthetic live call. This is limited evidence for this account/model path, not a
general provider claim. No provider text was surfaced or retained. Since
the observed failure is HTTP 400, the Augury schema's optional constraints
(`uniqueItems`, item-count and string-length limits) were removed from wire
schemas in favor of existing local validation. This is a portability hypothesis,
not a confirmed cause or live compatibility result. ChatGPT/OpenRouter transport
tests now inspect bounded synthetic error envelopes and verify allowlisted status,
API-category, schema-keyword, unrecognized/non-JSON/structural and validated-reference output
without leaking messages.
Verification: 10 ChatGPT, 7 OpenRouter, 4 binding, 10 guard, 9 protocol, 25
runner/CLI, 13 package, 5 metadata and 529 legacy checks pass; `TwoCallChecks`
and the app build pass. Existing NU1903 (YamlDotNet advisory) and CS9113
(unread shell parameters) warnings remain.

**Next:** ChatGPT editorial transport now uses the established Responses SSE reader,
buffered until completion; no provisional UI text is emitted. Focused offline tests
cover completion, refusal, incomplete/malformed events, response bounds and no-store
streaming request shape. One direct synthetic Augury live verification succeeded;
however, the user's real Augury turn now fails as `invalid_proposal`. Added fixed,
content-free Augury validation categories (JSON/root/field/handle shape, item type,
selection limit, judgment and scope) through stage output. The ambiguous
`augury_handles_shape` category was split because the default selection cap is 3;
the prompt now explicitly asks for at most that many handles. A later user-provided
`scryer-session.log` shows three completed editorial turns, with Augury and Scry
succeeding each time. This is encouraging; the earlier failure's exact cause is
still unknown, and this log alone does not prove the prompt change fixed it.
Production CLI provider-factory/lifecycle seam and other stages remain unverified.
Then review diff and checkpoint.

**Live editorial incremental transport (earlier uncommitted work; display
forwarding superseded by the safety correction above):** The existing
incremental editorial callback is now connected to ChatGPT Responses SSE and
OpenRouter chat-completions SSE adapters. Both return only after a complete stream;
the guarded generation layer validates the final proposal while cumulative deltas
remain provisional. ChatGPT's CLI credential-refresh/catalog adapter delegates to
the same exact-model streaming transport. No provider/model fallback or selection
change was added. Non-incremental injected adapters retain buffered behavior on
the same selected provider. Streaming byte bounds are enforced during reads.
Mocked-HTTP provider checks (11 ChatGPT, 8 OpenRouter), guard checks (10), and
desktop editorial checks all pass offline. The concurrent context-transfer edit
required `Scryer.Contracts` references in source-linked test projects; its
implementation was preserved, not replaced. No provider calls, vault transfer or
paid usage occurred. Stop for frontend review. These tests establish neither live
provider compatibility nor grounding.

**Desktop editorial session API (uncommitted implementation):** Added optional
`IEditorialInquirySession` to the existing in-process session path, bound to the
approved active provider/model, with no fallback. Startup disclosure authorizes
editorial turns; exact identity changes require a single-use, question-bound
confirmation before packet context is transferred. Final outcomes are typed;
sanitized stage progress is projected through the existing revisioned snapshot
stream. The runner remains separate from `EditorialPacket` at the frontend
boundary. The session task waits through cancellation cleanup and host shutdown
disposes the SQLite editorial source only after drain. Synthetic checks cover
approved provider routing, busy behavior, transfer confirmation, progress and
source lifetime. UX review flagged missing live progress, confirmation binding
and capability visibility; all three are now represented in the API and docs.
The UX owner confirms Avalonia can proceed with no blocking contract gap; stage
presentation is UX-owned. Availability is a property rather than a snapshot
event, so the UI should reread it after settings operations and before offering
editorial submission. Avalonia integration is still separate. Next: consider
provider-settings gate-specific tests, run the broader offline suite, then review
diff and checkpoint. No live editorial quality or
provider-compatibility claim is established.

**Incremental editorial response contract (host slice):** Added optional
`IIncrementalEditorialGeneration` and a response status in the frontend contract.
Incremental-capable generators can publish cumulative text-safe provisional
snapshots; final proposal validation remains authoritative, and failed/cancelled
provisional text is marked interrupted. Buffered generators are unchanged. The
gated synthetic check passes in `EditorialDesktopChecks`; no provider adapter,
transport, or frontend view was changed. Stop here for frontend review before
connecting a generator or changing presentation. No live provider/vault was used.

**Incremental editorial Avalonia probe (experimental checkpoint):** Added an
opt-in mode to `experiments/AvaloniaProbe` that composes the real
`SessionWindow` with the current editorial session contract and a synthetic
`IIncrementalEditorialGeneration`. Explicit terminal releases gate two
cumulative provisional revisions; `accept` releases the final proposal for
validation. The focused fixture check and exact launch/walkthrough are
documented. This is not product UX, and the fixture check does not establish
view-applied revisions or pixels. Stop for frontend review before any
presentation changes or broader host integration. No vault/provider/network
access.

**OpenRouter host-binding slice (uncommitted, local construction only):**
`OpenRouterEditorialBinding` requires an existing durable selection naming
OpenRouter and a nonempty exact model, plus a caller-supplied key and health
callback. It owns a no-redirect client and exact-model guarded adapter. It makes
no credential reads or requests. Four binding checks pass. Durable configuration
alone does not prove fresh approval, and this class does not acquire/hold a
production lease or connect to `Program`/desktop. The existing CLI client allows
redirects and was not reused. Next: design host ownership around approval,
session lease and credential seams; determine how to pass a fresh approved
snapshot. No requests or commit.

**OpenRouter transport slice (uncommitted, mocked HTTP only):** Added an explicit
key/model-bound `OpenRouterEditorialProvider` implementing the provider-neutral
JSON transport. It requests one completion, exact selected model, strict schema,
required parameters and `allow_fallbacks=false`; it caps request/response bodies,
rejects ambiguous/refusal/tool/filtered/truncated envelopes, and does not parse
non-success bodies. Seven mocked-HTTP checks pass alongside 10 guard, 8 protocol
and 22 runner checks; app build succeeds. This is not connected to saved settings,
credential lifecycle, `SelectedComposer`, a production client factory or command.
The standalone adapter's caller-supplied `HttpClient` policy is not verified.
`OpenRouterEditorialBinding` creates a separate no-redirect client but does not
establish fresh approval or acquire the host lease. No live provider/model/schema
compatibility is established. No UI/model activation, commit or external request.

**Editorial guard slice (uncommitted):** `EditorialGuardedGeneration` connects the
protocol to an explicitly injected selected JSON-provider instance and mandatory
health callback. It checks health before/after awaited work, discards results
after selection replacement or cancellation, sanitizes failures, and latches
recovery with no automatic reset/retry/fallback. Ten fake-provider guard checks,
eight protocol checks and 22 runner checks pass; the application builds.
This is not wired to `SelectedComposer`, real settings/leases, HTTP or commands.
Host approval, immutable exact-model adapter identity and whole-turn settings
exclusion remain integration requirements. Next recommended slice: one provider
transport adapter with mocked HTTP only, keeping live requests and UI deferred.
No subagents, provider traffic or commit; unrelated agent-configuration edits were
left untouched. Existing NU1903/CS9113 warnings remain.

**Editorial protocol slice (uncommitted):** Provider-neutral request serialization,
request-specific response schemas and strict JSON parsing are implemented without
transport or command exposure. Eight focused protocol checks and 22 runner checks
pass; the application builds. [Protocol reference](editorial-protocol.md) records
explicit null judgments, local handle scope, context/evidence separation and bounds.
No live provider/schema compatibility is claimed. The fake-provider guard boundary
is now implemented in the slice above, before adding transport or UI.
This slice did not rerun the package/full legacy
suites; no new commit or provider calls.

**Editorial workflow — recovered C# core/package slice (uncommitted):**
The experimental runner, deterministic policy, bounded projection/validation and
source/generation contracts now live separately under `src/Scryer/Editorial`.
A SQLite source adapter and synthetic compiled-package demonstration pass focused
offline checks: 22 runner checks, 13 package checks, and the four-turn demo.
Article-scoped metadata replaces the Python
fixture's independent section permission rule. At this checkpoint, no production
`editorial_turn` command or live provider adapter was exposed.
Interrupted provider/session edits were archived outside the repository and
removed from the active build; legacy shell/contracts/composers are unchanged.
The local recovery archive is
`C:\Users\Scramble\AppData\Local\Temp\opencode\scryer-editorial-paused-0be5648fe7d546b2a42e2a04035c6f55`;
it contains an integration patch and unfinished source/tests, not a supported
implementation. Do not blindly reapply it.

**Incremental development agreement:** Work serially in bounded slices; stop at
each verified outcome rather than expanding into concurrent integration work.
The provider-neutral protocol, guarded generation boundary and both mocked
transports are tested offline. The CLI command now uses the host's current exact
provider/model, lease and recovery lifecycle. Preserve `SelectedComposer` health
checks and keep packet history isolated. Existing selector contracts lack
follow-up/hypothetical judgments and interpretation; do not invent them. No second
commit made. Current verification is focused, not a fresh full regression run;
existing NU1903 and CS9113 warnings persist.

**Editorial metadata and synthetic turn checkpoint (`ce1faa0`):**
`experiments/EditorialTurn` now exposes a four-turn synthetic runner, frozen packets,
bounded projections and deterministic oracle with 25 passing offline tests.
[Experiment plan and status](editorial-turn-experiment.md) distinguishes implemented
comparison policies from product proposals. Approved starting policies are deterministic
speculation, explicit-true-only apocrypha eligibility (missing is ineligible), and
separate experimental history. Connectivity thresholds, the particular decision table,
empty-evidence and continuation policies remain provisional. Existing commands are
unchanged at that checkpoint; no production `editorial_turn` existed. Compiler validation and a read-only
v5 metadata catalog now expose Allowed/Denied/Missing/Invalid from retained article
Markdown. No package schema bump or migration is needed; existing v5 packages with
the field work unchanged and missing metadata is ineligible. The accessible author
guide and one header verify top-level article boolean form; no section override or
inheritance was inferred. No canon edit or compilation occurred.
Five focused compiler/package tests pass; see EDITORIAL-METADATA in invariants.
The user authorized and committed this checkpoint, then authorized the C# workflow
slice above. The Python fixture remains an isolated comparison, not a production
section-permission schema.
Shared-session/provider integration remains future work; full-article expansion,
vectors and reranking remain separate experiments. `TwoCallChecks` and 526
`Scryer.Tests` checks also passed with `--no-restore`; NU1903 remains.
No live evaluation is authorized. This exploration supersedes the older general
hold on editorial workflow work below, not release-safety tasks.

**Desktop launch follow-ups:** Independently review actual dependency advisories
before distribution; the current offline durable-store test reports NU1903 for
YamlDotNet 18.1.0 (GHSA-r5w3-c3gf-w53h). This warning is not an exploitability
assessment. Provide a recovery experience that independently verifies
ambiguous writes without automatically clearing markers. Document direct
OpenRouter remote-revocation limitations and consider a key-settings link; local
credential removal is not remote revocation. Maintain and review any future
budget-default policy for freshness, price and availability rather than inferring
cost from model names. Add UI interaction tests beyond synthetic host checks.
Cooperative leases do not constrain older binaries, direct APIs or hostile
processes, and are not an OS sandbox.

**Unified launch review:** Normal desktop launch now enables settings and starts
with the approved exact saved provider/model or offline. An absent desktop store
offers an explicitly confirmed one-time import of the legacy ChatGPT selection;
decline records offline, both under lease and recovery marker. `--settings` and
legacy `--provider` are rejected with guidance; `--offline` stays local-only.
Two source/package approvals remain. Synthetic offline checks do not establish
native dialog interaction, live compatibility, grounding or published packaging.
The composition host's startup failure guidance now directs both providers and
saved-offline sessions to local-only `--offline` and independent recovery; it
does not diagnose the specific cause or replace a dedicated recovery workflow.
Normal startup rechecks the full desktop configuration, including inactive
models and absent versus offline, through approval and under the session lease.
Older public selection-only host APIs remain callable and do not provide this
full-snapshot guarantee; review their compatibility and eventual retirement.

**Provider coordination:** The shipped CLI enables interactive sessions
and `--chatgpt-models` with an exclusive provider lease. Standalone login/logout
also holds the lease and a recovery marker; the live ChatGPT decision experiment
holds the lease through refresh, catalog and decision calls. Unconfirmed credential
operations, including some cancellations, retain the marker and require independent
recovery. Explicit local development commands and `--version` remain available.
Normal desktop settings startup and plain `--offline` are available. No fallback is attempted.
This is temporary and significant:
the single-directory lease is implemented for the injected settings backend and
synthetic and standard saved-ChatGPT desktop session lifetime, but is not wired
through all production provider sessions or cached credentials. An explicit lease-bearing ChatGPT refresh API
places a marker before rotation and retains it on ambiguous failure; production
is wired to standard saved-ChatGPT and desktop settings composers and standalone
model listing. Desktop settings borrows the host-owned session lease.
Cooperative two-process exclusion is checked on Windows, not forced-crash recovery.
The refresh lease must be held throughout the full provider session. Direct lower-level APIs and older binaries
can bypass cooperative coordination; it is not a security sandbox.
The broad `tests/Scryer.Tests` suite now passes 526 checks using a test-only CLI
executable built from production startup source. Its subprocesses use fresh
synthetic settings roots, disable system credential stores and deny provider
HTTP. This is not a test of the production executable's actual user-directory
resolution, live provider behavior or an OS network sandbox.

**Provider settings integration:** Normal Windows desktop startup
(also `--dev-compile` or `--vault <path>`) exposes a typed service for staged OAuth setup, saved switching,
separately approved saved-model changes, offline and confirmed removal; typed
OpenRouter and ChatGPT discovery are experimental and separately authorized.
The typed service now supports credential-only
connection and connected-without-model status. The typed backend now uses a
write-ahead marker to block ambiguous credential/configuration writes across
restart. Legacy selection reads and writes check a pre-existing marker, but that
check is not a lease and older binaries and direct APIs share credentials.
Cross-entry-point enforcement and independent verification remain blockers;
other entry points must not be used to bypass the block. Marker file contents
are flushed; directory-entry power-loss durability is not guaranteed. An
optional amber panel presents active/saved/offline status, credential-only
connection, exact saved-model selection and change, confirmed credential-only
removal and separately authorized provider discovery. Frontend lifecycle and
visuals and live OAuth remain under verification. The CLI's separate selection
can be imported only through the explicitly confirmed one-time offer described above.
Synthetic offline checks cover proposal expiry, cancellation and ambiguous commit
recovery, not live provider compatibility. Credential and configuration stores are
not atomic together. Indeterminate writes require independent recovery; no
in-app marker-clear workflow exists. After
confirmed ChatGPT revocation the service attempts to delete only a cleared file
under the refresh lock; cleanup failure can block new login. ChatGPT staging can
create a local host-identity file. OpenRouter local removal
cannot be described as remote revocation; documented deletion requires a separate
management key, which this work does not request. No live calls were made.
OpenRouter discovery requires separate network authorization and a saved key,
and returns at most a bounded first page without selecting a model. The user
reports manually finding ChatGPT and OpenRouter models and switching between them
in the current UI without typing model names. This was not independently reproduced
and does not establish comprehensive live compatibility, grounding or pricing. The
ChatGPT discovery adapter now uses the session lease and cancellable refresh,
then a bounded sanitized catalog request. Cancellation or failure during a
rotating refresh can retain a recovery marker and disconnect; recovery takes
precedence over cancellation and requires independent review. The disclosure
identifies the credentials, network address and refresh risk. Windows synthetic
credential and mocked HTTP checks cover the host/backend path; broader live
compatibility, provider behavior and frontend handling remain unverified. The user has
updated the frontend to prioritize recovery and is verifying it separately.
There is no automatic marker clearing or retry.
A budget-friendly automatic
default needs a maintained, reviewed provider-specific policy with freshness,
price and availability handling; no prices, free status or fallback are assumed.
The evidence-backed conservative default is no automatic selection: keep an
existing exact saved choice or ask the user to choose, with separate activation
approval. Sorting or suggesting discovered IDs can aid selection but cannot
establish cost, availability or suitability.

The startup disclosure now describes these settings capabilities rather than
claiming setup and removal are unavailable. Synthetic startup-window scenarios
cover settings-enabled and plain offline disclosures and retain both package
approvals; they do not establish rendered pixels or live provider behavior.

**Checkpoint cleanup:** Shared scour implementation now lives under
`src`; JSON-store checks compile the same source with experiment-only functionality.
The adopted view uses `Scryer.Desktop.View.SessionWindow`; synthetic probe hosts
remain and must be rebuilt. This is naming and source ownership cleanup, not a
new provider workflow or evidence of live operation.

**Bundled desktop checkpoint:** No-argument startup targets an
application-embedded precompiled package, without runtime compilation or source
fallback; the separate development and CLI flows remain. An explicit build script
accepts an already compiled package. Extraction is temporary and plaintext, not
access control. Synthetic injected-extractor checks cover missing, corrupt and
incomplete packages and lease cleanup; they do not test resource extraction.
Verify the actual published executable and its failure paths before
distribution; no real vault or live provider use was authorized.

**Next phase 3 priority:** review and test the opt-in in-window provider settings
and design remaining model configuration and recovery, retaining explicit selection and consent. Assess
packaged-build operation and dependency advisories separately before release.

**Development startup compile checkpoint:** `--dev-compile` explicitly resolves
the launch working directory's `Contents`, discloses the absolute source and
fails without fallback if unavailable; it retains saved selection and both
approvals. Synthetic offline checks use a fake backend and temporary directories,
not real vault compilation or provider calls. The user reports that compilation
works successfully in their trial; this does not establish provider behavior or
packaged-build compatibility. Bundled mode is implemented separately above;
the opt-in settings panel is now implemented; richer recovery remains future work.

**Saved-selection desktop bridge:** The desktop now reads the supported saved
ChatGPT provider and exact model for `--vault` startup, with CLI configuration
and explicit approval unchanged. It rejects unsupported or unreadable selections
without fallback and rechecks the snapshot through startup. Synthetic offline
checks do not prove real UI rendering, live compatibility or grounding. Next,
review the startup and configuration experience; do not assume packaged-build
behavior from this bridge.

**Approved product direction, partially implemented:** The finished
product should use a precompiled bundled package; development can explicitly
compile the launch working directory's `Contents` at startup. Bundled mode
selection, packaging and disclosure are implemented for review; improve recovery
and verify published builds separately. A compiled bundle is
not a secrecy or access-control guarantee. The opt-in host now provides a limited
in-game provider panel; general model management remains future direction.

**Synthetic startup review:** `experiments/StartupPreview` opens the actual
startup approval window with an independently constructed fixture backend,
in-memory placeholder package and scripted session, no live fallback. The user
reports that startup works as expected and that input and shutdown are acceptable
for this stage. This feedback does not establish coverage of each decline,
shutdown or platform path. The factory
lifecycle check and existing synthetic handoff window check pass; automated
native input, pixels and actual application shutdown remain unverified. No vault,
credentials or provider were accessed by the fixture. See its README for launch
and offline-restore instructions.

**Startup lifecycle checkpoint:** The desktop executable now connects the asynchronous
startup lifecycle to an Avalonia window with separate compile and package approvals.
It shows the exact selection, source, package and disclosures; closing waits for
in-flight startup instead of cancelling. The CLI remains unchanged. Synthetic
lifecycle checks exercise ordering, failure and ownership. Synthetic actual
startup-window checks now raise button events, close on the UI thread during
gated startup and test handoff and gated session cleanup with an injected window.
They do not test native input, pixels, the production session view or actual
application shutdown. Further automated native-input and actual-shutdown testing
remains follow-up work, rather than a blocker to the next adoption slice;
no vault or provider calls are authorized. SQLite attempts to remove its reserved partial file on failure;
cleanup failure and forced termination can still leave files.

**Frontend adoption direction:** The user chose the Avalonia experience as the
intended desktop frontend and wants both desktop and CLI supported. The temporary
[Windows adoption checklist](frontend-adoption.md) and longer-term
[cross-platform feature matrix](cross-platform.md) track implementation,
verification and outstanding platform gaps. Begin with a small product-host
foundation that preserves the existing presentation and shared session boundary;
do not infer release readiness or platform support from the experiments.
The first slice moves the view to `src/Scryer.Desktop.View` and the narrow
saved-ChatGPT host to `src/Scryer.Desktop`, retaining compatibility experiment
projects and the CLI. Offline launch and host checks pass; synthetic desktop
process checks pass but do not establish real input, visual fidelity or live
provider behavior. Consumers of the moved view assembly must rebuild.

**Real desktop host checkpoint:** `src/Scryer.Desktop` is an experimental
Windows saved-ChatGPT host for the existing view. It requires the exact saved
provider and model, a vault path and affirmative startup disclosures; saved
settings alone are not consent. It compiles only after the first approval and
requires a second approval for the resulting temporary package before starting
the session. It drains on close before releasing the package and provider client;
a stuck operation can delay close indefinitely. Offline synthetic checks cover
the host and startup boundaries, not live provider compatibility, grounding or
the real vault. No live calls or real vault access occurred during implementation.
Review the high-severity transitive desktop dependency advisory below before
distribution. The frontend remains an experimental application-owned foundation.

**Shared package workflow checkpoint:** CLI shell wiring now goes through
`PackageWorkflow.CreateShell`; provider selection, disclosure, logging and
package ownership remain in the CLI. A running-session host can use the same
wiring with a supplied composer and handoff sink. `DrainAsync` closes that
session to further actions and waits for the current shell operation before the
host disposes its resources. It does not cancel an operation or decide the UI
close policy. Synthetic offline checks exercise the wiring and drain; a real
the general desktop provider selection and settings UX are not implemented.
`HostedInquirySession` owns an explicitly
supplied package lease and trusted scripted fixture for offline host experiments;
its asynchronous disposal drains before releasing resources, including concurrent
shutdown. Its live creation entry point fails closed. The fixture is trusted code,
not a network sandbox. The separate real desktop host above implements a narrow
saved-ChatGPT authorization path; general provider settings and close/cancellation
UX remain open. No live provider evaluation was performed.
An independent `experiments/PackageSessionProbe` attaches the existing
experimental view to that host using a temporary synthetic package and scripted
composer. Its desktop-process check observes applied revision properties and
host checkpoints, not visual fidelity or player input. Its restore currently
reports high-severity GHSA-xrw6-gwf8-vvr9 for transitive `Tmds.DBus.Protocol`
0.21.2; assess and remediate before any distribution. This is not the product host.

**Synthetic session tooling checkpoint:** An independent headless line-oriented
driver now exercises actual typed session snapshots with a gated provisional
fixture and synthetic record selection. The optional probe host scenario mode
attaches that same fixture to the experimental view, not a product UI. Reports
acknowledge session state, not painted frames. An opt-in host-only experiment
waits for the probe's applied revision property and rasterizes its own client visual
without desktop pixels; it relies on the experimental view property agreement and is not an OS window
screenshot. A replacement view must preserve or redesign the session and
render-synchronization boundaries. OS-composited window capture and input
automation remain separate, unimplemented work.
The shared synthetic record now has 32 numbered test paragraphs for a
document-scrolling experiment; exact overflow is view-dependent.
The host can capture Phosphor and Amber at one checkpoint using the debug theme
picker. Equal revisions do not guarantee preserved view-local state; visual
palette fidelity still needs inspection.

**Documentation consolidation checkpoint:** The CLI and vault/compilation
guides separate user and author guidance. Provider operation, in-process display
integration and offline development tools have their own references. Workflow
details and implementation notes are maintained in the state machine and
invariants; the former manual is now a reference index. Review these boundaries
when documentation changes, retaining operational limits, disclosure warnings
and invariant-to-test traces. This is documentation-only, not a change to command
or provider behavior.

**Headless UI session API — first running-session slice implemented.** Before building an
Avalonia view, prove that two consumers can present one running inquiry without
parsing terminal output. Start with `scry` returning no matches and invoking
oracle automatically. Keep `Shell` responsible for dispatch and fallback;
`SessionContext` remains bounded provider/workflow memory, not display history.

1. CLI characterization checkpoint complete: synthetic no-match lookup and a
   controllable oracle check the on-screen order at handoff, the triggering
   current-turn history, one answer or rejection and recovery to the next
   prompt. `TwoCallChecks` and `Scryer.Tests` (525 checks) passed offline.
   No runtime changes. Keep these and existing trace checks during migration.
2. Typed handoff checkpoint complete: the shell now projects the effective inquiry
   when fallback is known, scry result, reason, oracle start, final outcome and
   ready. A CLI renderer handles the migrated text. The callback is synchronous
   and intended for a trusted session adapter, not view code; it is not a
   submission notification, a general CLI output feed or a subscription API.
   `TwoCallChecks`, `ProvisionalIntegrationChecks` and `Scryer.Tests` passed offline.
3. `RunningInquirySession` runs one typed inquiry action at a time off the caller
   thread. `Attach()` supplies an immutable snapshot and subsequent revisions.
   Session display memory is independent of provider history. See the manual
   for unsupported paths and slow-reader handling.
4. The offline gated acceptance check passed for an accepted and a rejected
   oracle answer, busy rejection, detach and mid-command attachment. Both
   readers converged and the CLI characterization remains green.
5. Ordinary typed, accepted scry answers now use the same final-result renderer
   and session projection, without a fallback trace. Automatic speculation and
   apocrypha now expose their start and final outcome, retaining shell policy
   and the originating turn. Synthetic gated checks cover both modes' success
   and handled provider failure. Trigger relationship-selection failure is a
   typed diagnostic, not a generated answer. `TwoCallChecks`,
   `ProvisionalIntegrationChecks`, `ApocryphaNeighborChecks` and
   `Scryer.Tests` passed offline. No live provider evaluation was performed.

**Avalonia display probe and session hardening:** The user requested a
small synthetic offline Avalonia view. `experiments/AvaloniaProbe` uses the
session API without a vault, credentials or provider and renders conversation,
state/trace and available choice buttons. The project builds using cached
Avalonia packages; the user has reviewed the initial window and clarified that
the left panel is a pseudo-terminal transcript, not a chat log. It is not a
product UI or a real application host. The view currently rebuilds
controls on each snapshot and requires restart on subscription overflow.
One architectural review found that an unexpected error before a response
could leave only an inquiry in the view: the session now publishes a safe
interrupted result while the task still faults. Offline checks also cover
slow-reader overflow and reattachment. Review actual visual behavior with
the user before choosing additional UI or API changes. The current exploratory
slice retains typed scour result blocks in transcript order after their active
selection expires; the probe displays these blocks inline. Review the revised
window with the user before settling the presentation or broader transcript model.

**Frontend contract boundary:** `src/Scryer.Contracts` now contains the
frontend session interface and display data, with no engine project reference.
The engine implements `IInquirySession`; `src/Scryer.Desktop.View`
references only the contract and Avalonia, while the existing probe executable
is the engine-aware synthetic composition host. A contract-only fake and an
engine conformance check pass offline; the separate view and synthetic host
build offline. The contract remains experimental and is not a permission or
security boundary. Moving public types to another assembly and replacing the
engine-internal trace event types with contract display records can break
precompiled consumers; rebuild them. No user-facing workflow change is intended.

**Record row correlation:** The session contract now associates each successful
keyless record response with its originating menu ID and one-based row, including
after reattachment; failed responses have no association. This enables a view to
reopen the retained body from the historical row without another read. The
frontend presentation is separate work; the CLI's output is unchanged.

**UI event migration checklist** (display contract, not a second workflow
engine). For each item: exercise the real shell branch offline, check the CLI
mirror separately from the session snapshot, and mark complete only for the
paths actually projected. Remaining groups are proposed slices, not new commands.

- [x] Literal inquiry submitted; busy refusal without a turn; ready after execution.
- [x] Factual answer completed; no-match/empty-selection handoff reason;
  automatic oracle started and final answer or recoverable error.
- [x] Factual response rejected by validation (no rejected draft in the view).
- [x] Factual lookup raised a handled `ScryException` (recoverable, without
  forwarding its raw message). Both error types passed synthetic CLI/session
  checks; next: automatic speculation before apocrypha.
- [x] Automatic speculation and apocrypha start and final outcome, including
  handled failures, on the triggering turn. A trigger relationship-selection
  failure is a separate diagnostic and does not imply a creative call.
  Current policy requires an insufficient scry for automatic speculation and
  a sufficient one for automatic apocrypha, so both cannot be triggered by
  the same standard scry. Provisional fragments remain separate.
- [x] Reached inquiry stages for the standard two-call scry: search, selection,
  composition and validation as typed, turn-tagged status, independent of
  opt-in diagnostic detail. Synthetic no-hit and accepted-answer checks cover
  early exit and ordering; other lookup adapters report only the stages they emit.
- [x] Provisional response lifecycle for the supported running-inquiry paths:
  factual scry and automatic oracle, speculation and apocrypha use one
  turn-and-response-scoped provisional line, replaced on acceptance, rejection
  or interruption. Gated synthetic checks cover attachment, history boundary,
  terminal and handled/unexpected failure; decoder checks remain separate.
  Explicit oracle, speculation and apocrypha now have gated streaming coverage
  too. Earlier snapshots can retain drafts.
- [ ] Explicit actions: oracle, speculation and apocrypha now accept typed literal
  optional questions and project start, outcome, provisional output and recovery.
  Separately typed creative start-labels are not implemented. Preview, help,
  invalid input and exit remain unimplemented interface actions.
- [x] Related-topic choices offered, selected, expired or invalidated. A
  shell-owned menu ID and numbered selection prevent stale views from selecting
  or dismissing a newer offer. Synthetic checks cover scry and explicit oracle
  menus, literal selection, replacement, invalid index and other-action expiry.
- [x] Record search and keyless selection: typed `Scour` projects only configured,
  terminal-safe metadata columns, row order, lock flags and omission indicators,
  with distinct invalid/unavailable results; it does not open a record or expose
  record IDs outside configured columns. Shell-owned menu IDs validate choices;
  safe opened payloads enter session display scrollback as requested by the user.
  Synthetic checks cover success, unsafe bodies, stale and invalid selection,
  empty search, failure and configured column restrictions.
- [ ] Explicit read by previously offered ID and key-bearing read remain
  unsupported in the session API. Design sensitive input and logging handling
  before exposing them; keyless selection is implemented.
- [ ] Provider/settings choices, confirmation required, consent/decline,
  connection change and recoverable failure; no credentials in display history.

Review this slice before expanding the contract to provisional fragments and
validation, expiring choices, consent prompts, or record reads. These need
explicit disclosure and lifecycle rules; an unmigrated command is not a
supported headless operation. Scrollback limits, cancellation UX, persistence
and building the actual Avalonia application are outside this milestone.

**Workflow reference:** The implemented inquiry flow and stage/policy inventory
are collected in [state-machine.md](state-machine.md), with potential variables
identified as experiments rather than approved changes. The manual retains
operational detail; review the boundaries and prospective experiments with the
user before changing behavior.

**Conversation projection checkpoint:** Scry synthesis, speculation and apocrypha
now present retained exchanges as ordered provider messages with response-mode
labels and command-turn grouping in one assistant message per completed command.
Automatic creative calls receive current-command sections as response-so-far
in the current task, rather than a fabricated repeated inquiry; evidence remains separate.
The first completed section no longer repeats its already budgeted effective
inquiry in both provider messages; a focused offline check covers distinct
queries and unchanged field budgeting.
Selector projection remains unchanged. Oracle now receives the same bounded
conversation projection, with graph evidence separate. Review
mixed-mode behavior and compatibility with consent; offline mocks do not establish
grounding, disclosure safety or live compatibility. `TwoCallChecks` and `ApocryphaNeighborChecks` passed at the previous checkpoint; the full
`Scryer.Tests` and all other test projects now pass offline. Prompt-file selection
is checked with synthetic markers rather than requiring editable prompt wording;
the fixed application-owned factual instruction is checked separately.
Review hardening now checks saved-ChatGPT oracle history before credential or
catalog access and makes unsupported legacy adapters reject nonempty history.
Offline regression checks cover these boundaries; no live provider was contacted.

**Unified graph Mermaid export experiment:** An offline `--export-mermaid`
command now emits the stored mixed graph or compiles a vault directly in memory
for export, without an intermediate package. Synthetic CLI checks cover warnings,
failure and cleanup as well as direction, isolated nodes, escaping and missing
extensions. Review usefulness,
large-graph rendering and disclosure before treating the format as settled.
It does not reconstruct material omitted during compilation or call providers.

**Provider settings experiment:** Bare `connect` opens a one-action menu for
offline/provider selection, model selection and confirmed credential
removal. OpenRouter model choices are session-only and non-free names require
explicit paid-use confirmation; switching, persistence and failure recovery now
have focused offline checks, including simulated ChatGPT model and revocation
failure recovery. Review usability, actual platform flows and live behavior
separately with consent. OpenRouter per-model low-reasoning requests now persist,
initially provider default; a corrupt settings file blocks requests. Mocked checks
establish request construction, not provider compliance. ChatGPT per-model settings now persist: answer
provisional display defaults on, and an explicit low-reasoning request defaults
off because the catalog does not establish support. Mocked checks do not prove
compatibility. A per-model ChatGPT factual-scry, oracle and creative streaming
experiment displays terminal-sanitized entry fragments inline before validation,
without repeating accepted output; validation traces and errors follow, with
logging warnings. The user approved the inline presentation after interactive
review; terminal behavior and disclosure implications still warrant review.
Pre-checkpoint review hardened ChatGPT settings parsing and storage error
reporting and reduced decoder copying after the entry ends. The provider
selection and model settings stores are still process-local snapshots: concurrent
instances can overwrite one another's updates; synchronization is deferred.
OpenRouter streaming remains unimplemented. Prioritize extending streaming to
OpenRouter next. Defer low-by-default capability policy and model-choice
work explicitly: neither provider currently has verified capability data, so
both use provider-default reasoning unless explicitly configured; OpenRouter paid
model choices remain session-only to preserve consent. The unified settings-menu
design follows, with OpenRouter model discovery deferred.
Evaluate live only with
consent; offline checks do not prove provider compatibility or confidentiality.

**Scour usability:** A numbered metadata table and next-input keyless read
selection are implemented for review with synthetic offline checks. Review
terminal layout and the provisional type/sender columns as metadata standards
develop; no vault changes or live provider evaluation are implied.
The code-owned `ScourDisplayPolicy` centralizes ordered existing columns and the
row limit; it is not a user-facing configuration or a new metadata schema.

**Hidden compilation filter:** Newly compiled packages omit Markdown marked
`hidden: true` from catalogs and graphs; malformed markers are quarantined.
Synthetic offline checks cover representative references and package search.
Review existing or bundled packages separately and rebuild them as needed; this
is not a secrecy guarantee or a substitute for a general disclosure policy.

**Session and source policy refactor.** The architectural checkpoint preserved
then-current command behavior, independent session windows, record storage,
provider projections and options. The first exploratory slice changes the recent
context to the last ten nonempty player-entered commands and has been accepted.
The augury slice offering new and recent scry evidence has been accepted.
The recent-read, provider-grouping, apocrypha and public option-retirement
slices have been accepted. The user wants knowledge and records authored side
by side in the vault, with one semantic graph and sidecars connecting both;
the separate JSON record-store experiment is to be superseded, not retained as
the intended authoring workflow. Puzzle-gated record authoring is deferred. An isolated
synthetic Markdown catalog and mixed-edge experiment has been accepted; it does
not modify interactive behavior or canon. The current exploratory slice classifies
records before indexing, warns and skips malformed or ambiguous frontmatter, and
adds eligible plaintext Markdown records to a separate compiled-package catalog
used by `scour` and `read`. The user has accepted and committed this slice. It
does not implement Markdown encryption or reclassify existing/bundled packages.
The typed mixed-graph compilation and package extension,
graph-only oracle projection and interactive preview have been accepted. Oracle can
expose unopened record types and relationships and opened record metadata; other
existing graph consumers remain knowledge-only. The JSON runtime store and
`--records` are retired; the runtime uses the package catalog. The user defers other design work. Identity,
validation, disclosure and puzzle gating still need eventual design and review; vault
changes require user authorization and author coordination. Offline checks do
not establish model quality or confidentiality.

**Security follow-up:** `Microsoft.Bcl.Cryptography` is directly pinned to
10.0.16 for CVE-2026-128145; the application package audit reports no vulnerable
packages with the current sources. The local .NET 10 runtime observed during
review was 10.0.11, within the advisory's affected range. An upgrade to SDK
10.0.405 was started but was not confirmed; it may require a Windows UAC
approval. When the user is back at the computer, complete the upgrade and verify
the installed SDK and runtime (10.0.16 or later), then update the `global.json`
SDK pin and rerun checks. Verify patched runtime packs in rebuilt self-contained
feedback executables before distribution. Offline tests do not establish
exploitability or patch deployed builds.

**Discovery direction.** The user has rejected hard knowledge gates in favor of
authored familiarity affecting how easily individual articles appear in search.
Conservatively seeded names, keywords and phrases shared between related articles
and a less-familiar article should offer concrete search handles. Authors should
be able to track seeds and intended discovery pathways near semantic relationship
definitions. This supersedes the earlier secret-label and top-result eligibility
proposal. These are product direction, not implemented behavior or an approved
schema; relative priority against the security follow-up remains open.

- Review the experimental `discoverability` frontmatter ranking adjustment:
  values 1–5 apply provisional score multipliers with neutral default 3.
  Synthetic checks cover ranking and invalid values, not quality or performance.
  Compare more synthetic queries, including distinctive handles and crowded
  bounded results, before choosing strength or considering provider evaluation.
  An offline `--compare-discoverability` command now compares four profiles
  and target section ranks, including beyond the 50-hit cutoff. Its synthetic
  cutoff test demonstrates movement, not relevance. Gather user-selected
  queries and expected outcomes before tuning; no ranking can guarantee
  discovery for every query.
- Explore author-only pathway annotations alongside the existing relationship
  sidecars, without conflating a semantic edge with a discovery path. Decide how
  to represent seed locations, target articles, multiple phrases and missing or
  stale seeds; define validation and disclosure boundaries. Existing sidecars
  reject unknown keys, and oracle can expose graph metadata, so annotations
  cannot simply be added to the current format without a deliberate design.
- Review search-dependent scry modes, menus and oracle separately: no hard gate
  does not mean every item appears in bounded results or that graph exploration
  follows an intended pathway. Existing behavior does not enforce secrecy.
  Any vault metadata or article changes require separate author coordination and
  user authorization.
- **Truth:** the earlier separate authored truth-score idea remains undecided;
  familiarity is not a truth assessment. Any synthesis use, disclosure and
  evaluation require separate design.
The portability premise also needs validation: an experiment now derives generic
semantic associations from resolved wiki links with unique authored endpoint IDs,
while preserving the separate authored-link graph and sidecar provenance. Ordinary
scry does not walk either graph, but oracle, menus and apocrypha can use these
associations. Review synthetic results, identity exclusions, disclosure and
graph-size limits before promising arbitrary-vault compatibility. Link parsing is
not a complete Obsidian implementation.

Review the static greeting as separately labeled interface context for selector,
factual synthesis and oracle. Search still uses the literal inquiry; evaluate
first-turn references and grounding separately with consent.

The default scry selector instructions now live in `src/Scryer/prompts/scry-selection.md`,
with wording preserved; evaluate selection quality separately as below.

The accepted graph-only `preview-oracle` and matching explicit and
automatic oracle projections have synthetic checks exercising mixed graph projection
and mocked requests, not secrecy or quality. Evaluate usefulness, disclosure,
opaque handles, opened metadata and graph bounds separately. No live provider or
vault review is implied.

Review the explicit `oracle [query]` experiment alongside `preview-oracle` and the
synthetic packet fixture. The explicit command sends bounded graph metadata to the
selected provider, also automatically on no candidates or empty selection. Offline mocked checks do not
establish provider compatibility, semantic quality or disclosure safety. Evaluate
live only with consent. First-turn fallback
now targets the explicit authored ID `galaxy.orr`; verify with consent in a
future interactive review.

Review the experimental terminal presentation in an interactive transcript:
boot framing, bracketed labels, bullet traces, response spacing and Unicode
legibility. These are presentation changes, not new workflow stages.

Review the experimental related-topic menu in an interactive transcript, including
ranking, duplicate titles and disclosure after scry and explicit or automatic oracle;
oracle uses a local search of its effective query and report anchors. Offline
tests do not establish relevance or disclosure safety.

Application version `0.5.0` is declared in the project; `--version` reports the
informational version. Decide prerelease labels and release/tag policy before
distribution; clean-tree verification, tag agreement and published-build version
checks are not implemented. A source revision does not identify the bundled vault.

Review the color trace's sufficiency and filtered apocrypha evidence count in
an interactive transcript; neither value establishes narrative quality. The
apocrypha roll threshold is now more than four items; review its frequency.

Review the revised early-stop experiment: no search candidates or an empty selector
result immediately invokes oracle without entering color or rolling. After unlock,
each invocation raises speculation chance by five percentage points, capped at 100%;
apocrypha chance is unchanged.
It sends graph metadata and recent conversation and can incur provider costs. Evaluate output,
disclosure and cost separately with consent.

Questionless speculation and apocrypha now reuse the latest recorded exchange's
query, including during automatic color; review this behavior in an interactive
session. Explicit `--new-search` is now rejected in the retirement experiment.

**Diegetic UI and shared context, in priority order.** The user wants the
existing interface and provider-facing experience to share a diegetic framing.
The first wrapper is implemented for review; the shared provider context is
being reviewed:

1. Review the diegetic boot, command and workflow-stage presentation in an
   interactive transcript. It wraps existing workflows; dowsing and augury
   are proposed interface labels, not established canon.
2. Review the shared session context experiment: the selector receives recent
   queries and scry responses plus recent evidence as separate candidates; scry
   synthesis receives only selected evidence and recent exchanges. Speculation
   receives recent selected evidence and read records, while apocrypha is gated
   on the latest qualifying scry and expands one-hop knowledge only for the
   invocation. Scry and apocrypha have context budgets; speculation evidence
   still has no aggregate cap. Evaluate mixed-mode contamination,
   disclosure, relevance and cost separately from offline prompt-assembly tests.
   Further boot/intro framing is a product idea. Live provider evaluation
   requires explicit consent.

   A behavior-preserving internal context owner now labels investigation prompts,
    told responses and selected evidence separately; the selector retains its
    task-specific projection, while composition now uses ordered messages. Offline
   checks do not replace the mixed-session review.

The evaluation work below remains important but follows these priorities.

**Evaluate two-stage scry.** Default scry now selects and composes separately,
with aliases, bounded introductions and subject-aware candidates from existing
lexical hits; scry no longer walks edges. Offline checks do not establish retrieval
quality, grounding or provider compatibility. Compare query-relevant selection
  windows with the current leading excerpts. An initial offline
  [window probe](search-experiments/query-window-probe.md) found more exact query
  terms but also displaced causal context; it did not evaluate model selection.
  A subsequent [prefix-plus-window probe](search-experiments/combined-window-probe.md)
  retained some opening context and later qualifications but also lost
  antecedents and causal details. The [chunk-first probe](search-experiments/chunk-window-probe.md)
  split sections before matching but also omitted connecting context; it did not
  test model selection. A subsequent [search-snippet probe](search-experiments/search-snippets-probe.md)
  compared one or two contiguous groups; it did not establish whether people or
  models can select better from them. The offline `--preview-snippets` command
  now previews up to three approximately 100-character snippets without
  introductions, a provider call or a change to default scry. Snippet chunking
  runs at preview or selection time; section search indexing remains unchanged.
  The explicit `scry --snippets` option now applies the same presentation during
  interactive selection, while ordinary scry remains the comparison baseline.
  Measure performance separately; a speedup is not yet established. Review
  selection before deciding whether to promote it.
  Compare selection and preservation of qualifications on independently reviewed
  questions. Replacement of introductory context
  remains deferred. Conduct live evaluation only with
explicit consent. Graph-slot policies, graph presentation, local rerankers and
BM25 retuning remain separate experiments.

**Explore editorial investigation.** The user endorsed a working conceptual
flow: Ready → Scry (Search → Research → Compose → Present) → Ready. Search
finds starting evidence; bounded research may request more; composition
editorializes to suit the inquiry, with contextual speculation and creative
color whose status remains clear. This replaces shallow/deep, conflicting with
the draft profiles in
[functional specification §3–4](design_spec/02-functional.md#3-inquiry-lifecycle-proposed-state-machine);
the current implementation no longer selects those profiles. The conceptual
states are not a claim of implemented transitions.

- Preserve deterministic explicit commands, validated model proposals, user
  control, failure recovery, the evidence boundary and explicit provider choice.
- Evaluate search and response behavior separately: use representative inquiries
  and observable traces, and distinguish no result, weak results and provider
  failure. Do not treat mock checks as proof of relevance or grounding.
- After four validated scrys (sufficient or insufficient), subsequent scrys enter a
  color step. Insufficient scrys may trigger ordinary speculation through a rising
  random chance; successful color or explicit speculation resets it. No-match and
  empty selection instead immediately invoke oracle without rolling; after unlock
  they increase speculation chance by five percentage points, capped at 100%. The model's
  judgment is shown in opt-in diagnostics, not verified grounding. Evaluate this
  transition and speculation quality separately with consent.
- `apocrypha` is an explicit sibling of speculation using the user-provided
  prompt, recent session history and relationship-filtered scry evidence.
  In unlocked color it may also run automatically when the current scry is
  validated and has
  evidence and the filtered context has more than four distinct items; evaluate
  the frequency separately. Evaluate its generated anecdotes and
  provenance separately with consent; no canonical promotion is implemented.
- **Prioritize starting search.** Standard scry now uses provider selection from
  up to 20 candidates before synthesis. Earlier paired cases of a different
  selector were promising, but relevance and broad provider compatibility of the
  new workflow are not yet established.
  Compare hand-selected search phrases offline too. Include multiple subjects,
  aspect-sensitive questions and missing or ambiguous subjects. The retired
  shallow/deep prompts were consolidated for the new workflow; hold further
  editorial prompt tuning and judgments of model research quality until starting
  search is more consistent. Live selector evaluation requires user consent.
- The offline scripted edge-walk trace remains a development experiment, not
  the default scry workflow or evidence of model behavior.
- Review full-article evidence size, author-facing content and disclosure risks
  before broader use; no publication or eligibility policy is implemented.

## Next

- **Task-focused local model capability evaluation:** The user wants a focused
  follow-up to the local inference experiments, targeting GPU execution and
  models suited to one or two Scryer tasks rather than assuming one model must
  do everything. This is a research direction, not an implemented multi-model
  architecture or a decision to change the default provider.
  - First inventory the actual model-facing tasks and their contracts: at least
    candidate selection, evidence-grounded factual synthesis, graph-only oracle,
    speculation and apocrypha. Include output validation, uncertainty, knowledge
    versus primary-record attribution, conversation context and failure recovery
    where relevant. Explicit command dispatch and search ranking remain
    application-owned and should be evaluated separately.
  - Build reusable, independently reviewable synthetic cases for each task,
    using realistic Scryer projections, prompts, context sizes and validation
    rather than generic intelligence benchmarks. Include irrelevant and
    ambiguous evidence, missing information, conflicts, qualifications and
    source-copying; distinguish isolated task tests from end-to-end workflow
    checks. Measure retrieval separately from model selection and composition.
    Define expected outcomes and manual review criteria before comparing models;
    valid JSON, model-reported sufficiency and accepted output do not prove
    relevance, grounding, completeness or narrative quality.
  - Compare specialist candidates on their intended task with correct
    model-specific templates, reasoning controls and structured-output handling.
    Record model and quantization revisions, runtime/backend, settings, context,
    output limits and fixture version; distinguish model differences from prompt
    or sampling differences. Measure load, prompt processing, generation,
    stage and end-to-end latency, memory and failure rates where observable.
    Verify actual GPU device and offload, and separately report any CPU work or
    fallback. Establish a CPU comparison only where useful and properly matched.
  - Preserve the application-owned evidence boundaries, deterministic commands,
    user choice and failure recovery. Assess how task-specific model assignment,
    switching costs, context limits and resource ownership might work only after
    the isolated results justify it. Use synthetic fixtures by default; vault
    evaluation and external provider use require separate consent.

  **Prior observations, not guarantees:** `local-inference` commit `bbc3138`
  contains the CPU LLamaSharp prototype and synthetic LFM3 and MiniCPM tests;
  malformed or incomplete output, selection misses, copying and long waits were
  observed. `gpu-inference` commit `e0c5a74` contains the separate Vulkan
  experiments: backend logs reported full offload on a GTX 1650 for LFM3,
  MiniCPM5 and Qwen3.5-4B, but timings were small, unmatched or single-run
  observations and GPU reporting was not independent attestation. Qwen
  mechanically passed a synthetic end-to-end lookup while omitting a requested
  date; an open-ended article case produced a useful brief definition but copied
  two sentences and omitted qualifications. A separate-system-message attempt
  crashed in native code. The portable subprocess is not a .NET provider; the
  matching LLamaSharp CUDA packages could not be restored during the experiment.
  Refer to those commits' experiment READMEs for exact fixtures, settings and
  limitations; none of that experimental code is implemented on `main`.

- **Provider follow-up:** ChatGPT login and explicitly selected composition work
  in initial user-reported Windows sessions. Live refresh, reauthorization and
  sign-out remain unverified; multiple accounts, consent-declined handling and
  non-Windows credential storage are not implemented. Preserve registration
  recovery and never log secrets. OpenRouter supports the environment key and
  explicit model selection with paid consent; verify pricing and live behavior
  only with user consent.
- **Local intent decisions:** keep the experimental Ollama adapter opt-in.
  Initial user testing found `tev1:0.8b` fast and reasonably competent; evaluate
  routing accuracy, ambiguity, argument preservation and cold/warm latency on
  labeled inputs before considering a default change.
- Use the evidence boundary to improve task-specific context assembly and
  evaluate grounding and narrow scope without exposing retrieval internals.
  Design internal evidence references and eligibility policies when those
  workflows need them; do not treat model-generated IDs as source provenance.
  Shared contract assembly across both providers and all composition modes is
  mock-tested; evaluate actual compliance and speculation grounding separately
  with consent, without assuming prompt instructions enforce either.
- Expand the starting-search evaluation set with weak matches, aliases,
  multiple subjects, ambiguity and no result. Assess SQLite ranking independently
  from generated-answer quality. Existing, non-held-out question sets are indexed
  in [search experiment queries](search-experiments/queries.md).
- Continue the incremental v2 architectural cleanup where concrete tests and
  responsibilities justify it. Avoid a generic workflow or agent framework.

## Later

- **Puzzle-gated records:** Explore a mocked encryption-like interface that gates
  selected records behind puzzles. This is a game mechanic, not actual encryption
  or a confidentiality guarantee. Define authoring, matching, failure and recovery,
  and what `scour`, oracle and later context may expose before and after opening.
  Current Markdown records are plaintext and unlocked; vault changes require
  separate authorization and author coordination.
- **Save and load:** Bundle context history, settings, accessed records, research
  history and other relevant state changes into a save file that can be loaded or
  cleared. Define the scope of settings versus existing global provider settings,
  state boundaries, compatibility, recovery and sensitive data handling before
  implementation; credentials need not be included. No save-file workflow exists.
- **Terminal-like game UI:** Defer a full UI rewrite. Prefer an application outside
  the user's system terminal, with control over fonts, palettes and dimensions.
  The current shell may remain a successful prototype: a new interface can reuse
  underlying commands and workflows without turning the shell into an emulator.
  Explore clickable elements such as hyperlinks, images and graphs, including an
  oracle/research graph. An image-generation command is a possible future
  experiment, not an approved feature. The untracked synthetic
  `experiments/TuiPrototype` is a presentation probe, not the product UI.
- **Session research inventory:** Re-implement a local map or inventory of where
  the user has been in the current session, rather than extracting the discovery
  branch implementation. Consider showing semantic relationships as well as
  titles. Define which attempted, validated, failed or creative interactions and
  supplied evidence count as visits, and distinguish source evidence from
  generated responses. Decide presentation, graph bounds, identity ambiguity,
  session lifetime and failure behavior; relationship labels and titles can
  disclose setting information and are not proof of narrative facts. Use
  synthetic fixtures and preserve existing evidence and provider boundaries.
  This is a quality-of-life idea, not an approved design or current priority.
- **Additional provider controls:** Beyond the current priority above, consider
  further provider-specific options only with explicit validation, recovery and
  capability handling. Mocked tests do not establish compatibility, quality or
  latency; live and paid evaluation requires user consent.
- **Chunk-level indexing:** separately explore indexing precomputed chunks rather
  than whole sections. Compare retrieval quality, duplicate-result crowding,
  package size, compilation time and query latency; it changes ranking and is
  not part of the current section-indexed preview.
- **Retrieval arguments:** compare deterministic and model-assisted search-term
  selection while preserving the original inquiry for composition. Evaluate
  subject-only versus aspect-aware searches before wiring either in.
- **Inquiry and navigation:** subject/aspect resolution, false premises,
  ambiguity and back navigation. Allow for bounded
  model-requested operations such as following authored links; runtime
  validation and state remain application-owned.
- **Knowledge and policy:** stable identities, heading context, link resolution,
  diagnostics policy and contextual glossary handling. Compile Markdown and
  frontmatter by default; author-facing material is currently an authorship
  concern. Explore explicit access and epistemic metadata later. If restrictions
  are introduced, filter content and metadata before model access.
- **Distribution:** verify an executable containing the package and resources
  on selected platforms. Local packaging does not guarantee secrecy.
- **Models and runtime:** extend provider/model configuration as needed; add
  cancellation, bounded operation requests and useful errors. Keep paid calls
  opt-in; verify current pricing, limits and spending caps before enabling them.
- **Verification:** expand deterministic access/history fixtures, long-session
  and packaged-build tests; separately run reproducible live evaluations for
  grounding, scope, disclosure and model quality.
- **Test organization:** split the checks in `tests/Scryer.Tests/Program.cs`
  by primary responsibility: commands/session, inquiry workflow, knowledge
  compilation/search, providers/authentication, and hosting/CLI. Keep shared
  fixtures and test doubles separate where useful, retain one test project and
  full-suite command, and preserve named checks and their invariant traces.
  Tests crossing boundaries need not map one-to-one to invariant sections. Make
  the split worthwhile when navigating or modifying the monolithic file
  materially slows work, or when changes in one responsibility repeatedly
  require disentangling unrelated setup. Add selectable suites only if focused
  runs are needed; folders alone do not provide isolation or coverage.
- **Deferred concepts:** source precedence and conflicting claims, mundane
  definitions, rumors, illustrations and a reusable
  runtime. Decide each from demonstrated product needs.
