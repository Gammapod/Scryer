---
purpose: "Maintained architectural and behavioral invariants with their test traces."
primary_audience: [scryer-dev]
when_to_read: "Before changing behavior, architecture, tests, or trust boundaries."
when_to_update: "When an invariant, implementation, test, or verification status changes."
---

# Invariants and test trace

This is the maintained trace for current behavior and explicitly identified
gaps. The [archived draft specifications](archive/design_spec/01-product-architecture.md)
describe broader product intent; an unchecked requirement there is not proven
by a prototype check. Resolve conflicts explicitly rather than silently changing
either document.

Run `dotnet run --project tests/Scryer.Tests` and
`dotnet run --project tests/TwoCallChecks` from the workspace root. Unless
otherwise stated, test names below refer to named checks in
[`tests/Scryer.Tests/Program.cs`](../tests/Scryer.Tests/Program.cs). These use
fixtures, scripted adapters, mocked HTTP or offline child processes—not live
model evaluation. A check is evidence only for the behavior it actually tests.

## Map

- [Commands and session](#commands-and-session): provider coordination,
  desktop sessions, settings, lifecycle and display boundaries.
- [Inquiry workflow and evidence](#inquiry-workflow-and-evidence): editorial
  and legacy inquiry behavior, projections and validation.
- [Knowledge compilation and search](#knowledge-compilation-and-search):
  package, metadata, graphs, records and retrieval.
- [Models and provider boundaries](#models-and-provider-boundaries): provider
  requests, model selection and output handling.
- [Hosting and operational tools](#hosting-and-operational-tools): host,
  diagnostics and operational behavior.
- [Release and future policy gaps](#release-and-future-policy-gaps): work not
  established by current checks.

For the editorial workflow overview see [editorial workflow](editorial-workflow.md);
this trace remains authoritative for named invariants and verification scope.

## Commands and session

### DESKTOP-BUILD-INPUT — Explicit bundled build source

The Windows desktop build helper accepts exactly one existing package or vault
directory. The vault option compiles a fresh temporary plaintext package before
publishing, forwards compiler diagnostics, stops on failure and attempts cleanup
on success or failure. An existing output is rejected before compilation. The
package route retains its existing behavior. Abrupt termination or cleanup failure
can leave temporary material; a failed publish can leave partial output.

**Tests:** `pwsh -NoProfile -NonInteractive -File tests/build-desktop-bundled.tests.ps1`
checks `existing package route`, `existing positional package route`, `vault compilation and cleanup`, `compile
failure stops publish and cleans up`, `compiler build failure stops compilation`,
`publish failure cleans temporary package`, `vault must be directory`, `both
inputs rejected`, `neither input rejected`, and existing-output rejection for both
routes. These mock dotnet and use synthetic files; they do not establish compiler
or published executable behavior. A separate Windows synthetic fixture build
compiled and published successfully, but did not launch the resulting application.

### APPLICATION-VERSION — Host-provided application identity

The optional `IApplicationVersionSession.ApplicationVersion` exposes the full
informational version of the Scryer application assembly (including any build
metadata), falling back to its assembly version and then null. It is not the
view assembly version. The settings coordinator forwards the wrapped session's
value, or null if it lacks the capability. Existing session clients need not
implement the optional interface. The static opening continues to show its
shorter version without `+` metadata; CLI `--version` is unchanged.

**Tests:** `tests/DesktopHostChecks` checks `offline session exposes application
informational version` and, on Windows, `settings session forwards application
informational version`, using synthetic offline packages. These do not test
frontend rendering or packaged distribution metadata.

### DISCOVERY-PRICING — Indicative OpenRouter catalog rates

Successful OpenRouter discovery adds a UTC `RetrievedAt` and per-model `Pricing`.
The host parses nonnegative catalog prompt and completion prices as USD per token
and exposes nullable decimals in USD per million tokens. Missing, dynamic,
invalid, duplicate, underflowed-to-zero and overflowing rates are unknown.
`Variable` means at least one numeric catalog pricing field is positive, including
other charge types; it does not mean the total or actual rate is known. Otherwise
classification is `Unknown`. The contract reserves `Free`, but this host never
asserts it: zero token prices do not rule out other costs or endpoint/account
overrides. `InformationIncomplete` is always true. Prices are not quotes or
billing guarantees, and may change; catalog paging is still incomplete. Other
providers may supply no pricing or retrieval time. Discovery authorization and
exact-model activation remain separate and unchanged.

**Tests:** `tests/ModelDiscoveryChecks` checks `DISCOVERY missing pricing remains
unknown` and `DISCOVERY pricing conservative rates and other costs`, using
synthetic mocked HTTP; existing checks cover consent and cancellation. These do
not verify provider schema, billing, real overrides or frontend presentation.

### EDITORIAL-OPENING — Provider-independent turn zero

At session startup the CLI and Desktop create one static editorial packet with
query `initialize scryer.` and a Scry response containing startup information.
The packet selects all package knowledge articles with an explicit top-level
`starting_research: true` and cites those identities; Oracle suggestions are
empty and stages are marked skipped, not model successes. Static provenance is
retained in the session contract; Desktop displays the normal Scry label rather
than a separate opening label. No provider call or transfer approval is needed to
initialize it. The first user inquiry is turn 1. The opening survives Desktop
reattachment and subsequent transcript entries, including offline startup.

Opening text is bounded separately at 32,768 UTF-16 characters and excluded
from model-facing chat history. Its marked articles contribute article-level
direct research within the recent-packet window, not selected sections or
automatically transmitted bodies. A package without matching articles produces
an empty selection; invalid source identities fail closed. The CLI retains
startup warnings on stderr as well as in the opening, so combined streams can
show warnings twice. Live sign-in prompts and flow output remain outside the
opening and can precede its buffered banner. Desktop reports compiled counts
when supplied by its startup package; unknown details are not invented.

**Tests:** `tests/EditorialRunnerChecks` checks `static opening uses package
identities once without provider`, `static opening is excluded from guarded
history`, `CLI static opening is provider independent and preserves first turn
consent`, and `CLI opening rejects startup output beyond static opening limit`.
`tests/EditorialPackageChecks` checks `PACKAGE starting research explicit
article boolean`. `tests/EditorialDesktopChecks` checks `initial attach receives
static opening without generation` and `static transcript survives later editorial
turn`; `tests/DesktopHostChecks` checks `offline initial attach includes static
opening and starting citation`, `offline static opening retained after action`,
`offline package origin and counts reach opening`, and `coordinated startup
forwards compilation counts`. `tests/BundledPreparationChecks` checks
`OfflineCompiledOpeningUsesLeaseCounts`. `tests/FrontendBoundaryChecks` checks
`CONTRACT static opening uses ordinary response presentation` and current-response
deduplication. `tests/EditorialCliRoutingChecks` includes subprocess checks
when `SCRYER_CLI_OFFLINE_HOST` points to the test-only offline host; those cover
the ordered full intro, session logging, warnings and startup failure. These
checks use synthetic sources, hosts and providers. They do not establish native
rendering, live sign-in, live provider compatibility, grounding or secrecy.

### EDITORIAL-METRICS — Session-local recent-turn report

Editorial runners collect per-turn metrics by default, independently of both
stderr experiments; `SCRYER_EDITORIAL_METRICS` is no longer required or read.
`IEditorialMetricsSession.EditorialMetrics` on the
desktop session and its settings coordinator returns a detached snapshot; callers
can read it after attaching or later, but it does not publish change notifications.
Each ended runner turn's immutable packet owns its optional finalized metrics;
the rolling report is derived from packet history. Static opening, pre-packet
rejection and in-progress packets have no finalized metrics. Packet history has
no retention cap, so metrics remain in memory beyond the report window,
until the runner/session is released. The report retains at most ten ended runner turns, including failed and cancelled
turns and unexpectedly interrupted turns; pre-packet rejection and in-progress turns
are excluded. `RecentTurns` exposes that window with `Completion` and nullable
final `Outcome`. An exception escaping after packet creation marks the entry
`Interrupted`, even if the packet had just been updated; no exception details are
stored. `RecentCompletedTurns` contains only finalized entries in that same
window. The report has
per-stage status and monotonic start/end and first safe provisional-fragment
times, and entered generation calls with outcomes, duration, selected adapter/model
and nullable allowlisted usage. A skipped stage has no call. Call success does
not imply response validation. Model identity has the same filtering and privacy
caveats as EDITORIAL-USAGE. No extra provider request is made.

The original turn duration and first provisional ranges cover finalized entries
in the window, with at most one earliest fragment per turn. `StageSummaries`
and `CallSummary` cover observed stages and calls across all entries in the
window, including interrupted turns: they report status counts, per-stage and
per-call duration sample count/median/minimum/maximum, and per-stage first
provisional timing from turn entry. Stage duration requires both start and end;
a skipped-before-entry or interrupted stage without both contributes no duration.
Each stage summary includes call counts, outcomes and duration as well as
per-field input, output, cached and reasoning token and reported-cost totals;
the overall call summary has the same measures. Every total has a sample count,
and excludes unknown values rather than treating them as zero. A total is null
when there are no known samples or decimal addition overflows. Reported cost is
provider-reported, may be incomplete, and is not a verified billing figure.
Stages with no observation are omitted. These do not measure
rendering or isolate network latency. No question, response, source, exception,
credential or path is intentionally retained; timing, usage and selected model
still reveal activity and configuration, and this is not a privacy guarantee.
The report lives only as long as the session/runner unless explicitly exported as
described under EDITORIAL-EXPORT. Collection and snapshot failures are nonfatal; a failed snapshot
returns disabled. The experimental desktop Turn metrics button in Debug opens a
panel that pulls this contract on opening and refresh, and after awaited editorial
submissions and offer selections. Its stage table compares the latest ended turn
against host-computed prior baseline medians with sample counts for stage/call
duration, input/output tokens and call-start-to-first-safe-provisional timing;
selected provider/model is shown where available. An experimental stage-duration
line graph uses the same bounded ten-ended-turn snapshot, with one series per
stage and toggles that rescale the shared y axis. Skipped or unavailable values
are gaps; measured observations from failed and interrupted turns remain visible.
Points have hover tooltips and point buttons; a selectable text list is also
available. Selection shows the chosen turn and stage's observed status and
duration and each call's outcome, provider, model, input, output, reasoning and
cached tokens, and first safe provisional interval. Unknown values remain null,
not zero. Details show host-provided recent baseline medians with sample counts:
the preceding ended turns exclude the latest, so the baseline can include a
historical selected turn. Stage duration samples may include skipped or failed
stages with observed durations. Selection can expire as the bounded snapshot
rolls forward. An expandable secondary total
duration bar chart presents recent ended turns with durations and outcome text;
bars start at zero and scale to the longest shown.
Expandable recent-turn details include failed and interrupted turns. There is no
new provider call. No automatic
notification is supplied for changes from another attachment. It is not telemetry.

The optional `Comparison` provides the latest ended turn and a baseline of
the preceding zero to nine ended turns, excluding the latest. Interrupted and
failed entries remain visible. Baseline stages and calls include outcome counts
and sample-counted medians for durations and input/output tokens; absent
observations have null ranges/medians, not zero. The latest turn retains its
per-call selected identity subject to the existing identity filter.
Each call additionally has a nullable first-safe-provisional interval measured
from call entry, only when exactly one call was observed in that stage and the
stage's first fragment falls within that call. Ambiguous or absent fragments are
unknown. Baseline call summaries include sample-counted medians of those intervals.
This is not the existing turn-entry fragment time, screen time, or provider TTFT.
Disabled snapshots have null `Comparison`; enabled empty snapshots have a null
latest and an empty baseline.

**Tests:** `tests/EditorialRunnerChecks` checks `METRICS rolling snapshot and
privacy` (including twelve turns with the environment variable unset), `METRICS failure and cancellation`, `METRICS optional usage
is per call`, and `METRICS selected identity without stderr`;
`tests/EditorialDesktopChecks` checks `late attachment
reads session-local metrics`. These are synthetic or mocked checks, not live
usage availability, billing accuracy, rendering or a confidentiality audit.
`tests/EditorialRunnerChecks` also checks `METRICS aggregate window statistics`,
`METRICS aggregate partial usage and overflow`, and `METRICS interrupted runner
is not completed`; these cover packet ownership, deterministic aggregation, report window eviction, incomplete
usage, overflow, immutable snapshots and a synthetic escaped observer exception.
`tests/FrontendBoundaryChecks` checks `CONTRACT editorial metrics report states
and values passed` using synthetic presentation fixtures. It does not exercise
native window interaction, rendering, or mixed collector-produced data end to end.
The synthetic `CONTRACT turn duration chart presentation passed` and
`CONTRACT stage duration line chart points passed` checks cover chart presentation
data, not native rendering, input, accessibility or live provider behavior.
`CONTRACT selected stage point details passed` covers selected-point presentation
with synthetic fixtures, not native interaction, rendering or accessibility.
`CONTRACT stage chart decoration preserves point selection passed` checks synthetic
chart decoration hit-test settings, not native input, rendering or contrast.
`tests/EditorialRunnerChecks` checks `METRICS latest versus preceding baseline`
with synthetic timestamps, partial usage, eviction, failures, interruption and
ambiguous multiple calls; it does not establish live fragment timing or rendering.

### EDITORIAL-EXPORT — Explicit local diagnostic save

The CLI `export` command and desktop Debug controls' Export session dialog offer
retained editorial packets and metrics. Schema-3 JSON contains the
serialized retained packet objects at the snapshot boundary, including the
static opening, questions, accepted responses and citations, stage outcomes and
diagnostic references, projections and source excerpts, source identities,
policy, provider selection, and each packet's own optional raw metrics.
Only each packet's top-level `Direct` and `Adjacent` knowledge graphs are omitted;
other graph-related content can still appear in retained fields. The derived
top-level `Metrics` report is omitted; packet metrics are not limited to the
ten-turn in-app report window. Schema 3 is incompatible with schema 2 consumers
that require those fields; consumers should check `Schema`. Existing schema 2
files are not modified or migrated. Collection is on by default,
and missing values are not zero.

The runner captures one immutable packet-list version before serializing; a
concurrent turn can therefore appear at an intermediate stage, including after
a terminal status but before finalized metrics are attached. In-progress
metrics are not exported. Interrupted turns retain any packet and finalized
interrupted metrics actually recorded. Pre-packet rejections, display-only
provisional fragments, discarded or rejected proposals, and unretained transport
payloads are absent. Packets and projections are not exact wire transcripts,
and the export is not a complete record of every provider interaction.
All packet content is untrusted and can contain sensitive text, including
secrets entered by a user or present in source material, model output or
misconfigured identifiers; there is no redaction or confidentiality guarantee.
Review before sharing and do not execute or blindly trust exported content.

The user is told the scope and chooses the path explicitly. Saving creates a private
same-directory temporary file, flushes it, and moves it without overwriting an
existing destination; Unix creation requests user-only permissions. Windows
permissions follow the directory. Direct UNC and Windows mapped network paths
are rejected, but mounts and synchronized folders may transmit files and are
not reliably detected. A crash may leave the temporary file; filesystem power-loss
durability, hostile directory races and confidentiality are not established.
No export operation makes a provider request. Saving is synchronous.

**Tests:** `EditorialRunnerChecks` checks `EXPORT retained packets metrics and
create-only save` with twelve synthetic turns and `EXPORT running snapshot is
detached`. It compares every other serialized packet property with the retained
original, including synthetic token usage across twelve turns, and checks the
unchanged ten-turn report. `EditorialCliRoutingChecks` checks local routing, sensitive disclosure,
cancellation and the single export scope. `FrontendBoundaryChecks` checks synthetic scope
and disclosure presentation. These do not establish native dialogs, arbitrary
filesystem behavior, live provider output or a confidentiality audit.

For a synthetic opening and twelve fixture turns with synthetic usage, the runner
check serializes both the former schema-2 shape (full retained packets and the
current report) and schema 3 as indented UTF-8 JSON with string enums. One run
measured 629,406 versus 467,608 bytes (25.7% smaller). Timing values and session
contents affect the sizes; this is not a prediction for real sessions. The new
snapshot avoids building the report and a separate packet array, but still creates
detached JSON packet values and does not reduce retained session memory.

### EDITORIAL-TIMING — Opt-in local structured timing experiment

Set `SCRYER_EDITORIAL_TIMING=1` in the CLI or desktop process environment before
constructing its editorial runner to write `[editorial-timing]` JSON lines to
standard error. It is off by default. Each line contains only a fixed event name,
numeric stage and optional numeric status, and monotonic milliseconds since runner
turn entry. Running stages emit start and terminal events; stages skipped or
cancelled before entry emit terminal events only. Model start/end brackets the
runner's generation interface, not necessarily a single transport request; its
end outcome describes the call, not subsequent validation. Incremental answers
emit the first safe provisional fragment event per stage, if available; buffered
generation and unsupported streams do not. This is before any UI rendering and
does not establish time to visible pixels. Pre-packet rejection has no events.

No content, paths, identities, credentials, usage, diagnostic details or network
operations are added. Timing and stages reveal activity patterns. There is no
application-managed file or retention; stderr may be absent in desktop launches
or redirected and retained by the user or host. Synchronous output may add latency
or block on an unresponsive destination; exceptions are swallowed. Concurrent
process output may interleave, and no cross-process correlation is provided. This
is an experiment, not a privacy guarantee or production telemetry system.

**Tests:** `tests/EditorialRunnerChecks` checks `TIMING fixed events and first
fragment`, `TIMING skipped and cancelled stages`, `TIMING sink failure is
nonfatal`, `TIMING opt-in stderr schema`, and `TIMING model cancellation outcome`
with synthetic sources and generators. They do not test native desktop stderr,
live providers, actual rendering, hostile sinks or arbitrary output redirection.

### EDITORIAL-USAGE — Opt-in local provider usage experiment

Set `SCRYER_EDITORIAL_USAGE=1` in the CLI or desktop process environment to emit
`[editorial-usage]` JSON lines to stderr for runner generation calls. It is off
by default and independent of `SCRYER_EDITORIAL_TIMING`. Each line has runner-local
turn and per-turn call numbers, numeric stage and call outcome, start milliseconds
from turn entry and call duration; these bracket the generation interface, not
necessarily a single HTTP request or validation. ChatGPT Responses completed
events and OpenRouter streaming usage (including empty-choice usage events) supply
allowlisted nonnegative input, output, cached and reasoning token counts, and
OpenRouter's reported cost when present. Null means unknown, not zero. Cost is
provider-reported, not an independently verified price or billing total. No
extra request or provider selection change is made. Direct adapter calls outside
a runner scope do not produce lines; unsupported transports have unknown values.
Failures and cancellations emit a line when the runner call was entered, potentially
with partial usage. Optional metadata is not required for success. Each usage line
also contains `Provider` and `Model`: the fixed provider name and exact configured
model captured at the application-owned selected adapter, not a provider response.
Both are null if no supported adapter was reached; the provider can be known while
the model is null if its identifier is empty, over 256 characters, or contains
characters outside ASCII letters, digits, `-`, `_`, `.`, `/` and `:`. An unknown
model is not truncated or replaced with a different selection. The CLI ChatGPT
adapter captures its configured choice before refresh/catalog; actual inference may
not occur. These fields do not drive selection, validation or retries.

The output contains no response contents, request identifiers, paths or credential
fields. Model identifiers themselves can reveal configuration and may contain
sensitive text if misconfigured; inspect logs before sharing. Turn numbers are runner-local and not globally unique;
concurrent output can interleave. Token counts, cost, stage and timing reveal
activity patterns. Stderr can be unavailable or redirected and retained externally;
there is no application-managed retention. Synchronous writes can block or add
latency; write exceptions are swallowed. This is not a privacy guarantee.

**Tests:** `tests/EditorialChatGptChecks` checks `CHATGPT optional streaming usage
is bounded and nonintrusive`; `tests/EditorialOpenRouterChecks` checks
`OPENROUTER optional streaming usage and empty choices`, with mocked HTTP and
synthetic valid, malformed and null metadata. The same projects check `CHATGPT
usage remains unknown on failure and cancellation` and `OPENROUTER usage remains
optional on failure and cancellation`, using failed streams and pre-cancelled
calls. `tests/EditorialRunnerChecks`
checks `USAGE opt-in call schema failure and cancellation` and `USAGE selected
adapter identity and unsafe model`, and `USAGE invalid diagnostic element is
nonfatal` using synthetic generators and failing mocked
HTTP. Timing events do not carry identity or correlation IDs; simultaneous
timing/usage streams cannot be reliably joined across concurrent runners. These
checks do not establish live usage availability, billing accuracy,
native desktop stderr, arbitrary redirection, or end-to-end runner/provider
failure and in-flight cancellation usage capture.

### PROVIDER-COORDINATION — Provider-capable entry points
CLI interactive sessions hold the exclusive lease through their lifetime and guard
each selected provider action against recovery. `--chatgpt-models` holds it through
refresh and model listing. Standalone provider login/logout holds the lease and
an owned marker; the live ChatGPT decision experiment holds the lease through
refresh, catalog and decision calls. Explicit local development
commands and `--version` remain available. Normal desktop startup uses the
desktop configuration with approvals and a session-lifetime lease;
`--offline` remains local without settings.
Synthetic injected backends remain available for offline tests. This is not an
OS network sandbox; lower-level public APIs and older binaries are not protected
by these entry-point checks.

**Tests:** `experiments/RealSessionHost.OfflineTests` checks `desktop settings
and plain offline resolve without startup`, `CLI unknown command blocked;
synthetic offline command remains`, `QUARANTINE CLI version remains
local`.
These checks use synthetic arguments and local processes, not providers.
The broader `tests/Scryer.Tests` passes 529 checks with a test-only executable
compiled from production CLI startup source. Its CLI subprocess checks use fresh
synthetic settings roots, disable system credentials and deny provider HTTP.
This is not a test of production user-directory resolution, live provider behavior,
or an OS network sandbox.

### PROVIDER-LEASE — Cooperative write ownership experiment
The settings-directory lease uses an exclusive persistent lock file. The injected
settings backend acquires it around protected operations and validates marker
ownership before completing a write. It does not protect an entire active provider
session or all direct APIs. Standard saved-ChatGPT desktop and settings hosts now
hold the lease through session drain; interactive CLI owns it through session exit.
Cooperation by all binaries is required. No automatic recovery-marker clearing
or credential deletion is introduced. Directory-entry power-loss durability,
forced-crash release, hostile file replacement and snapshot freshness are not
established.

**Tests:** `tests/SavedProviderBackendChecks` checks `LEASE excludes another
process`, `LEASE available after release`, `LEASE stale proposal cannot
overwrite`; the cross-process checks
ran on Windows. `tests/TypedProviderSetupChecks` checks `RECOVERY changed marker
is not cleared`. No pre-implementation red phase was recorded for the lease tests.
`tests/DesktopHostChecks` checks `DESKTOP settings session excludes competing
lease`, `DESKTOP settings lease released after disposal`, `DESKTOP conflicting
session fails before startup`, `DESKTOP failed startup releases session lease`,
`DESKTOP session lease held throughout drain`, and `DESKTOP session lease
released after drain` using synthetic host dependencies.
The same suite checks `DESKTOP saved startup excludes second process`, `DESKTOP
saved startup releases lease after session`, `DESKTOP leased startup rejects
changed selection`, `DESKTOP recovery marker blocks saved startup`, `DESKTOP
session drain excludes second process`, and `DESKTOP session drain releases
lease to second process`.
It also checks `DESKTOP Windows settings factory starts offline with synthetic
empty directory`, `DESKTOP Windows settings host excludes second process`,
`DESKTOP Windows settings host releases lease after shutdown`, `DESKTOP Windows
settings host rejects recovery marker`, and `DESKTOP settings shutdown holds
lease while staging drains`.
After an accepted inquiry action finishes, the coordinator checks for an
unresolved marker under its operation gate; it latches recovery, disconnects
and discards a pending proposal. It does not interpret transient markers while
an action is in progress. `tests/DesktopHostChecks` checks `DESKTOP temporary
in-flight marker does not latch and settings stay excluded`, `DESKTOP completed
temporary marker preserves active session`, `DESKTOP failed action latches
recovery and disconnects without clearing marker`, `DESKTOP recovery remains
latched after external marker disappearance`, and `DESKTOP handled provider
failure latches recovery even when action reports success`. The snapshot is
corrected after completion, but there is no separate frontend notification.
`tests/SavedProviderBackendChecks` additionally checks `CLI STANDALONE retains
lease across async work`, `CLI STANDALONE returns operation result`, `CLI
STANDALONE releases lease after completion`, `CLI MODELS empty synthetic
credential store fails without refresh marker`, and `CLI STANDALONE marker
rejects operation before callback`. These do not exercise a real model catalog.
The same suite checks `CLI GUARD permits healthy provider action`, `CLI GUARD
failed first provider action leaves recovery marker`, `CLI GUARD blocks same-turn
follow-on 0` through `8`, `CLI GUARD aborts automatic same-turn follow-on after
ambiguous refresh`, and `CLI GUARD disposed lease blocks provider before
invocation`. `CLI SESSION synthetic session-success`, `CLI SESSION synthetic
session-login-fail`, `CLI SESSION synthetic session-logout-fail`, `CLI SESSION
synthetic session-refresh-fail`, and `CLI SESSION releases lease after unhandled
failure` exercise shared shell/menu/manager routing with injected authentication
and composers, not production argument parsing, real credentials or provider calls.
The same suite checks `CLI STANDALONE --openrouter-login success`, `unconfirmed`
and `exception`, and the corresponding checks for `--chatgpt-login` and
`--chatgpt-logout`, using injected operations. Unconfirmed outcomes including
some cancellations retain the marker and require independent recovery.
The same suite checks `CLI DECISION success`, `CLI DECISION refresh-marker`,
`CLI DECISION catalog-marker`, `CLI DECISION experiment-marker`, `CLI DECISION
missing-model`, `CLI DECISION released`, and `CLI DECISION real refresh with
mocked HTTP`. These use synthetic credentials and injected catalog and decision
behavior; they do not establish live provider compatibility.

### PROVIDER-REFRESH-LEASE — Explicit refresh primitive
The explicit lease-bearing ChatGPT refresh primitive requires a live matching
lease and places an owned marker before a potentially rotating request. It
completes the marker only after local replacement; an ambiguous failure retains
it. The legacy overload fails closed. The standard saved-ChatGPT desktop
composer receives its host-owned lease and standalone model listing uses its
operation lease; the desktop settings factory and interactive CLI supply their
host-owned leases. Other direct callers are not established.
Provider lease precedes the refresh lock. Flushing the marker contents does not
establish directory-entry power-loss durability.

**Test:** `dotnet run --project tests/ChatGptRefreshLeaseChecks` reports
`Refresh lease checks passed.` with synthetic credential stores and mocked HTTP,
including success, ambiguous failure and lease/marker rejection. It does not test
real Windows credential storage or provider compatibility. Its new checks were
observed failing to compile before the lease-bearing overload existed.

### SETTINGS-SEAM — Provider-settings coordination
An internal startup restore primitive rechecks the complete saved
configuration and recovery marker under a session lease before installing the
exact approved provider/model, without rewriting it. Host approval and startup
integration are not supplied by this primitive. `tests/SavedProviderBackendChecks`
checks `RESTORE mismatch does not activate`, `RESTORE changed saved selection
does not activate`, `RESTORE recovery marker does not activate`, and `RESTORE
exact approved saved selection activates without write`. `tests/DesktopHostChecks`
also checks `DESKTOP approved coordinated startup restores exact provider with
settings`, `DESKTOP approved coordinated startup retains host lease`, `DESKTOP
approved coordinated startup rejects changed model without fallback`, `DESKTOP
approved coordinated startup rejects offline selection`, `DESKTOP approved
coordinated startup rejects recovery`, `DESKTOP approved offline startup exposes
settings under lease`, and `DESKTOP approved offline startup rejects changed
selection`. These use synthetic packages and adapters, not live providers.

`ProviderSettingsCoordinator` wraps an inquiry session and an injected settings
backend. It rejects simultaneous inquiry/settings operations while the other
operation is running. Setup returns a credential-free proposal and requires a
separate matching approval; decline, cancellation, stale approval and replacement
discard the host-owned proposal. Offline and removal invalidate pending proposals.
The adapter is responsible for staging without changing active or saved settings,
thread-safe detached snapshots, and atomic commit or safe offline recovery. The
wrapper must be the only route to both the session and backend. Asynchronous
disposal refuses new operations, cancels in-progress staging, and waits for accepted
work before disposing a pending proposal; synchronous disposal requires it already
be idle. It does not cancel an active inquiry or commit, so disposal can wait indefinitely.
Activation proposals expire and dispose their staged resource after five minutes by
default. Decline works during an inquiry; once commit starts it returns busy.
Removal proposals also expire after five minutes. ExpiresAt is informational;
monotonic host checks enforce deadlines.

Normal desktop startup exposes this service through the optional
`IProviderSettingsSession` session interface after the two startup approvals.
`--settings` is retired; `--offline` does not expose it. The startup disclosure identifies credential-only connection,
saved switching, exact-model selection and change, offline, confirmed removal,
separately authorized OpenRouter and ChatGPT discovery, refresh recovery risk and
separate activation approval and removal confirmation.
The Windows host
factory constructs a saved-provider backend; it can start offline or restore an
approved exact selection, and can prepare and
approve an already saved exact model, stage new OAuth setup and confirm credential
removal; both providers' discovery is available as described below. Its settings file is separate from
the CLI's legacy selection. If absent, an explicit one-time offer imports an
exact legacy ChatGPT selection; acceptance imports under a lease and recovery
marker, and decline records offline under the same protections. Neither changes
the CLI selection. The optional amber view panel
offers active/saved/offline status, credential-only connection, saved switching,
exact-model selection and change, separately authorized discovery, offline and confirmed
removal including credential-only accounts. Saved-model change requires approval;
an ambiguous persistence failure goes offline and blocks writes for recovery. Frontend
lifecycle and visual behavior and live OAuth are not proven. On an ambiguous activation write failure
it disconnects in memory; a failed offline write also leaves it offline in memory.
On restart, online selection still requires fresh approval. Cooperative processes
serialize through the session lease; older or uncoordinated callers can bypass it.
The desktop now also offers explicit
offline startup, independent of this seam. OpenRouter documents key deletion as requiring a separate
management key; direct users to its key-management interface rather than claiming
local deletion revokes a key.

The experimental macOS host selects an OpenRouter-only backend using the
default Keychain store, shared OAuth staging and exact-model coordination.
ChatGPT is unsupported and a saved ChatGPT selection fails without fallback.
Normal macOS startup skips the Windows-only legacy ChatGPT import offer without
writing a selection. OpenRouter connection stages in the browser, commits only
the credential under the existing marker and lease, and does not activate a
model; selection and removal retain their separate approvals. Local removal
does not revoke the remote key. These are implementation paths, not verified
macOS or live-provider support.

**macOS synthetic trace:** `tests/SavedProviderBackendChecks` reports
`MAC-ROUTER unsupported ChatGPT cannot stage`, `connection stores key without
activating`, `model proposal does not activate`, `activation selects exact
model`, `restore rejects changed model`, `restore accepts exact approved
selection`, `removal disconnects and requires remote action`, `unsupported
removal makes no protected write`, `ambiguous credential write blocks retry`,
and `saved ChatGPT fails without fallback` (each prefixed `MAC-ROUTER`).
The same suite checks `MAC-ROUTER new account stays staged` and
`MAC-ROUTER new account activation commits exact model`.
`tests/ProviderCoordinatorChecks` reports `PLATFORM macOS supports only
OpenRouter`, `PLATFORM unsupported typed operations rejected`, `PLATFORM macOS
OpenRouter operations reach backend`, `PLATFORM coordinator rejects unsupported
provider`, and `PLATFORM Windows supports both providers`.
`experiments/RealSessionHost.OfflineTests` reports `MAC-ROUTER skips Windows
legacy import without writing`. `tests/FrontendBoundaryChecks` reports
`CONTRACT OpenRouter-only provider platform presentation passed`, covering
synthetic supported, unsupported and unknown display states. These use injected platform settings, synthetic
stores and no provider calls; they do not exercise native Keychain, browser,
desktop factory on macOS, native rendering or provider compatibility.

**Tests:** `dotnet run --project tests/ProviderCoordinatorChecks`: `COORD prepare
does not activate`, `COORD stale approval rejected`, `COORD decline preserves
prior`, `COORD approval activates`, `COORD failed activation preserves prior
fixture`, `COORD canceled setup preserves prior`, `COORD turn excludes settings`,
`COORD turn completes`, `COORD offline after turn`, `COORD remove routed`,
`COORD offline invalidates proposal`, `COORD settings exclude turn`,
`COORD shutdown rejects work and waits for turn`, and `COORD concurrent shutdown
completes after drain`, and `COORD late canceled preparation disposed without
activation`.
These are injected in-memory fixtures, not production persistence, GUI,
authentication, network, or provider compatibility checks.

### EDITORIAL-RESEARCH-GRAPH — Recent article projection

The experimental `InquirySnapshot.ResearchGraph` is null without an editorial
runner; otherwise it is a detached snapshot, including on initial and late
attachment. It has session-scoped opaque node and edge IDs, article titles,
independent `Cited`, `StartingResearch`, and `Suggested` flags, current offer IDs,
directed edges and a truncation flag. Static opening selections are starting
research, not model citations. Other nodes come only from accepted response
citations resolved through the exact stage projection, or actual current published
offers. The window is the runner's last `RecentPackets` packets, including opening
or in-progress/failed packets when present. Unresolvable citation mappings are
omitted. IDs persist for the session even if an article leaves and reenters the
window; the ID maps are retained for the session lifetime.

Accepted current and transcript `EditorialCitation.ArticleId` is a nullable
`EditorialResearchNodeId` from the same session map. It resolves only through
the unique response-stage projection and handle, a unique source node and unique
article node, with safe display metadata; missing or ambiguous identity is null.
Equal titles do not imply equal IDs. IDs are opaque, session-local and not
persisted or portable; an ID may have no displayed node because the rolling
window or graph limits exclude it. Each displayed node's `ResolvedCitations` is
a detached array of accepted `EditorialCitation` display occurrences from the
recent packet window, including static opening, ordered by packet, response, then
citation. Duplicates are retained; consumers may deduplicate display actions.
Each is resolved through its own response's unique stage projection and unique
source and article identities. Unresolved or unsafe mappings are omitted, never
guessed or assigned by title; an empty array includes both no citations and no
resolvable citations. The array is bounded by retained window content, not a
separate item limit. It contains no paths or source bodies. Labels and subsection
titles are untrusted presentation data, not evidence of grounding or source access.
Legacy `Citations` occurrence references remain for compatibility, but their
`Turn` is runner-local and must not be joined to session transcript turn IDs.
The desktop research view consumes `ResolvedCitations` directly and rejects
items whose article ID does not match the selected node; it does not join
legacy references to the transcript. Within a node it collapses identical
inquiries in first-seen order, displays non-actionable labels as plain text,
and shows an unavailable indication for mismatched identities or when a cited
or starting node has no display items.
Transcript citations outlive the window and retain IDs.

Each displayed node's nullable `CitationRecencyPackets` is the number of created
non-opening runner packets after its most recent resolvable accepted non-opening,
non-Null Reading citation in retained packet history. Zero means the citation is
in the latest runner packet; null means unavailable, including when no such
citation can be resolved or a later accepted citation has unresolved identity
and could refer to the node. An unresolved citation in the same packet cannot
change the packet difference. Static
opening citations never count. Failed, cancelled and in-progress packets count
once created; pre-packet rejections and other actions do not. The host captures
one packet-list revision for both window and recency. Recency can refer to a
citation older than the graph window if the node remains displayed for another
reason; graph membership and occurrence references still use the window. This
value reveals session activity and citation history, not age in time, editorial
importance, grounding or secrecy. Rebuild consumers of the experimental contract.

Edges are non-membership package semantic relationships induced by displayed
articles, preserving direction, parallel edges and self-loops. The predicate is
shown only when it matches the bounded lowercase underscore predicate syntax;
otherwise `Kind` is null. Titles and relationship labels are untrusted display
data. Relationships reveal package metadata between displayed articles; they
are not evidence that a claim is grounded or a secrecy guarantee. Citation
subsection display titles may be projected; section bodies, package paths,
scores, and raw source identities are not.
At most 200 nodes sorted by package/article identity and 500 edges sorted by
package edge identity are included; `Truncated` indicates either limit. Edges
incident to omitted nodes are omitted. Offer IDs are associated before filtering
using actual suggestion identities, never labels. Selecting an offer remains the
existing non-pinned inquiry, with existing expiry, transfer and recovery rules.
Accepting a command or draining removes offer associations in the same published
snapshot. There is no new provider request.

**Tests:** `tests/EditorialDesktopChecks` reports `research graph distinguishes
cited starting research and suggested neighbor`, `research graph preserves
directed source relationship`, `research graph associates the published offer
with its distinct neighbor`, `research graph retains article identity while
consumed offer expires`, `research graph keeps same-title articles and their
offers distinct`, and `drain removes graph offer identities`. It also checks
`research graph deterministically bounds` 200/201 starting nodes and 500/501
edges, `research graph keeps stable identities and suppresses unsafe relationship
labels` and `research graph evicts opening research outside rolling window`,
each with synthetic fixtures. Filtered interleaved suggestion mappings and
every intermediate revision are not separately tested. These checks do not
establish native rendering, accessibility, live provider behavior, grounding
or secrecy.

The same suite checks `citation identity and occurrence join graph node`,
`opening citation identities join graph and transcript`, and `opening citation
identities survive graph eviction` with synthetic fixtures. It does not separately
exercise ambiguous identity mappings or reentry after eviction through the
session contract.
It also checks `graph carries self-contained accepted citation display`,
`graph displays correct subsections across mixed actions and late attach`, and
`graph retains ordered duplicate citation occurrences`, plus `opening graph
carries resolved citation displays` at graph bounds. It also checks `graph
retains accepted citation after later stage failure`, `graph keeps same-title
cited articles distinct` (including identical labels), `graph excludes
provisional citation`, `graph includes citation after provisional acceptance`,
and `graph excludes rejected citation proposal`. The latter uses an invalid
handle; provisional output does not itself contain citation handles. These
synthetic checks do not separately establish graph projection for ambiguous
identity mappings or every partial failure. The runner validates unique graph
identities and creates its own projections, so those ambiguous mappings cannot
be produced through these ordinary session fixtures. The runner-level `editorial
topic labels resolve exact stage-local identities` check covers synthetic
ambiguous display mapping, not graph-node omission.
`tests/FrontendBoundaryChecks` checks `CONTRACT research citations use
host-resolved items passed`, `CONTRACT research graph same-title citation
identity passed`, `CONTRACT research citation inquiries deduplicated passed`,
`CONTRACT incomplete research citation stays plain text passed`,
`CONTRACT research resolved citation refresh passed`, and `CONTRACT research
view selection and stale state passed`. The refresh check exercises graph
comparison, not an actual rendered `ResearchView.Apply` update or subscription.
The separate native synthetic probe below does exercise a selected citation
refresh through the session window; it does not cover real runner mixed actions
or every wrong-subsection case.
The same-title check includes a null article ID, and the incomplete citation
check covers a matching ID with a missing subsection title. A missing article
title and repeated plain labels are not separately checked. Real native input,
visual quality and accessibility remain unverified.
`tests/EditorialDesktopChecks` checks `citation recency ignores other actions and
pre-packet cancellation`, `citation recency counts failure and detaches old
snapshot`, `citation recency counts in-progress packet on late attach`, `citation
recency counts cancelled packet`, and `citation recency node follows graph window
eviction`; the existing graph distinction and bounds checks cover same-packet
citations, suggested-only nodes and static openings. Older-than-window recency
for a still-displayed node and ambiguous citation mapping are not separately
tested. These synthetic checks do not establish disclosure safety or visual fading.

`tests/FrontendBoundaryChecks` reports `CONTRACT research diagram reconciliation
plan passed`: synthetic pure-plan checks classify membership, title/size,
status, theme and nonvisual action-data changes, compare against rendered-node
data and reject duplicate identities. It also reports `CONTRACT research layout
request ownership passed`: synthetic checks cover supersession, cancellation,
late completion and subsequent retry of the UI-thread-confined ownership helper.
These do not establish actual layout timing, all asynchronous lifecycle races,
native input, rendered motion or accessibility.

The desktop's default workspace displays the research diagram and selected echo
alongside State, Scryer and Input, with resizable panel splitters. Debug controls
start hidden. Editorial offers are available through graph nodes and selected
echo, not a separate Current Offers panel. Legacy related-topic choices are no
longer presented in this workspace, as accepted by the user; underlying legacy
session and CLI commands are not removed. The graph offers full and recent fit;
recent fit targets latest-turn citations and current offers. Visual updates can
trigger automatic recent fitting, subject to viewport interaction and layout
timing. These display behaviors do not change host offer authorization.
Selected Echo offer feedback is scoped to the uninterrupted selection that
initiated the action. A retained selection can receive delayed feedback across
graph updates, but changing or losing selection invalidates it, even if the
same node is selected again. `tests/FrontendBoundaryChecks` checks `CONTRACT
research offer feedback selection ownership` with synthetic selection state;
it does not exercise end-to-end UI feedback or native interaction.
`tests/FrontendBoundaryChecks` checks `CONTRACT workspace panel minimum
dimensions passed` as pure sizing calculations. The user manually tested and
accepted splitter behavior; broader native input, rendering and accessibility
remain unverified.

The synthetic `tests/ResearchHarnessChecks` checks the
scripted fixture's duplicate-title IDs, accepted citation and published offer
identity, action recording, retained identities, citation refresh, offer expiry,
departure and reentry. These checks exercise only the fake session, not the
runner or frontend. Multiple Windows runs of the opt-in native probe passed its
named checks for two vertex identities, action dispatch, selected citation
refresh and offer expiry, selection retention and departure, reentry, live
retemplated connection-point identity and coarse edge geometry. It uses
reflection and raised click events, not native input, and does not establish
pointer or drag input, accessibility, visual quality or backend validation.

### EDITORIAL-DESKTOP-TOPICS — Session offers and citation follow-ups

The session maps accepted editorial citation handles through their response
stage's exact projection to display labels, retaining those labels with the
historical transcript response. The latest editorial snapshot also exposes
read-only Oracle topic labels once the Oracle stage succeeds. Late attachment
receives the current projection. Unresolved, ambiguous or unsafe local mappings
use `Source unavailable`; no package paths, source bodies or scores are exposed
by this projection. Neither labels nor citations prove grounding. Completed
turn snapshots additionally carry ordered `OracleOffers`, each with a distinct
session-owned opaque `EditorialOfferId` and label. Valid selection submits the
host-constructed `Tell me about {label}` as an ordinary inquiry through Dowsing
and Augury; it does not pin the original source. The offer exposes that exact
inquiry. Unsafe, unavailable or invalid constructed inquiries are not offered.
Offers expire when another command is accepted or the session drains; there is
no clock-based expiry. A stale ID returns `StaleOffer`, and busy operations return
`Busy`. A provider identity transfer requires the existing separate confirmation,
bound to the same offer, query and identities; no automatic confirmation or retry
occurs. Settings coordination and recovery checks apply. Accepted response and
historical transcript citations additionally expose structured display labels and
nullable `ArticleTitle` and `SubsectionTitle`: null denotes unavailable, while a resolved article
without a heading uses its article title. They are not source identities. Earlier
Oracle lists are not retained. This is not a secrecy guarantee.
The view presents current offers through the research graph and selected echo,
preserves the prompt draft, disables them when busy, disconnected or the
stream has failed, and reports stale IDs. It does not duplicate the Oracle
list in transcript history. Structured citations in accepted current and historical
responses are grouped by session-local article identity when both titles are present;
citations without an identity remain separate, even when titles match. Those citations are links submitting the
fresh inquiry `Tell me more about {article title}: {subsection title}`; citations
missing either title are plain text. Both citation
and offer links show the inquiry in their hint, and citation follow-ups do not
pin a source. The confirmation dialog does not explicitly revoke
the pending token on decline; the view discards it. The coordinated settings
gate serializes provider changes with selection. The desktop passes the approved
`From` and `To` to the runner, which compares them against its own history and
selection at the actual runner start, before creating a packet or searching.
If a change requires a new approval at that boundary, the accepted turn fails
closed with `InvalidConfirmation`, no confirmation object and no retry; its
old offer has already expired. This also applies if an initially unnecessary
transfer becomes necessary. The public legacy runner boolean overload does not
provide this bound-approval guarantee. Uncoordinated selection changes after
the runner's start are not serialized by this check; existing per-stage guards
are not an atomic provider lock, and no protection against hostile processes or
arbitrary direct callers is claimed.
Changing citation values from handles to labels changes the experimental
contract's semantics; rebuild consumers.

**Tests:** `tests/EditorialDesktopChecks` checks `resolved citation labels and
Oracle topics reach session`, `late attach receives resolved topic projection`
and `historical editorial structured citations remain in transcript`; these use a
synthetic source and generator. `tests/EditorialRunnerChecks` checks exact
stage-local resolution and unavailable cases under `EDITORIAL-CLI-TOPICS`.
`tests/EditorialDesktopChecks` additionally checks `late attach receives session
offer with exact inquiry`, `offer selection searches its exact inquiry and invokes Augury`, `consumed offer
is stale`, `offer transfer denial makes no search`, `offer transfer needs explicit
confirmation`, `duplicate labels have distinct ordered offer identities`,
`duplicate offer confirmation cannot switch item`, and `duplicate offer searches
normally without pinning neighbor`, `offer selection is busy during editorial
turn`, and `drain invalidates published offers and refuses selection`.
It also checks `current response exposes structured citation and subsection`
and `historical editorial structured citations remain in transcript`.
`tests/EditorialRunnerChecks` checks article titles, unavailable and ambiguous
structured mappings and a resolved title colliding with the unavailable display
text in `editorial topic labels resolve exact stage-local identities`.
`tests/DesktopHostChecks` checks article titles in current and retained static
opening citations in `offline initial attach includes static opening and starting
citation` and `offline static opening retained after action`.
`tests/EditorialDesktopChecks` checks `late transfer fails closed without
unusable confirmation`, `runner rejects changed approved identity before
search`, and `raced offer cannot be retried automatically` with deterministic
synthetic identity changes. `tests/EditorialRunnerChecks` checks `bound transfer
checks exact prior and destination identities at runner start`. These do not
prove exclusion of uncoordinated changes after runner start.
`tests/ProviderCoordinatorChecks` checks `COORD settings gate blocks offer
selection before dispatch` and `COORD offer selection preserves id, confirmation
and result` with a fake session and backend. `tests/DesktopHostChecks` checks
`DESKTOP offer recovery blocks dispatch` and `DESKTOP offer recovery overrides
dispatched result` with synthetic markers, a saved-provider backend and a fake
session; these do not test live providers.
`tests/FrontendBoundaryChecks` reports `CONTRACT editorial citations preserve
accepted history and projection identity passed`, `CONTRACT Oracle links preserve
offer identity and disabled state passed`, `CONTRACT citation link inquiry matches
its hint passed`, `CONTRACT citations grouped by article identity passed`, and `CONTRACT terminal prompt history
preserves draft passed`. These do not establish actual window interaction,
rendered pixels, native input, accessibility, live provider compatibility,
grounding or disclosure safety.

### EDITORIAL-DESKTOP-SESSION — Optional in-process editorial capability

Desktop stage failure presentation maps recognized sanitized reason codes to
fixed explanations and uses a generic fallback for unknown or empty reasons,
without displaying raw reason strings. `tests/FrontendBoundaryChecks` checks
`CONTRACT editorial stage failure explanation passed` using synthetic stage
formatting; it does not establish native rendering or diagnose an actual provider
failure.

Each current `EditorialTurnResponse.Origin` and accepted transcript
`InquiryLine.EditorialOrigin` carries `EditorialResponseOrigin`: `Generated`,
`NullReading`, `StaticOpening`, or safe default `Unknown`. Non-editorial
transcript entries use null. Null Readings remain mode/response ID Scry for
compatibility; their explicit origin is authoritative, including on late attach
and historical transcript entries. Null Reading provisional and interrupted responses
also retain `NullReading` origin. Other generated provisional and interrupted responses
have `Generated` origin. The CLI and Desktop render Null Reading with a separate
label; the Desktop uses origin rather than response text. `tests/FrontendBoundaryChecks`
checks `CONTRACT Null Reading origin is presented in current and historical responses
passed` using synthetic presentation fixtures, not native rendering.
For a normally completed empty pool Augury is skipped `no_offers`; for a validated
empty selection it succeeds `empty_selection`; Scry skips `no_selected_evidence`.
Dowsing `no_offers` alone refers only to fresh search. After Oracle, a separate
NullReading stage requests and validates a generated response for either normal
outcome; it skips on other outcomes. Its failure is reported separately and does
not create an accepted response. Failure retains failed stage/reason and
downstream `upstream_failure`, not a Null Reading. Stage
outcomes are current-turn data, not retained per historical transcript line.
`tests/EditorialDesktopChecks` checks both null outcomes, current/transcript/late
attachment, static and generated origin, provisional origin, and synthetic
provider/search/invalid-selection failures; `null reading provisional stream retains
origin` and `null reading stream accepted after validation` cover synthetic
incremental Null Reading. `tests/EditorialRunnerChecks` checks
CLI labels and failure reasons. Native presentation has not been visually tested.

Coordinated desktop sessions implement the optional `IEditorialInquirySession`;
ordinary/offline sessions without an editorial provider report `Unavailable`.
The existing startup disclosure authorizes editorial turns. The selected
provider/model is resolved from the application-owned settings backend while
`ProviderSettingsCoordinator` holds its operation gate; there is no fallback.
Provider/model changes that would transfer packet context require a one-use
confirmation ID bound to the question and exact `From`/`To` identities. A
rejected transfer makes no source search or provider call.

Editorial activity and sanitized fixed stage/status outcomes are projected into
the revisioned inquiry snapshot; full packets, projections and raw exceptions
are not part of the contract. Validated response text/citations are player-facing
output and are not evidence of grounding. Submission waits for cancellation
cleanup; session drain and host disposal wait for accepted work, and the host
disposes its SQLite editorial source after drain.

Generators may additionally implement `IIncrementalEditorialGeneration`. Its
callback emits answer-text fragments; the runner accumulates bounded, text-safe provisional text through
the session snapshot as `EditorialTurnResponseStatus.Provisional`. It is
display-only and is not packet history, evidence, or an accepted response.
Only the completed proposal is validated; a validated final response replaces
the provisional text with `Accepted`, while a failed/cancelled turn marks any
remaining provisional text `Interrupted`. Generators without the optional
capability retain buffered behavior. ChatGPT Responses and OpenRouter
chat-completions transports report cumulative structured JSON internally. The
guard extracts only decoded answer fragments when the root begins with a literal
`text` string, with bounded input and output. Unsupported property order or
property spelling, non-prefix callbacks and malformed strings stop incremental
projection; the selected provider still returns its final proposal for validation.
Previously displayed provisional text cannot be retracted. Streaming errors, refusals, incomplete
terminations, cancellation and selection/health changes do not accept provisional
text. No model/provider fallback is attempted. OpenRouter requires its SSE
delta/`stop`/`[DONE]` shape; other event shapes fail closed. Each adapter bounds
bytes while reading the live response stream. If an explicitly selected adapter
does not implement incremental transport, the guard may use buffered generation
on that same adapter; it never changes provider/model or retries. This
implementation does not establish live compatibility, grounding or UI behavior.

**Tests:** `tests/EditorialDesktopChecks` checks `completed turn status`,
`completed summary status`, `Augury stage projection`, `accepted response
projection`, `configured provider reports editorial capability`, `one explicit
turn runs through the packet workflow`, `provider
change requires explicit transfer`, `transfer denial makes no new search or
provider call`, `transfer confirmation is bound to its question`, `confirmed
transfer runs the next packet turn`, `unconfigured session stays unavailable`,
`unconfigured session reports editorial capability unavailable`,
`snapshot publishes sanitized in-flight stage progress`, `concurrent editorial
turn is rejected as busy`, `accepted turn completes after release`, `cancelled
editorial turn drains before returning`, `session accepts a new turn after
cancellation drain`, `incremental text is projected as provisional`,
`incremental text becomes accepted only after validation`, and `pre-packet
failure publishes terminal sanitized status`. The incremental check uses a
gated synthetic generator and does not exercise a live provider or frontend.
`tests/EditorialDesktopChecks` also checks `mock ChatGPT streams answer text
without structured JSON`, `mock ChatGPT fragmented escapes and termination are
validated`, and the equivalent `mock OpenRouter` checks, for completed,
incomplete and invalid streams through adapter, guard, runner and session.
`tests/EditorialGuardChecks` checks `GUARD incremental answer decoder handles
split escapes and fails closed`. `tests/EditorialChatGptChecks` checks `CHATGPT
structured deltas project only answer fragments before validation`;
`tests/EditorialOpenRouterChecks` checks `OPENROUTER structured deltas project
only answer fragments before validation`. These use mocked HTTP and synthetic payloads, not live provider
compatibility or grounding. The CLI ChatGPT adapter delegates to the same
streaming transport after its existing refresh/catalog checks; that delegation
has no separate provider-call test.
`tests/DesktopHostChecks` checks `approved desktop session
uses exact provider for editorial workflow` for synthetic ChatGPT/OpenRouter
identities and mocked generation, and its host cleanup check exercises the
SQLite-backed source lifetime (`desktop editorial SQLite source releases package
after host drain`). These establish local routing and projection
behavior only; they do not test live provider compatibility, model quality,
vault grounding, or UI behavior.
`IProviderSettingsCapabilities` additionally describes distinct new-account and
saved-switch operations, capability/discovery disclosures, approval and decline,
offline and confirmation-based removal with local and remote outcomes. Model
discovery is separately authorized.
OpenRouter's Windows adapter offers a cancellable authenticated catalog request,
bounded to 1 MiB and 100 entries, with a 20-second deadline. It requests only the
first page and marks results potentially incomplete; malformed, duplicate or
unsafe entries are rejected. It does not select or activate a model or establish
price or availability. Authorization, host gate, session lease and recovery
checks apply; shutdown requests cancellation and drains, which can still wait on
noncooperative dependencies. ChatGPT discovery separately authorizes access and
may refresh rotating credentials under the session lease and write-ahead marker.
If refresh is ambiguous, including cancellation, the marker remains; recovery
takes precedence over cancellation and the backend disconnects without retry or
marker clearing. Its catalog request is bounded to 1 MiB and 1,000 entries,
filters non-list models, rejects unsafe or duplicate visible IDs and names, and
reports potentially incomplete results. Discovery never selects a model. The
disclosure identifies access and refresh credentials, network address and refresh
recovery risk. The user reports manually finding ChatGPT and OpenRouter models and
switching between them in the current UI without typing model names. This was not
independently reproduced and does not establish comprehensive live compatibility,
grounding or pricing; other frontend behavior remains subject to verification.
Redirect disabling depends on the host
HTTP client; lower-level callers must supply a redirect-disabled client.
`tests/ModelDiscoveryChecks` checks `DISCOVERY bounded request and sanitized
result`, `DISCOVERY unsafe identifier rejected`, `DISCOVERY response bound`,
`DISCOVERY rejection sanitized`, `DISCOVERY timeout is not cancellation`,
`DISCOVERY user cancellation`, `DISCOVERY cancels in-flight HTTP`,
`DISCOVERY separate incomplete disclosure`,
`DISCOVERY no authorization no call`, `DISCOVERY ChatGPT unavailable`,
`DISCOVERY host gate`, `DISCOVERY shutdown drains`, `DISCOVERY recovery beats
shutdown cancellation`, `DISCOVERY late success discarded after cancellation`,
`DISCOVERY marker blocks network and goes offline`, `DISCOVERY post-action
marker suppresses results`, `DISCOVERY marker takes precedence over cancel`,
`DISCOVERY marker takes precedence over io`, and `DISCOVERY ChatGPT disclosure
includes credential and network`. Windows checks in the same project include
`DISCOVERY ChatGPT denial makes no request`, `DISCOVERY ChatGPT pre-cancellation
makes no request`, `DISCOVERY ChatGPT refresh and catalog succeed without
selection`, `DISCOVERY ChatGPT discovery excludes inquiry and settings`,
`DISCOVERY ChatGPT canceled rotation retains marker and takes precedence`,
`DISCOVERY ChatGPT catalog cancellation after committed rotation stays healthy`,
and `DISCOVERY ChatGPT shutdown rotation retains recovery`. These use synthetic
Windows credential files and mocked HTTP. `tests/ChatGptDiscoveryCatalogChecks`
checks `request`, `visible models and order`, `invalid input rejected`, `rejection
sanitized`, `redirect not followed by adapter`, `failure sanitized`, `in-flight
cancellation`, and `timeout is not cancellation`. These are offline checks, not live catalog
compatibility, complete pagination or proof of confidentiality.
`dotnet run --project tests/ProviderCapabilitiesChecks` checks the shape only.
`dotnet run --project tests/DurableProviderConfigurationChecks` checks `PASS:
durable provider configuration` for synthetic offline/default, strict schema,
exact-model retention and, on Windows, locked-file replacement. `dotnet run
--project tests/SavedProviderBackendChecks` checks `SAVED offline snapshot retains
both configurations`, `SAVED prepare does not activate or persist`, `SAVED decline
preserves offline`, `SAVED approval commits exact selection`, `SAVED ambiguous
commit failure goes offline` (Windows only), `SAVED offline disconnects and retains
configurations`, `SAVED unsupported removal fails explicitly`, and `SAVED mismatch
does not activate`. These use a synthetic composer, not Windows credentials.
The same project checks `CAPABILITIES local snapshot lists saved providers`,
`CAPABILITIES unsupported features do not pretend success`, `CAPABILITIES saved
proposal discloses exact configuration`, `CAPABILITIES approval activates saved
configuration`, `CAPABILITIES approval cannot be replayed`, `CAPABILITIES offline
leaves no active provider`, `CAPABILITIES decline preserves offline`,
`CAPABILITIES canceled preparation reports canceled`, and `CAPABILITIES active
turn blocks switching`.
The same project checks `MODEL capability advertises saved change`, `MODEL
preparation discloses exact model without mutation`, `MODEL decline preserves
configuration`, `MODEL invalid identifier rejected`, `MODEL approval persists
and activates exact model`, `MODEL approval cannot replay`, `MODEL offline
invalidates pending change`, `MODEL inquiry excludes preparation`, and on Windows
`MODEL ambiguous write fails closed and blocks stale writes` and `MODEL recovery
blocks further changes`. These use synthetic composers and stores.
`tests/DesktopHostChecks` exercises `DESKTOP coordinated session exposes same
typed settings service`, `DESKTOP coordinated host stages saved
selection offline`, `DESKTOP coordinated host activates only on approval`,
`DESKTOP coordinated host returns offline`, and `DESKTOP coordinated host
disposes client without network` using an injected synthetic backend. The
Windows factory checks above use an isolated synthetic settings directory.
`dotnet run --project tests/TypedProviderRemovalChecks` checks `Typed provider
removal checks passed.` with injected removal, staged-proposal expiry, inquiry
exclusion and cancellation. `dotnet run --project tests/TypedProviderSetupChecks`
checks `SETUP capabilities advertise available setup`, `SETUP prepare is staged
with expiry`, `SETUP decline disposes without commit`, `SETUP approval commits
then activates`, `SETUP existing account cannot be overwritten`, `SETUP ambiguous
commit disconnects and reports recovery`, `SETUP unresolved recovery blocks stale
writes`, and `SETUP shutdown cancels waiting preparation`.
These use synthetic delegates and do not establish live OAuth or provider behavior.

### SETTINGS-OAUTH-STAGING — Credential staging and recovery
`ChatGptLoginFlow.StageAsync` exchanges a supplied accepted callback and verifies
identity without storing credentials; `OpenRouterOAuthStaging` obtains a loopback
callback, checks it and exchanges it for an unsaved key. Both check cancellation
before returning. OpenRouter staging owns its listener and has a bounded timeout;
the caller must use an HTTP client with automatic redirects disabled, keep the
credential out of frontend data and logs, and dispose the returned key. Disposing
releases its string reference but cannot zero immutable strings. ChatGPT's staged
result also contains managed credential strings. Cancellation cannot undo a remote
authorization and does not prove no remote credential was issued. Both primitives
are used by the opt-in Windows settings backend; neither alone commits credentials,
handles account replacement, or approves inference.

`StagedCredentialCommit` is a separate single-use host-owned create-only
credential write, with a bounded lifetime and an explicit cancellation cutoff
immediately before the synchronous save. A storage exception is indeterminate,
not proof of success or failure; no automatic credential deletion or retry occurs.
The OpenRouter commit accepts an `IOpenRouterKeyStore`; this is an integration
seam, not a macOS desktop settings implementation or proof of Keychain behavior.
The two stores are not atomic. `SetupConfigurationCommit` offers a credential-then-configuration commit
and explicitly indeterminate outcomes. The caller must serialize access and keep
the host offline for non-success; recovery requires independent verification of
the intended credential, durable offline selection and fresh approval for later
activation. `WindowsProviderAccountSetup` brings the existing browser/listener
staging and create-only commit together for the typed service;
its caller owns the redirect-disabled HTTP client and must serialize use. ChatGPT
preparation may create a local host-identity file before authorization.
`WindowsProviderCredentialRemoval` is used by the typed service; it
requires a caller-enforced offline transition before removing the active provider.
OpenRouter local removal does not revoke the remote key; ChatGPT sign-out clears
tokens and the Windows removal service then attempts to delete the cleared file
under the refresh lock, refusing to delete nonempty credentials. Revocation and
local deletion outcomes remain separate; cleanup failure can leave a cleared file
that blocks create-only login. Failures may leave either outcome unconfirmed.

**Tests:** `dotnet run --project tests/ChatGptStagingChecks` checks verified
synthetic JWT exchange, invalid keys, pre-cancellation, cancellation during key
retrieval and omission of tokens from public JSON serialization. The exact race
after verification has no dedicated deterministic check. `dotnet run --project
tests/OpenRouterStagingChecks` checks synthetic loopback callback and mocked
exchange, invalid state, cancellation, timeout, disposal and listener reuse. These
are offline tests, not live provider compatibility or a security audit.
`dotnet run --project tests/StagedCredentialCommit.OfflineTests` exercises
`Staged credential offline checks passed.` using synthetic delegates and, on
Windows, create-only stores. `OPENROUTER-STAGED-STORE platform store commit
boundary passed` checks a synthetic interface store for no pre-commit write,
create-only failure, cancellation and single use. It does not establish macOS
Keychain behavior or multi-store recovery. The typed
service offers credential-only connection and a connected-without-model snapshot;
connection does not activate a composer, and first-model selection requires a
separate proposal and approval. A write-ahead marker blocks typed backend changes
after an indeterminate credential or configuration write, including after backend
restart. Legacy selection reads and writes reject a marker already present, but
this check is not a cross-process lease: older binaries and uncoordinated APIs
share credentials and can bypass or outlive it. Cross-entry-point enforcement is
a blocker. File contents are flushed but
directory-entry power-loss durability is not guaranteed; multiple processes
require external serialization. No independent verification or marker-clear
workflow exists. Do not use another entry point to bypass the block. The same
staging checks exercise synthetic success, cancellation and indeterminate commit.
`tests/TypedProviderSetupChecks` checks `CONNECTION credential only preserves active
and permits first model`, `CONNECTION existing account cannot be replaced`,
`CONNECTION first model requires approval`, `CONNECTION first model activation
commits exact model`, `CONNECTION ambiguous commit blocks retry`, `CONNECTION
pre-cancellation does not commit`, `CONNECTION staging excludes inquiry and
settings`, `CONNECTION late canceled staging disposes without commit`, and
`CONNECTION credential without model can be removed with confirmation`.
The same project checks `RECOVERY marker survives backend restart`, `RECOVERY
capabilities disabled`, `RECOVERY marker creation failure prevents credential
mutation`, and `RECOVERY unreadable marker fails closed on restart`.
`tests/SavedProviderBackendChecks` checks `SAVED failure survives restart` on
Windows. These checks do not simulate every crash point or establish power-loss
durability.
`tests/ProviderSettingsChecks` checks `SETTINGS recovery marker blocks legacy
selection` with a synthetic pre-existing marker; it does not prove race safety or
guard other entry points.
`dotnet run --project tests/SetupConfigurationCommit.OfflineTests` and `dotnet run
--project tests/ProviderCredentialRemoval.OfflineTests` respectively report
`Setup configuration offline checks passed.` and `Provider credential removal
offline checks passed.` They use injected synthetic operations and do not
exercise desktop integration, real revocation or live providers.

### HOST-LIVE — Approved saved-provider desktop startup
This path is enabled with the session lease described under PROVIDER-LEASE.
For live startup, the `src/Scryer.Desktop` host foundation accepts a source vault path or the
embedded package mode and snapshots the complete desktop provider configuration,
including both saved models and absent versus explicitly offline.
Invalid, unreadable or unsupported settings fail closed; an absent selection
starts offline after the optional legacy import offer. `--provider` is rejected
with replacement guidance. It reads the saved selection without treating it as
consent, rejects a mismatch, displays the source, selection, disclosure and cost
warning in a startup window, and requires button approval before compiling or
extracting. It displays the resulting
temporary package and disclosure and requires a second button approval before
starting. The backend checks the full configuration again under its lease; production
settings startup rejects a missing snapshot. No provider/model fallback is used. Startup makes no provider
request; later actions may refresh credentials, request the model catalog and
make multiple automatic provider calls. The host uses saved low-reasoning settings
when available and disables ChatGPT provisional streaming. Its window close disables
the window and waits for drain before disposing the provider client and temporary
package; drain does not cancel a blocked operation. Startup failure guidance is
provider-neutral and describes local-only offline use and independent recovery;
it does not diagnose the cause. This is not an access-control guarantee.
The public saved-ChatGPT host entry point also routes through the authoritative
desktop store; its production user-directory resolution has no direct synthetic
test. Older public selection-only host APIs do not receive an approval-time
full snapshot and therefore do not provide normal startup's full-configuration
recheck; callers requiring it must use `StartWithApprovedConfiguration`.

**New launch checks:** `experiments/RealSessionHost.OfflineTests` runs
`LegacyImportTests.Run`: synthetic approval, decline, dialog dismissal, no repeat
prompt, matching and differing intervening configurations, changed legacy selection,
recovery and competing leases, and `StartupLifecycleTests.SavedOfflineRechecksAsync`
checks that a changed offline selection stops before start. `tests/DurableProviderConfigurationChecks`
checks candidate reads, exact-model import, invalid legacy input, explicit offline
precedence, marker rejection, and simulated failures immediately before protected
import and decline writes with marker persistence after restart. These do not exercise
the native confirmation dialog, partial filesystem writes, production user directories
or live providers. `DESKTOP inactive model change rejected under lease`,
`DESKTOP absent snapshot differs from explicit offline` and `LIFECYCLE production
settings startup requires complete snapshot` check the final host boundary; lifecycle
snapshot checks also cover inactive-model changes before compilation and start.
`StartupFailureTests.Run` checks provider-neutral online, settings-enabled
offline and plain offline guidance without creating a window or testing rendering.
`WINDOW offline-settings-error` and `WINDOW openrouter-error` raise synthetic events
in the actual startup window and inspect its text property, not pixels or native input.

The explicit `--dev-compile` mode instead resolves `Contents` directly under
the launch working directory to an absolute path, displays that source before
approval, and fails without fallback if it is unavailable. It checks availability
again immediately before compilation; concurrent changes remain possible. Saved
selection checks and both approvals remain in force. No-argument production mode
instead extracts the embedded precompiled package after approval, checks SQLite
integrity and package readers, and requires separate package/session approval.
It never compiles or falls back to a vault. Extracted packages are owned temporary
plaintext files; normal lifecycle cleanup removes them, but forced termination
or deletion failures can leave them behind. This is not access control.

**Tests:** `dotnet run --project tests/DesktopHostChecks` checks `DESKTOP request
preserves the chosen package and exact model`, `DESKTOP disclosure identifies
selection, recipient, shared data, multiple calls and cost`, `DESKTOP startup
requires explicit approval`, `DESKTOP saved selection accepts exact approved
provider and model`, `DESKTOP saved selection rejects provider or exact model
mismatch`, `DESKTOP composer factory failure rejects startup`, `DESKTOP failed
startup disposes injected client without network or package deletion`, `DESKTOP
package startup failure disposes client and retains caller-owned package`,
`DESKTOP concurrent disposal waits for accepted inquiry`, `DESKTOP shutdown
rejects new inquiries`, and `DESKTOP concurrent and repeated disposal releases
client exactly once without network`. `dotnet run --project
experiments/RealSessionHost.OfflineTests` checks `LAUNCH declined consent never
opens backend`, `LAUNCH mismatched saved model stops before prompt`, `LAUNCH
only exact first YES opens fake backend`, `LAUNCH package denial never starts`
and `LAUNCH exact package YES starts callback`. It uses a fake backend and
synthetic package path, not real compilation. These launch checks reference
`src/Scryer.Desktop`; the compatibility experiment builds the same host source.
Additional checks `LAUNCH saved selection failure stops before approval and open`,
`LAUNCH unsupported provider stops before settings and open`, and `LAUNCH approved
exact request survives backend failure without fallback` exercise launcher failure
ordering and argument preservation with fake backends, not the Avalonia UI.
`BRIDGE missing corrupt unsupported disconnected and invalid selection fail closed`
uses a temporary synthetic selection store; `BRIDGE exact saved snapshot rechecked
before approval` checks snapshot construction and an intervening selection change.
The actual entry-point error window and its rendering have no dedicated test.
`DEV source is workspace Contents and decline never compiles` and `DEV missing
or disappeared source fails without fallback` use synthetic temporary directories
and a fake backend; they exercise resolution, decline, and the production
pre-compile missing-directory guard, not actual compilation or UI rendering.
Settings checks are snapshots, not locks against changes after the final check.
`BUNDLE saved selection creates distinct production request` checks the request
snapshot only. `dotnet run --project tests/BundledPreparationChecks` checks
`BundledMissingFailsClosed`, `BundledCorruptFailsAndCleansUp`,
`BundledIncompleteCatalogFailsAndCleansUp`, and
`BundledValidLeaseTransfersAndCleansUp` using synthetic files and an injected
extractor; it does not test actual resource extraction, GUI, or provider calls.
Bundled UI rendering and published single-file operation have no dedicated test.
No test proves real credential validity, live compatibility, actual grounding,
or disclosure safety.

### HOST-EXPLICIT-OFFLINE — Offline desktop startup
`--offline` chooses an embedded package and `--offline --dev-compile` chooses the
development source without loading saved provider selection. Both retain the two
separate source/package approvals and start a session with no composer; there is
no provider fallback or settings mutation. Model-dependent actions are unavailable.
The session still loads a local package; offline is not an OS network sandbox.

**Tests:** `DESKTOP offline startup requires package approval` and `DESKTOP
offline host accepts local record search without provider configuration` in
`tests/DesktopHostChecks`; `LIFECYCLE offline starts without saved selection after
approvals` in `experiments/RealSessionHost.OfflineTests`, including rejection of
the retired settings flag. These use synthetic local
packages or fake lifecycle backends, not native UI interaction or a live provider.

### HOST-STARTUP — Asynchronous startup foundation
An independent desktop lifecycle accepts one immutable source and exact provider
and model. It verifies the saved selection on preparation, again after compile
approval and again after package approval, failing closed on mismatch without
fallback. False approval performs no corresponding work. The production adapter
runs synchronous compilation on a worker; startup does not contact the provider.
The caller must display the source, selection, package and disclosures before
passing approval. Compiled-package details are a snapshot, not ownership.
Disposal refuses subsequent stages, waits for in-flight startup work, then releases
the session before the package. Compilation is not cancellable and can delay
disposal indefinitely. A successful session and package transfer together exactly
once; the recipient owns their eventual disposal. Forced termination can leave
temporary files. If package creation throws before returning a lease, the
compiler attempts to remove its reserved partial package as described under
HOST-02/03; lifecycle cleanup only owns successfully returned resources. The
desktop startup window uses this lifecycle and waits for cleanup on close.

**Tests:** `dotnet run --project experiments/RealSessionHost.OfflineTests`:
`LIFECYCLE mismatch stops before compile`, `LIFECYCLE declined compile never
invokes backend`, `LIFECYCLE declined start releases package`, `LIFECYCLE
session transfer owns both resources once`, and `LIFECYCLE dispose waits for
compile and releases package`; `LIFECYCLE changed provider or model before compile
rechecks without fallback`, `LIFECYCLE changed provider or model before start
rechecks and cleans up`, `LIFECYCLE compile failure is terminal without fallback`,
`LIFECYCLE start failure releases package without fallback`, and `LIFECYCLE
concurrent and repeated disposal releases untransferred resources once`,
`LIFECYCLE close during start prevents handoff and releases resources`, and
`LIFECYCLE ordering and handoff boundaries`.
`tests/DesktopWindowChecks` runs the actual Avalonia startup window with a
synthetic backend, injected session window and shutdown callback. Run each with
`dotnet run --project tests/DesktopWindowChecks -- <scenario>`:
`WINDOW mismatch`, `WINDOW decline`, `WINDOW decline-package`, `WINDOW close-compile`,
`WINDOW close-start`, `WINDOW handoff`, `WINDOW handoff-failure`, `WINDOW
offline-settings`, and `WINDOW offline-plain`. The offline scenarios check their
respective disclosure text and both startup approvals with a synthetic backend;
`WINDOW offline-settings` checks the named settings capabilities, separate
provider network authorization, ChatGPT refresh recovery risk and activation
and removal approval wording.
They raise button click events and
call `Close` on the UI thread, checking disclosure properties, approval ordering,
gated cleanup and ownership handoff. They require a usable desktop session.
They do not test native input, rendered pixels, actual compilation, the production
session view or actual application shutdown, credential validity, provider
compatibility, grounding or disclosure safety.

### HOST-PREVIEW — Isolated synthetic startup review
`experiments/StartupPreview` independently constructs the actual startup window
with a fixed in-memory backend, synthetic package placeholder and existing
scripted session; it has no live-backend fallback. A persistent startup banner
and window titles identify the preview, and the production disclosure text
describes operations not performed by this fixture. The placeholder is not a
compiled package. It reads no vault, settings or credentials and makes no
provider or network calls; this is not an OS sandbox. Package restore may use
configured network sources unless explicitly disabled.

**Test:** `dotnet run --no-restore --project experiments/StartupPreview -- --check`
checks `PREVIEW factory uses synthetic backend, package and session`, including
approval ordering and package disposal through the lifecycle. The actual window's
synthetic event and handoff checks are listed under HOST-STARTUP; they do not
use this factory. Neither proves native input, rendered text or live behavior.

### HOST-OFFLINE — Explicit testing host and fail-closed live creation
`HostedInquirySession.CreateOfflineForTesting` uses an explicitly supplied
package lease and trusted fixture with the shared package workflow and catalog;
it does not discover a vault or select a provider. Following argument validation
the host owns the lease and optional fixture resource, including on startup
failure. Concurrent `DisposeAsync` calls share shutdown: new actions are refused,
the accepted action drains, and owned resources are released once. A fixture is
arbitrary trusted executable code, not an enforced offline sandbox. Built-in
live composers and the mutable `SelectedComposer` wrapper are rejected as
fixtures; this does not prove an arbitrary fixture cannot use the network.
`CreateLive()` always throws before
creating a session. Provider/model choice, disclosure and live consent are not
implemented by this host. UI close and cancellation policy remain undecided.

**Tests:** `dotnet run --project tests/HostedSessionChecks`: `HOSTED package
action reaches scripted composer`, `HOSTED concurrent disposal waits for
in-flight action`, `HOSTED shutdown refuses new actions`, `HOSTED scripted action
completes`, `HOSTED owned resources released once after drain`, `HOSTED host
session projects answer`, `HOSTED startup failure releases transferred resources`,
`HOSTED invalid fixture retains caller ownership`, `HOSTED known live provider
rejected before ownership transfer`, and `HOSTED live creation fails
closed`. These synthetic offline checks do not prove arbitrary fixture isolation,
live provider compatibility, consent UX, disclosure safety or model grounding.

### HOST-VIEW — Synthetic package session in the experimental window
`experiments/PackageSessionProbe` composes the existing probe view with the
offline hosted session, a temporary synthetic compiled package and a scripted
composer. Its optional process check waits for the view's applied revision
property after a successful action and an error, then closes with an action
gated and observes drain before disposal. It does not exercise controls or
establish rendered text, pixels, production close behavior or live operation.
It requires a usable desktop session. Avalonia 12.2.2 resolves
`Tmds.DBus.Protocol` 0.94.1; the production host pins that same version.
The published GHSA-xrw6-gwf8-vvr9 advisory lists 0.92.0 as patched.
Avalonia and Tmds.DBus.Protocol package metadata declare MIT licenses; this is
not a complete transitive license or distribution review. A NuGet vulnerable
package query for the desktop host reported no advisories from its configured
source at this checkpoint, not a guarantee of release safety.

**Test:** Build `experiments/PackageSessionProbe`, then run `python -B -m
unittest discover -s experiments/PackageSessionProbe -p "test_*.py"`:
`test_offline_host` and `test_startup_failure_releases_host`. They check process
checkpoints, view revision agreement and injected post-construction startup cleanup,
not visual or provider quality.
The tests passed after the 12.2.2 upgrade in a Windows desktop session. The
`tests/DesktopWindowChecks` scenarios `offline-plain`, `offline-settings`,
`decline`, `decline-package`, `mismatch`, `offline-settings-error`,
`openrouter-error`, and `handoff-failure` also passed with synthetic backends.
The offline-settings fixture now supplies a matching offline saved selection;
its earlier mismatched fixture timed out at approval. These checks exercise
programmatic window actions, not visual appearance or actual pointer input.

### EDITORIAL-STREAM-PROBE — Synthetic Avalonia incremental editorial fixture
`experiments/AvaloniaProbe --editorial-stream-probe` attaches the actual
`SessionWindow` to a `RunningInquirySession` using a fixed in-memory source and
an `IIncrementalEditorialGeneration` fixture. The fixture waits for explicit
terminal `release` commands before each of two cumulative provisional callbacks,
then waits for `accept` before returning the final proposal for session
validation. It is clearly titled as an experimental offline probe; it loads no
vault, settings or credentials and has no provider/network path. It is trusted
fixture code, not an OS sandbox. This does not settle product UX.

**Test:** `--editorial-stream-check` checks the fixture emits two cumulative
updates before returning its final proposal. It does not exercise the view,
applied-revision timing, native input or pixels. Interactive launch and
instructions are in `experiments/AvaloniaProbe/README.md`. No live provider,
vault, credentials or network is used.

### HOST-SHARED — Package workflow and host drain
`PackageWorkflow.CreateShell` shares the CLI's package-backed search, graph,
record and composition wiring with an in-process host. The caller owns the
package, record session, composer, output and provider resources. The factory
does not validate the package eagerly, choose a provider or establish consent.
`RunningInquirySession.DrainAsync` permanently refuses new actions and choices
and waits until any accepted shell action has stopped using those resources.
The host must await drain before disposal; drain neither cancels the action nor
disposes resources or detaches views. A blocked action can block drain indefinitely.
UI close and cancellation behavior remain undecided.

**Tests:** `dotnet run --project tests/SharedWorkflowChecks` checks `SHARED package
search reaches selector`, `SHARED selected package evidence reaches synthesis and
output`, `SHARED timing callback is wired`, `SHARED session inquiry accepted`,
`SHARED package workflow projects session response`, `SHARED record session is
wired to shell`, `SHARED opened record is searchable through workflow`, `SHARED
owned package supports a session`, `SHARED drained host disposes owned package
only`, `SHARED missing package action completes`, and `SHARED missing package
reports error before composer`.
`dotnet run --project tests/InquiryDrainChecks` checks `DRAIN Idle drain must
reject commands.`, `DRAIN Drain must reject record selections.`, `DRAIN Drain
must reject related selections.`, `DRAIN Drain must wait for the active shell
call.`, `DRAIN The unsupported synthetic lookup should fault its command, not
drain.`, `DRAIN Drain must wait for the final Ready publication.`, `DRAIN Resource
must remain alive while the shell is using it.`, `DRAIN The host should be able
to dispose after drain.`, and `DRAIN Synthetic action should succeed.` Repeated
drain is exercised by awaiting both active drain tasks. Final-projection
exceptions have no dedicated check. These checks are offline and do not establish live provider
compatibility, grounding, disclosure safety, or desktop close behavior.

### SYNTHETIC-DRIVER — Offline typed checkpoints
The independent `experiments/SyntheticSessionDriver` process exposes a fixed
in-memory session via line commands and JSON snapshots. A gated synthetic lookup
holds a provisional response until released; record search and keyless selection
use the actual session contract. It does not host a view, access a vault or contact
a provider. It is development tooling, not an access boundary or product API.
The synthetic record body contains 32 numbered test paragraphs; the named
lifecycle check asserts the exact full body after selection. Overflow and scrolling
depend on the view and are not established by that process check.
The optional Avalonia probe `--scenario` mode attaches the same scenario's
session to the view. Checkpoints report engine snapshots after window opening,
not rendering completion or visual correctness; scripted input bypasses controls.

**Tests:** After building the driver, run `python -B -m unittest discover -s
experiments/SyntheticSessionDriver -p "test_*.py"`: `test_named_checkpoints_and_record_lifecycle`
and `test_invalid_sequence_recovers`. These are offline process checks, not visual
or live provider evaluation. `test_window_host_shared_scenario_checkpoints` in
`experiments/AvaloniaProbe/test_window_host.py` additionally requires a desktop
session and checks host process reports, not pixels or input controls.

### SYNTHETIC-CAPTURE — In-process probe visual rasterization
Only the synthetic Avalonia host exposes `capture`: it targets its own
visible main scenario window visual, checks its exact probe type, waits for
`SessionWindow.AppliedRevision`, and validates `IsInputEmpty` and the session
revision on the UI thread before and after layout and rasterization. The
view must report its revision only after applying the whole snapshot. These
checks do not lock out concurrent session changes throughout file writing.
The host also accepts `capture Phosphor` and `capture Amber`, selects through
the view's debug picker, and checks the selected theme on the UI thread around
layout and rasterization. Revision/theme-suffixed files cannot overwrite one
another. Theme changes can rebuild the view; matching revisions do not establish
matching scroll position, open document or other view-local state.
PNGs go to a fresh directory under the approved local
OpenCode temp directory without overwriting. It does not read screen pixels,
capture native window decorations, or establish on-screen fidelity; the
property agreement is experimental. User-entered data must not be put in the
fixture window. Stale-session and nonempty-input rejection have **no dedicated
automated test**.

**Test:** `test_synthetic_capture_revisions_and_no_overwrite` in
`experiments/AvaloniaProbe/test_capture.py` checks five reported revisions,
output path, PNG headers/dimensions, different file bytes and refusal to
overwrite, with a desktop session. It does not inspect rendered text or prove
capture isolation against arbitrary future view changes. Property update timing
and stale-session/nonempty-input failure are not directly tested by this check.
`test_theme_pair_and_invalid_or_duplicate_theme` checks both themes at one
revision, distinct PNG bytes, invalid theme rejection and no overwrite, not
palette correctness or identical view-local state.

### UI-01 — Distinct interactive presentation
The interactive boot is bounded by box-drawing lines, the input prompt uses
`>`, command and workflow headings use brackets, and ordinary workflow traces
use an indented bullet. Generated responses are unprefixed and separated by
blank lines. Presentation does not change command or workflow decisions.
Unicode rendering depends on the terminal.
The desktop debug action selector offers Scour and Editorial, not legacy inquiry
modes. This selector's native interaction and its exact options are untested;
the existing frontend boundary checks do not exercise the native control.

**Tests:** `UI workflow labels and trace differ from input prompt`;
`HOST-01 interactive host routes explicit commands and stops at exit`;
`shell presents reached lookup stages in order with trace details`.
Boot framing and response spacing have no dedicated direct test.

### CMD-01 — Explicit commands bypass semantic parsing
In the retained legacy shell mode, recognized commands execute through the dispatcher without a model parse.
Invalid explicit options are not reinterpreted as natural language.
Without an opt-in parser, other nonempty input is a literal scry inquiry; it
cannot inject scry options.

**Tests:** `direct help bypasses parser`; `invalid explicit option is not
reinterpreted`; `default input is a scry without parsing`; `default inquiry
cannot become a scry option`; `default inquiry preserves quotation marks`;
`default routing rejects invalid explicit scry options`; `default routing rejects
invalid explicit speculation options`;
`default routing preserves explicit exit`;
`HOST-01 interactive host routes explicit commands and stops at exit`.

### CMD-02 — Model proposals are validated before dispatch
Inferred commands are traced and run through the public dispatcher; an
indeterminate proposal returns control. Only the public `help`, `scry` and
`speculate` operations are accepted from the parser.

**Tests:** `inferred command is nested`; `provider proposal runs through
dispatcher`; `indeterminate input returns control`. The allowlist rejection
itself has **no dedicated direct test**.

### CMD-03 — Scry dispatch validates the inquiry
`scry` requires an inquiry. Retired explicit `--deep`, `--edge-walk`,
`--select-starts` and `--one-call` options are rejected; they cannot select a different workflow.
Literal and inferred inquiries remain data.

**Tests:** `lookup receives validated inquiry`; `invalid explicit option is not
reinterpreted`; `START-11 explicit scry rejects retired option --deep`;
`START-11 explicit scry rejects retired option --edge-walk`;
`START-11 explicit scry rejects retired option --select-starts`;
`START-13 explicit scry rejects trailing retired option --deep`;
`START-13 explicit scry rejects trailing retired option --edge-walk`;
`START-13 explicit scry rejects trailing retired option --select-starts`;
`START-14 explicit scry rejects unknown trailing option`. See the
explicit, literal and inferred checks under START-01.
Missing-inquiry handling has **no dedicated test**.

**Tests:** `RETIRED explicit leading and trailing flags bypass parser search and
providers`; `RETIRED help omits retired flags`; `RETIRED quoted scry flag
remains data`; `RETIRED quoted speculation flag remains data and recovers`;
`RETIRED quoted apocrypha flag remains data`; `RETIRED default routing preserves
literal inquiry`; `RETIRED inferred scry remains data`; `RETIRED inferred
speculation remains data`.

### CMD-04 — Speculation uses recent exchanges and evidence
The experimental command has a visible mode heading; it uses the user's optional
`--start-label` inline opening, and sends recent exchanges and deduplicated
projected evidence from validated scrys and recently read records in the ten-command window to the selected composer
by default. `--past-searches` and `--new-search` are retired and rejected.
An undirected request requires a previous exchange and uses
its query; successful creative exchanges retain that effective query for later
commands. This also applies to automatic invocations.
Factual composition also receives recent history, but treats it as non-evidence by
instruction; see SW-03. The speculation prompt requests hypothetical inferences
and instructs the model not to treat prior hypotheses as fact; semantic compliance
is not guaranteed.
The heading does not guarantee that the content itself is hypothetical.

**Tests:** `speculation uses recent inquiry with an explicit heading`; `directed
speculation receives prior speculation`; `speculation requires active inquiry`;
`speculation without question uses history without searching`; `directed
speculation searches and projects evidence` (internal API); `past evidence can be supplied
without a new search`; `speculation rejects retired new search`;
`speculation defaults to recent scry evidence without new search`;
`speculation deduplicates identical past evidence`; `retired past-searches
option is rejected`; `SESSION speculation uses evidence from the shared command window`;
`SESSION evidence expires with its command despite creative exchanges and failed scries`;
`new search is retired without a query`; `unknown speculation options are rejected`; `inferred
speculation preserves original question and receives past evidence`; `custom
speculation opening shares the response line`; `missing speculation opening rejected`;
`SESSION questionless creative commands reuse latest query across modes`; `OpenRouter speculation sends
history and question`; `ChatGPT speculation request includes session history`.
`TwoCallChecks` checks `READ successful labeled speculation without key`,
`READ failed unoffered wrong key and unsafe excluded from speculation`,
`READ successful reread moves record to newest position`, and
`READ expires independently of accessed search state`.
Live speculation quality and history isolation in a full mixed session are
**untested**.

**Implementation notes:** Accumulated speculation evidence has no aggregate
size cap and can exceed provider context limits. Identical title, heading and
text items are deduplicated, but overlapping different excerpts are not. Failed
speculation is not recorded; there is no randomly selected opening.

### APO-01 — Explicit apocrypha uses creative session context
`apocrypha [question] [--start-label <label>]` bypasses semantic
parsing and shares speculation's command window, deduplication, validation and
failure recovery. Public `--new-search` is retired and rejected. Both explicit and
automatic invocation require the latest executed scry in that window to have
explicit validation, a `true` model sufficiency assessment and selected knowledge.
A later non-qualifying scry blocks the command; invalid syntax that does not
execute a lookup does not. Untyped legacy outcomes cannot establish validation.
The assessment is not proof of a confident claim or grounding.
Composition uses the latest scry's selected knowledge and up to three directly
related knowledge articles, whether previously selected or not. Incoming and
outgoing edges count, but not transitive edges; distinct neighbors exclude the
anchor paths and are chosen in ordinal local-path order. Fetched material is
invocation-only and does not enter later scry evidence. Record evidence is
excluded; the internal legacy fresh-search API also filters records. Identities and
edges remain local; missing or incomplete graph support and read failure stop
composition. Missing qualification stops before composition. User questions and
generated history may still mention records.
An undirected request requires prior history and reuses its latest query. Successful output is
recorded as `apocrypha`, not source evidence; a later factual scry can receive it
as history. It has a visible mode heading; automatic invocation is covered under
COLOR-02. The selected
provider receives `contract.md`, `entry-output.md` and `apocrypha.md`; no
provider fallback is introduced. An optional local intent parser cannot infer
this command. The built-in implementation caps each evidence text at 24,000
UTF-16 units and inquiry, opening, history and evidence together at 80,000,
excluding serialization and instructions. Text truncation is marked; truncation,
omission and excess neighbor counts are traced. Oversized history and inquiry,
or an unfit first latest-scry evidence item, stop before composition. Complete graph scans and full Markdown loads can exceed
these provider-context bounds. There is no general access policy.
Prompting and record kinds do not prove semantic separation from fact.

**Implementation notes:** SQLite loads each selected neighbor's complete
Markdown before truncation, and graph scans are not bounded by the three-neighbor
limit. Their performance and memory use are unmeasured.

**Tests:** `APO-01 explicit apocrypha bypasses parser and receives scry context`;
`APO-02 apocrypha history retains its distinct kind`; `APO-03 invalid apocrypha
options do not invoke composer`; `APO-04 undirected apocrypha requires a previous
exchange`; `APO-05 apocrypha combines deduplicated prior and new evidence`;
`APO-06 apocrypha rejects complete evidence reproduction`; `APO-07 provider
failure returns control`; `APO-08 later factual scry retrieves evidence without
apocrypha output`; `APO-09 disconnected apocrypha does not fall back`;
`PROMPT-01 OpenRouter apocrypha request assembles contract and task`;
`PROMPT-01 ChatGPT apocrypha request assembles contract and task`;
`apocrypha uses latest selection and full direct neighbors, not earlier or transitive sections`;
`apocrypha blocks after empty attempt`;
`apocrypha graph checks directional endpoints without requiring authored IDs`;
`apocrypha permits a real self-edge`;
`apocrypha graph errors fail safely before generation`;
`apocrypha empty prior evidence stops before fresh search and composer`;
`APO-01 typed outcome wrapper fetches full neighbor instead of prior section`;
`APO-INTEGRATION SQLite shell fetches full direct neighbors only at invocation`;
`APO-INTEGRATION provider request excludes paths relationships and retrieval metadata`;
`APO-INTEGRATION validated scry survives eight creative exchanges without fresh search`;
`APO-INTEGRATION SQLite reads one anchor edge set and two neighbor bodies`;
`APO-INTEGRATION SQLite automatic threshold uses session evidence and dispatch fetches neighbors`. These are
offline scripted or mocked checks, not live narrative quality or grounding.

**Tests:** `APO-GATE invalid syntax does not execute a scry`;
`APO-GATE anchor expires with ten-command window`;
`APO-GATE untyped legacy assessment cannot establish validation`;
`APO-GATE fresh search filters records before taking three knowledge hits`;
`APO-GATE mixed selected record never enters prior evidence`;
`AUTO-APO insufficient scry permits speculation but blocks apocrypha`;
`AUTO-APO neighbor bodies wait for successful roll and do not persist as speculation evidence`;
`APO-NEIGHBORS body read failure is private and explicit retry recovers`;
`APO-NEIGHBORS omission trace uses typed metadata not untrusted heading`.
The checks named `APO-GATE <outcome> blocks after non-scry and later qualifying scry
recovers` and `APO-GATE automatic <outcome> does not generate` cover `fail`,
`none`, `empty`, `unselected`, `reject`, `insufficient`, `unknown`, and `record`.
Run `dotnet run --project tests/ApocryphaNeighborChecks` for `NEIGHBORS incoming outgoing stable order
dedup and three reads`, `NEIGHBORS no path in projected title`, `NEIGHBORS graph
failure propagates`, `BUDGET marker surrogate and trace`, `BUDGET copy validation
uses source prefix`, `BUDGET aggregate omissions`, and `BUDGET fails rather than
composing without latest anchor`.

## Inquiry workflow and evidence

### EDITORIAL-CLI-TOPICS — Read-only topic labels

The explicit CLI editorial command resolves Oracle suggestions by exact local
source key and accepted citation handles by that response stage's projection.
It displays bounded, single-line titles and optional headings, not package
paths, bodies, IDs or graph scores. Missing, unsafe or ambiguous mappings are
reported as `Source unavailable`; duplicate titles remain distinct entries.
Labels are not evidence, unique identities or selectable follow-ups. Consent,
provider routing and validation are unchanged. Desktop projection and Oracle
selection are not implemented by this slice.

**Tests:** `tests/EditorialRunnerChecks` checks `editorial topic labels resolve
exact stage-local identities` and `CLI shows resolved editorial citations and
Oracle topics`, using synthetic graphs and a fake provider. These exercise
stage-local handle reuse, missing/duplicate/unsafe mappings, duplicate labels,
denied consent and CLI output; they do not prove live grounding, disclosure
safety, provider compatibility or frontend behavior.

### EDITORIAL-SYNTHETIC — Isolated packet-owned comparison
`experiments/EditorialTurn` is an offline Python spike with embedded fixtures,
not an application command. It neither imports production/provider wiring nor
reads canon or credentials. Injection is trusted executable test code, not a
network sandbox. Dowsing is a fixture map, not production retrieval. The only
approved starting policies are deterministic speculation, explicit true
apocrypha eligibility (missing is ineligible), and separate experimental history.
The detailed table, limits and continuation policy in its README are provisional.

Fixed Dowsing→Augury→Scry→Apocrypha→Speculate→Oracle stages record explicit
outcomes. Strict tri-state judgments distinguish unknown from false; skipped
scry has effective false without an assessment. Accepted responses survive later
failure. Any stage exception blocks subsequent generated stages, with no retry;
local Oracle may continue. Scripted safety/provider failures are operational
outcomes, not insufficient evidence. Recovery latches across turns; cancellation
discards late output and stops remaining work. Frozen packet snapshots include
the running turn; recent/chat/research views derive from a ten-packet window.
All terminal packets remain in memory, without a retention cap or persistence.

Source keys are package/article/section identities. Graph union retains turn/role
provenance, while filtering removes incident and ineligible-provenance edges.
Article relationships remain distinct from section membership and come only
from fixtures. Apocrypha eligibility is not a factual/navigation prohibition.
Chat/current response prefixes are never research evidence. Validated selections
remain research after composition failure (provisional). Projections bound body
count, text and aggregate context, retaining omissions/truncation; whole synthetic
bodies already reside in memory, so bounded package I/O is not established.
Oracle ranks at most five distinct adjacent non-core articles by core adjacency,
inverse full-fixture eligible-core degree, then stable identity, without generation.

**Verification:** `python -B -m unittest discover -s experiments/EditorialTurn -p
"test_*.py" -v` passed **25 tests** at this checkpoint. Named traces in
`test_editorial.py`:

- Stage/judgment/decision behavior:
  `test_fixed_order_skips_and_empty_evidence`,
  `test_unknown_is_not_false_and_skipped_has_no_assessment`,
  `test_deterministic_speculation_table`.
- Validation: `test_invalid_selection_and_judgments_fail_closed`,
  `test_invalid_responses_never_enter_chat`, `test_exact_source_copy_rejected`.
- Failure/cancellation/recovery:
  `test_accepted_output_survives_failure_and_next_turn`,
  `test_operational_failure_types_stop_generation_without_insufficiency`,
  `test_cancellation_discards_late_output_and_preserves_accepted`,
  `test_recovery_latches_and_blocks_follow_on_and_later_calls`.
- Packet/context boundaries:
  `test_packet_snapshots_are_immutable_and_running_is_authoritative`,
  `test_exact_recent_window_includes_current_and_keeps_terminal_packets`,
  `test_chat_prefix_and_direct_only_research`,
  `test_selection_from_failed_composition_remains_research_explicitly`.
- Graph/eligibility:
  `test_explicit_true_only_filters_before_connectivity_and_reads`,
  `test_apocrypha_permission_does_not_block_factual_or_oracle_use`,
  `test_graph_filter_removes_incident_and_ineligible_provenance_edges`,
  `test_invisible_nodes_never_offered_or_read`,
  `test_catalog_rejects_ambiguous_identity_and_semantic_section_edges`.
- Bounds: `test_projection_bounds_omissions_and_missing_sources`,
  `test_aggregate_context_budget_stops_before_call`.
- Oracle: `test_oracle_deduplicates_articles_parallel_edges_and_stable_ties`,
  `test_oracle_inverse_degree_uses_full_eligible_graph_and_distinct_core`,
  `test_oracle_top_five_bound`.
- Standalone isolation/repeatability:
  `test_demo_process_is_repeatable_and_rejects_external_inputs`.

The operational failure-type test failed for missing types before implementation;
no initial-runner red phase is claimed. `TwoCallChecks` and 526 `Scryer.Tests`
checks also passed with `--no-restore` (existing NU1903 warning).
These are offline checks, not grounding, retrieval relevance, semantic safety,
real metadata, provider compatibility or mixed-command integration evidence.
Compiler/catalog support is now available under EDITORIAL-METADATA below;
real-package workflow hookup remains deferred. The independent section flag in
this synthetic runner is not the article-frontmatter authoring schema.

### EDITORIAL-CORE — Isolated C# packet runner and package adapter

**NULL-READING boundary:** After Oracle has completed or normally skipped, only
an empty combined pool (`no_offers`) or validated empty selection
(`empty_selection`) invokes the selected provider. The request contains the
bounded current query, reason, recent prior conversation, recent cited
research display titles and the actual ordered Oracle display labels. Titles
and older conversation may be omitted to fit the context limit; all Oracle
labels must fit or the stage fails. It sends no current unselected bodies,
source identities, raw graph, ranking scores, question type or evidence state.
The response has text and empty citations, with no evidence-state field; normal
answer validation and provider health, selection, cancellation and recovery
guards apply. There is no retry or fallback. The user-supplied
`null_reading.md` prompt is embedded unchanged. Oracle labels and model output
are not evidence of grounding. `NULL-READING empty outcomes generate after Oracle`
and `NULL-READING context and separate failures` in `EditorialRunnerChecks`
exercise synthetic empty outcomes, actual labels, request shape, prompt,
separate provider/recovery/invalid-output failures and late cancellation.
The CLI, desktop and workflow tests exercise accepted provenance with synthetic
generators; these do not establish live provider compatibility, model quality,
secrecy or native rendering.

The ChatGPT and OpenRouter transport task allowlists include `null_reading`.
The Null Reading instructions explicitly require empty citations and the configured
response text limit; the portable schema itself allows string array items and
runtime validation still enforces empty citations and the UTF-16 limit. Prompt
instructions do not guarantee that a provider complies. The desktop stage text
does not expose the raw sanitized `invalid_proposal` reason; the current session
contract retains it. `tests/EditorialDesktopChecks` checks `mock ChatGPT repeated
no-fresh-result Null Reading`, the corresponding `mock OpenRouter` check, and
`mock provider receives each Null Reading once with bounded schema and
instructions` across two consecutive turns with synthetic prior research and
mocked streaming HTTP. `mock ChatGPT null errors fail separately without retry`
checks a fabricated citation, oversized answer and mocked HTTP 400. Before the
allowlist fix the ChatGPT repeated-turn check failed with `invalid_proposal`
before reaching mocked HTTP. This reproduces one possible cause of a reported
live failure; it does not establish the real failure reason or live schema
compatibility.

Working-tree workflow revision: Augury combines fresh offers with recent direct
sections, deduplicated by identity, fresh first; prior-only entries have no body
and at most `MaxItems` fresh entries receive previews. `MaxOffers` limits fresh
search, not the combined projection; aggregate text and serialized request bounds
still apply and can omit later history or reject a request. Reselection becomes current
turn evidence but only accepted citations become cross-turn direct research.
Selected questions have determinate or interpretive type; empty
selection has null type and evidence state none. Scry supplies weak, partial or
strong; Apocrypha requires partial or strong and the existing eligibility and
connectivity gates. Speculate uses current direct evidence for interpretive
non-none or determinate partial. Empty pool and empty selection request generated
Null Readings after Oracle; errors remain failures. `tests/EditorialWorkflowChecks`
covers synthetic reselection, history-only preview, more than 20 candidates,
overlap deduplication, the eight-preview boundary, policy table, wire parsing,
both Null Readings and provider failure. `EditorialRunnerChecks` (51),
`EditorialProtocolChecks` (10), `EditorialGuardChecks` (11),
`EditorialChatGptChecks` (13), `EditorialOpenRouterChecks` (10),
`EditorialPackageChecks` (15), `EditorialDesktopChecks`, and `DesktopHostChecks`
pass offline with synthetic sources or mocked HTTP. Live providers and vaults
remain unverified.

After validated Augury, exact `Selected` identities remain distinct from
`DirectEvidence`: selected sections first, followed by deduplicated same-article
structural context. The SQLite adapter determines heading ancestors in compiled
section order with the compiler's Markdown parser, including Setext headings,
and adds a nonblank preamble. Siblings and descendants are not included.
Sources without the optional context capability remain selection-only. Scry
and Speculate use these individually citable sections;
Apocrypha applies its existing permission and connectivity gates. Selected
sections are projected before added context for the current selection.
Projection limits may omit context or even selected sections, and record omissions.
Dowsing and Augury do not receive the expansion. Expanded material is sent to
providers where it fits and is not evidence that a response is grounded.

**Test:** `tests/EditorialPackageChecks` checks `PACKAGE heading context is
separate citable direct evidence` on a synthetic compiled package with shared
ancestors, duplicate headings, a Setext heading, siblings, all three downstream
stages and an item budget. This does not establish real-vault quality, provider
behavior or all malformed-package cases.

The research view derives direct sections from accepted Scry, Apocrypha and
Speculate citations resolved against their own stage projections. Uncited selected
sections and uncited structural context do not become direct research; cited
adjacent sections can. Graph adjacency is rebuilt around cited articles, with
turn/role provenance. Accepted citations contribute immediately, including to
same-turn Oracle, and remain after a later failure or cancellation. No citation
or rejected output adds no new core. The static opening's article seeds remain
the exception and follow the same recent-packet expiry. The packet's selection
graphs remain available as turn-local data and are not themselves the research
view. Null Reading research titles likewise use prior citations and opening seeds.
Citations establish scope, not support or factual truth.

Oracle excludes all articles directly cited in the recent packet window and
assigns each remaining adjacent article to the latest turn with a connected
directly cited article. Newer turns rank first, then the number of distinct
connections to that turn's core, the sum of inverse full-package distinct core
degrees, and ordinal article path. Each article appears at most once, with at
most five results; a turn without citations leaves earlier research eligible. Edges
are undirected for this purpose; duplicate relationships and self-links do not
increase degree. These are navigation heuristics, not relevance or factual claims.
The C# runner visits seven stages in order, records skip/failure reasons and keeps
immutable running/terminal packets as its history. Recent/chat/research views are
derived; response prefixes are context, not evidence. Deterministic policies and
bounded projections are separate from source and generation adapters. Article
permission gates apocrypha only. Accepted responses survive later failure;
recovery latches, cancellation discards late results, and neither retries
generation. Terminal packets remain in memory without a retention cap.

`SqliteEditorialSources` holds a caller-owned read-only transaction and
package-instance identity. It preserves article relationships, section membership,
direction and provenance separately. It loads full article Markdown and the
knowledge graph and section bodies for structural parsing at startup, and materializes
search matches before limiting them; only projected section-body resolution is bounded. Ordinary SQLite snapshot isolation does
not protect against hostile file replacement. Dispose the adapter after the
runner finishes; the runner does not own its adapters.

**Verification:** `dotnet run --project tests/EditorialRunnerChecks`
passes 54 named checks. Key traces:

- Order and judgments: `editorial stages execute in fixed order`,
  `NULL-READING empty outcomes generate after Oracle`,
  `NULL-READING context and separate failures`,
  `evidence states and invalid enum rejection`.
- Validation and budgets: `selection handles must be offered unique and bounded`,
  `answers reject invalid citations empty unsafe and copied bodies`,
  `context item and body budgets record omissions`.
- Packet/history: `multi-turn direct-only research separates history prefix and provenance`,
  `cited research uses stage-local accepted citations only`,
  `recent window includes exactly current plus nine previous turns`,
  `running and terminal snapshots remain immutable`,
  `failed composition retains no uncited research or rejected chat`.
- Rules: `speculation follows question type and evidence state`,
  `apocrypha filters article permissions and provenance edges`,
  `apocrypha requires partial or strong and fitting connected bodies`,
  `oracle uses distinct degree exact fractions ties and top five`, and
  `oracle prioritizes most recent cited research`. The latter exercises
  multi-turn ordering, shared neighbors, per-turn counts, older fill and an
  empty subsequent selection with synthetic sources.
- Recovery/cancellation: `provider safety adapter and recovery failures never retry`,
  `late answer cancellation preserves earlier accepted output`,
  `late selection and pre-cancelled turns accept no output`,
  `cancellation during resolution stops further source reads`,
  `recovery failure takes precedence over simultaneous cancellation`,
  `concurrent and reentrant runs are refused`.
- Input: `invalid source graph and search results fail closed`,
  `invalid queries and policies do not start turns`.

`dotnet run --no-restore --project tests/EditorialPackageChecks` passes 17 checks.
Named package traces include `PACKAGE compiler permissions and article scope`,
`PACKAGE search matches existing ranking and deterministic limits`,
`PACKAGE bounded resolution exact truncation and stale keys`,
`PACKAGE bounded Unicode and embedded NUL section text`,
`PACKAGE directed semantic edges membership and source provenance`,
`PACKAGE readonly file unchanged and caller disposal`,
`PACKAGE WAL writer cannot mix snapshot metadata graph search bodies`,
`PACKAGE multi-turn runner permission-gated apocrypha and direct research`, and
`PACKAGE packet graph filtering preserves direction and turn provenance`,
`PACKAGE Augury receives article aliases from fresh and prior sections`, and
`PACKAGE Augury aliases filter unsafe values and respect limits`.
Additional checks cover duplicate headings, missing/invalid packages and
malformed endpoint/section/provenance identities.

The historical synthetic `experiments/EditorialPackageDemo` four-turn demo has
not been reverified against this revised contract.
The cancellation-during-resolution regression was reported failing before its
fix; no general preimplementation red phase is claimed for the recovered core.
A synchronous source read already in progress cannot be interrupted.
The CLI and desktop session use the editorial runner and guarded adapters.
These focused checks do not prove relevance, model
grounding, real-vault eligibility consistency, performance or live provider safety.

### EDITORIAL-PROTOCOL — Provider-neutral structured boundary
`EditorialJsonProtocol` serializes only current query, explicitly labeled prior
conversation/current response prefix, and offered evidence handles/labels/text.
Augury alone also receives bounded article aliases, including for prior-only
candidates; they are untrusted and may be ambiguous. Alias text consumes the
aggregate input budget; individual aliases that do not fit are omitted.
Historical citations and local packet/source/graph/permission fields are not
serialized. Augury requires question type, null only for an empty selection;
Scry requires weak, partial or strong evidence state. Creative responses have
only text and citations.
Strict root-property validation rejects extras, duplicates and missing fields;
typed selection/answer validation is shared with the runner.

Supported generation stages have request-specific schemas. Parsers reject wrong
types, invalid/duplicate handles and unsafe/oversized/complete-copy responses,
with sanitized failure codes. Input text/count limits follow policy; raw response
JSON is capped at 65,536 UTF-16 units/depth 8 and serialized input at 131,072 units.
The wire schema uses only portable structural/enum keywords; item counts,
uniqueness and text-length limits remain enforced by application validation, not
optional provider-specific schema keywords. Instructions/schema lie outside the
input budget. No provider transport, model
selection, credentials, command routing or automatic logging is introduced.
See [editorial workflow](editorial-workflow.md) for the protocol overview.
The common editorial prompt and four model-stage prompts are embedded from
separate Markdown files. Runtime assembly supplies the matching stage and common
wording alongside fixed application-owned protocol instructions and the current
selection cap. Rebuild is required to incorporate prompt edits; existing
individual-command prompt resources are independent.

**Tests:** `dotnet run --no-restore --project tests/EditorialProtocolChecks`
 includes `PROTOCOL editorial markdown resources supply each stage` and:
`PROTOCOL request separates evidence history and response prefix`;
`PROTOCOL aliases are bounded Augury-only candidate data`;
`PROTOCOL schemas require exact fields and scoped handles`;
`PROTOCOL question type and evidence state`;
`PROTOCOL rejects ambiguous malformed or extra selection fields`;
`PROTOCOL Augury failures expose only bounded structural diagnostic categories`;
`PROTOCOL rejects invalid answers without retaining provider content`;
`PROTOCOL applies request and raw response bounds`;
`PROTOCOL handles empty selection and literal hostile text as data`;
`PROTOCOL enforces decoded answer and selection limits`.
The current eleven protocol checks and the focused suites listed under
`EDITORIAL-CORE` pass offline. Schema structure and prompts are tested locally,
not against a provider/schema engine; no live compatibility,
semantic grounding or prompt-injection resistance is established.

### EDITORIAL-GUARD — Selected generation boundary, fake providers only
`EditorialGuardedGeneration` requires an explicit selected-instance getter and a
health callback. It validates/serializes requests before consulting either, checks
health before and after awaited generation (including errors/cancellation), and
parses only after those checks. Missing selection fails without fallback.
Post-call replacement of the selected instance discards the reply; reference
identity is not validation of a mutable adapter's internal model configuration.

Any health-check exception fails closed as recovery. A provider-reported recovery
also latches; subsequent valid requests cannot call the provider even if the
health callback later succeeds. Recovery takes precedence over caller cancellation
and provider failures. Generic transport errors/unrequested cancellation map to
Provider; typed failures preserve their defined code. Caller cancellation discards
late responses. Failure exceptions retain neither raw provider details nor inner
exceptions, including cancellation messages. There is no retry, fallback or reset.

**Tests:** `dotnet run --no-restore --project tests/EditorialGuardChecks` passes:
`GUARD validates requests before selection or provider access`;
`GUARD absent selection fails without fallback`;
`GUARD checks health before and after awaited provider work`;
`GUARD health failures latch and block later calls`;
`GUARD post-call recovery overrides provider failure and cancellation`;
`GUARD discards results after selection replacement without fallback`;
`GUARD sanitizes errors validates output and never retries`;
`GUARD caller cancellation prevents calls and discards late results`;
`GUARD asynchronous failures and cancellation remain sanitized`;
`GUARD runner preserves accepted scry and latches recovery across turns`.
The original nine checks failed to compile for the missing interface before
implementation. The async-error/cancellation check was added afterward. The
eight protocol and 22 runner checks also pass; the application builds.

This is a tested injected boundary, not enforcement in existing host entry points.
No production settings, `SelectedComposer` bridge, lease, credential store or
transport is wired. The future host must keep the exact approved provider/model
immutable within each adapter and exclude switching/disposal for the entire turn,
not merely each request. It must supply the same policy as the runner and own the
lease/adapter lifetime. A no-op callback is possible in trusted injection and is
not proof of health; this layer does not acquire leases or sandbox adapters.
Noncooperative generation can delay cancellation. No live compatibility or full
legacy/package regression run is claimed for this slice.

### EDITORIAL-OPENROUTER — Explicit-model bounded transport, mocked HTTP
`OpenRouterEditorialProvider` is constructed with an explicit nonempty printable
key and exact model ID plus caller-owned `HttpClient`; construction does not make
a request or read credentials. It posts one nonstreaming completion to the fixed
OpenRouter chat-completions endpoint with required parameters, strict JSON schema,
and `allow_fallbacks=false`. It has no provider/model discovery, retries or
fallback calls in this adapter. The request carries only protocol instructions,
serialized narrow input and response schema. Caller owns client/provider lifetime.

Request/input JSON bounds are checked before sending; the response is read with
headers-first streaming, content-length precheck and a 524,288-byte read cap.
Non-success bodies are read only up to 16,384 bytes for allowlisted error
classification; provider text is never surfaced. The envelope must contain one assistant message,
one stop-completed choice and string structured content. Refusal/content filter is
Safety; truncation, tool calls, malformed/duplicate members, invalid content and
oversize are InvalidProposal; transport/status errors are Provider. No exception
or raw error response is retained in typed failures. Caller cancellation retains
only its token. Protocol/guard perform the final structured payload validation.

**Tests:** `dotnet run --no-restore --project tests/EditorialOpenRouterChecks`
passes seven named checks:
`OPENROUTER exact model schema endpoint and no fallback`;
`OPENROUTER all generated stages use protocol validation`;
`OPENROUTER bounded HTTP error diagnostics omit response text and never retry`;
`OPENROUTER rejects incomplete ambiguous and unsafe envelopes`;
`OPENROUTER bounds declared and streamed response bodies`;
`OPENROUTER cancellation and transport errors stay sanitized`;
`OPENROUTER invalid configuration and wire never send HTTP`.
All use injected in-memory `HttpMessageHandler`s; no socket/provider call or
credential access occurred. Guard (10), protocol (8), runner (22) checks and
application build also pass in this slice. Full package and legacy suites were
not rerun.

The provider does **not** own or configure the supplied `HttpClient` handler.
Automatic redirects, underlying handler retries, proxy behavior, timeout and
connection policies are not proven by these tests. Before production integration,
the host must supply a policy-reviewed client with explicit redirect/retry/timeout
behavior and keep exact approved provider/model configuration immutable for the
whole turn. OpenRouter model support for the requested strict schema dialect,
live compatibility, pricing, grounding and safety are unverified. No live request
was authorized or made.

### EDITORIAL-BINDING — Exact OpenRouter selection and owned transport
`OpenRouterEditorialBinding.Create` accepts an existing
`DurableProviderConfiguration`, an already-obtained key and mandatory host-health
callback. It rejects non-OpenRouter or absent model selections; no default model
is supplied. It captures the exact model in a provider and creates/owns an
`HttpClientHandler` with automatic redirects disabled. The client has infinite
outer timeout because transport has a cancellable 60-second deadline. Dispose is
idempotent; later valid requests fail closed through the guard. The key is not
exposed as a property. Construction does not call health, access credentials or
perform network I/O.

The durable configuration is **not proof of current user approval**, and the
callback is trusted host code, not a lease. Host integration must pass a freshly
approved exact snapshot, obtain the key through its approved credential flow,
and keep the host session lease and binding alive until turns drain. `Program`
and desktop are not wired. CLI's OpenRouter client allows redirects and is not
reused; this binding owns a distinct no-redirect client.

**Tests:** `dotnet run --no-restore --project tests/EditorialBindingChecks`:
`BIND exact saved provider/model captured without default`;
`BIND construction does not call health or provider`;
`BIND mismatched provider rejected before activity`;
`BIND disposal rejects generation and retains no alternate selection`.
All use synthetic config/key and local construction/disposal. Source configures
redirects off, but tests make no requests and do not observe network redirect
handling. Guard (10), protocol (8), runner (22), OpenRouter mocked HTTP (7) checks
and app build also pass. Package/full legacy suites were not rerun. No live
compatibility, credential access or user-approval claim is established.

### EDITORIAL-CHATGPT — Responses API adapter, bounded streaming
`ChatGptEditorialProvider` takes a caller-owned `HttpClient`, an already-refreshed
access token and an explicit model ID. It never refreshes, selects, discovers or
stores credentials. It posts to the Responses API with `store=false`, streaming
on and strict JSON schema. It buffers the byte-bounded SSE response internally
and returns structured output only after a completion event. Its optional transport
callback emits cumulative raw JSON, which the guarded generation layer does not
forward to player-facing output. Refusal events map to Safety; incomplete/malformed stream
failures and HTTP errors are sanitized. Request/response and deadline bounds
remain enforced. It performs no explicit retry or fallback.

**Tests:** `dotnet run --no-restore --project tests/EditorialChatGptChecks`
passes eleven checks, including `CHATGPT structured deltas stay buffered until final response is validated`:
`CHATGPT exact Responses API model uses buffered streaming and no storage`;
`CHATGPT stages parse through shared protocol`;
`CHATGPT rejects malformed, refusal, tool and incomplete stream events`;
`CHATGPT bounded HTTP error diagnostics omit response text and never retry`;
`CHATGPT unknown HTTP error envelopes classify safely and preserve a validated request reference`;
`CHATGPT unrecognized and non-JSON errors are categorized without exposing arbitrary fields`;
`CHATGPT unexpected error-envelope shapes receive fixed structural categories`;
`CHATGPT response bytes and structured content are bounded`;
`CHATGPT cancellation timeout and transport failures are sanitized`;
`CHATGPT invalid config and invalid request never send`.
All use fake credentials and an in-memory `HttpMessageHandler`; no OAuth, token
refresh, account catalog or live OpenAI call occurs. Current focused verification
reports 7 OpenRouter, 4 binding, 10 guard, 9 protocol and 25 runner checks and a
successful application build.

The mocked checks make no live calls. One user-authorized direct adapter smoke
test used a synthetic query/evidence pair with `gpt-5.6-luna`; the full
experimental Augury schema returned a completed structured response after
switching to SSE. This is one limited compatibility observation, not proof for
other models, stages, prompts, account states or Desktop.

This adapter is not by itself a ChatGPT binding. The CLI's
`CliChatGptEditorialProvider` uses the existing refresh and account-catalog
services before each protocol call while the session lease is held. Live API
schema/model compatibility and plan entitlement remain unverified; Desktop is
unchanged.

### EDITORIAL-CLI-OPTIN — Separately consented CLI packet turns
The interactive CLI routes ordinary input and `editorial_scry <question>` to the
packet workflow; `editorial_turn` remains an alias. Retired legacy command names
produce local guidance, while `scour` and `read` remain local. The CLI does not
use semantic parsing and rejects `--ollama-decision`. Other shell consumers retain
their existing routing. The CLI asks once per exact provider/model per session for
consent to send questions, bounded selected package excerpts and recent packet
chat. Denial sends nothing and grants no approval; subsequent turns to an
approved selection need no repeated prompt. The provider instance is bound for
the duration of each turn. If the provider/model identity differs from
the previous packet turn, a second confirmation is required before that chat
context is sent to the new target. The command uses the CLI's existing lease and
health checks, has no provider fallback/retry, and keeps packet history in memory
separate from ordinary session history.

**Tests:** `tests/Scryer.Tests` checks
`editorial_turn is explicit and bypasses semantic parsing`,
`editorial_turn rejects an empty question without invoking its handler`, and
`editorial_turn fails closed when host capability is absent`.
`tests/EditorialCliRoutingChecks` checks `plain input, editorial_scry, and
editorial_turn alias invoke editorial callback`, `editorial inquiries bypass
parser and legacy lookup`, `invalid editorial inquiries do not invoke callback`,
`missing editorial callback fails closed`, local record commands and numbered
selection, retired-command guidance, help, exit, and opt-in compatibility for
other shell consumers. `tests/Scryer.Tests` checks `CLI-07 retired Ollama option
is rejected before startup` and `CLI-05 editorial routing is wired into the
interactive host` (help and legacy-command guidance only).
`tests/EditorialRunnerChecks` checks
`CLI editorial session approval and confirmed context transfer`
using a synthetic source and fake JSON provider: denial sends no request, session
approval permits repeated calls, transfer denial sends no further call, and
confirmed transfer permits the next call. Binding across an uncoordinated
selection change during a CLI turn is untested. These do not test the production CLI provider
factory or live provider compatibility. The 25 runner checks and 529 legacy
`Scryer.Tests` checks pass; app build succeeds.

### EDITORIAL-SAFE-DIAGNOSTIC — Bounded failure categories without payload leakage
Provider failures and Augury invalid proposals may surface only fixed
application-authored diagnostic codes:
HTTP status plus allowlisted error-envelope/schema categories, timeout/transport,
ChatGPT credential/catalog category, or Augury structural categories for JSON,
root/field shape, handle-array shape/type/limit, judgments and selection scope.
For non-success HTTP responses, at most
16,384 bytes are read to classify the envelope; arbitrary provider strings,
response text, exception text, credentials and request content are never
included. A separately validated `req_` request ID may be retained for support
correlation. The runner preserves fixed provider and Augury-invalid-proposal
categories in stage outcomes and carries validated references only for provider
failures. No category contains response values or content.

**Tests:** `CHATGPT bounded HTTP error diagnostics omit response text and never retry`
and `OPENROUTER bounded HTTP error diagnostics omit response text and never retry`
exercise synthetic response envelopes and assert bounded reads and safe output.
`CHATGPT unknown HTTP error envelopes classify safely and preserve a validated
request reference`, `CHATGPT unrecognized and non-JSON errors are categorized
without exposing arbitrary fields`, and `CHATGPT unexpected error-envelope shapes
receive fixed structural categories` cover parameter category, unknown codes,
non-JSON/root/field/duplicate shapes and invalid-reference rejection.
`tests/EditorialRunnerChecks` check
`CLI editorial failures expose only safe provider codes and validated request references`
verifies provider code/reference propagation and fixed Augury judgment-category
output without raw proposal text. `PROTOCOL Augury failures expose only bounded
structural diagnostic categories` checks parser categories over synthetic payloads.
These are synthetic checks, not evidence of live compatibility.
Earlier user-authorized live attempts used only synthetic input and the selected
`gpt-5.6-luna` model. The nonstreaming request returned
`chatgpt_http_400_error_missing_field`: the bounded body was a JSON object with
no top-level `error` field. No validated request ID was present. This identifies
an unexpected error-envelope shape, not the provider's exact rejection reason.
A controlled same-model synthetic A/B accepted the existing selector request;
the experimental input/instructions also succeeded with the old streaming
envelope and minimal selector schema. Holding those inputs/schema/format fixed,
changing only `stream` from true to false reproduced HTTP 400; omitting `stream`
also reproduced HTTP 400. Low-reasoning was confirmed false for the comparisons.
After the adapter switched to buffered SSE with no provisional output, direct
synthetic Augury calls with the full experimental schema succeeded, including a
recent diagnostic call that accepted an empty selection and nullable judgments.
The reported user's invalid proposal was not reproduced by synthetic input. A
later user-provided session log showed three completed turns with Augury and Scry
succeeding; it does not identify the earlier invalid-proposal cause or prove the
prompt cap fixed it. Streaming compatibility and proposal diagnostics remain
limited observations, not a general provider contract.

### EDITORIAL-CONTEXT-TRANSFER — Explicit consent across provider/model changes
Editorial packets record the non-secret provider/model identity used for each
turn. Before a new turn, the runner compares the current identity with the last
packet's identity. If the target changed, including switching from an unbound
adapter, the runner rejects the turn before creating a packet or invoking a
provider unless the host supplies explicit `confirmContextTransfer=true`.
Confirmation is recorded in the packet with the prior identities represented in
the current recent window. A stable target needs no repeated confirmation after
the transition. An unnecessary confirmation is rejected. No credential or
endpoint is part of the identity.

This core contract does not display or collect consent. CLI must present
the provider/model change and that prior packet chat context will be sent to the
new target, then pass the confirmation. Desktop has no such flow. A selected
provider that cannot report a stable identity is not a proof of same-provider
continuity.

**Test:** `tests/EditorialRunnerChecks` check
`provider/model changes require explicit packet-context transfer confirmation`
passes. It verifies rejection before provider calls/packet creation, confirmation
recording, chat history transfer, second provider transition and unnecessary
confirmation rejection. The prior 22 runner checks also pass (25 total). This is
synthetic policy testing, not evidence of a rendered consent dialog or live
provider behavior.

### EDITORIAL-METADATA — Article permission without legacy gating
The compiler validates top-level article `apocrypha_allowed` with strict boolean
semantics matching the existing hidden-marker scalar convention: plain true
variants or an explicit boolean tag qualify; quoted strings/other tags, numbers,
null and collections do not. Scalar aliases follow the existing bounded compiler
rules. Invalid fields warn but preserve otherwise valid articles; malformed or
ambiguous frontmatter still quarantines the document.

`VaultDocument.Apocrypha` and `SqliteKnowledgePackage.ReadEditorialMetadata`
share the parser and expose Allowed/Denied/Missing/Invalid. The read-only catalog
preserves package-local source paths and authored/provisional IDs without merging
duplicate authored IDs. Records are outside this knowledge-article catalog.
Article scope/top-level boolean form were verified by reading the accessible author
guide and an article header only; no canon was edited or compiled. No section
override, directory/link inheritance or real-vault audit is claimed.

Original Markdown already carries the field through v5 packages, so no schema
bump, marker, migration or write-back is added. Compatible existing v5 packages
need no rebuild just for interpretation; absent metadata is Missing/ineligible.
Malformed retained metadata is Invalid/ineligible. Missing/broken catalogs and
non-v5 versions fail explicitly. Reading loads complete article Markdown; I/O
and parsing performance are unmeasured. This is a local metadata API for future
editorial integration, not enforcement in legacy creative/factual/Oracle commands
or an access-control guarantee.

**Tests:** `dotnet run --no-restore --project tests/EditorialMetadataChecks`:
`META compiler package roundtrip and article scope`,
`META strict booleans and invalid diagnostics`,
`META malformed documents remain quarantined`,
`META compatible v5 retained markdown needs no migration`,
`META missing unsupported and broken packages fail closed`.
The five checks were observed failing to compile for the missing API before
implementation, then passing with synthetic inputs. Roundtrip covers two sections,
duplicate authored IDs, provisional identity, hidden/record exclusion, read-only
bytes and factual search retention. Compatibility uses a minimal legacy-shaped
v5 documents table, not a whole legacy session or published bundle.
Regression verification also passed `TwoCallChecks`, 526 `Scryer.Tests` checks,
and all 25 Python editorial checks. Existing NU1903 and offline-host CS0162
warnings remain; this is not dependency-advisory remediation.
Live model grounding, full real-vault metadata consistency and performance remain
unverified.

### UNIFIED-SPIKE — Isolated mixed Markdown graph
`experiments/UnifiedMarkdown` uses embedded synthetic strings only; it does not
read a vault or change the application. Its provisional, deliberately narrow
parser treats `scryer_kind: record` as a record, missing kind as knowledge,
and `type` as ordinary metadata. It retains the body separately and exactly
as a string. A case-insensitive shared identity catalog resolves synthetic
structured sidecar-shaped associations across both kinds, rejecting invalid or
ambiguous identities and unresolved endpoints or sources. It does not parse
real YAML sidecars or establish a production format, access boundary, encryption,
provider behavior or narrative truth. Application compilation now classifies
record-marked Markdown separately as described under KB-01.

**Tests:** Run `python -B -m unittest discover -s experiments/UnifiedMarkdown -p
"test_*.py"`: `test_mixed_graph_and_metadata`, `test_exact_bodies`,
`test_invalid_metadata_fails_closed`,
`test_duplicate_cross_kind_and_missing_endpoints_or_sources`,
`test_invalid_sidecar_is_not_partially_compiled`, and
`test_command_rejects_external_inputs`. These synthetic checks test
only the isolated parser and in-memory graph.

### UNIFIED-CATALOG-CHECK — Synthetic real-compiler projection
`experiments/UnifiedMarkdown/CatalogCheck` creates and deletes only synthetic
temporary files, uses the application's YAML, Markdown and sidecar compiler,
and checks the application's in-memory record/knowledge split. It separately
constructs an experimental mixed graph independently of the production extension.
The check does not change runtime compilation, build a package or
invoke providers. Its mixed-graph source-heading resolution tests reference
validity only, not authorization or truth.

**Tests:** Run `dotnet run --project experiments/UnifiedMarkdown/CatalogCheck`:
`CATALOG production separation and independently constructed mixed experiment`,
`CATALOG invalid kinds identities and frontmatter rejected`,
`CATALOG record source heading validation`, and
`CATALOG unresolved sidecar rejected`. These use temporary synthetic files and
do not establish runtime access control or provider behavior.

### RECORD-CMD — Interactive scour and read
Newly compiled packages carry eligible Markdown records in a separate plaintext
catalog. Startup opens it for deterministic `scour` and `read` without a JSON
store. The catalog uses the v5 package plus a separate version-1 marker;
supported older packages without the catalog have no Markdown record store.
An incomplete catalog fails rather than falling back. The separate JSON runtime
store and `--records` are retired; startup rejects the option and uses only the
package catalog. Markdown records with unsupported protection-key metadata are omitted
with a warning; the compiler does not implement encryption for them.
Scour shows at most ten metadata-only descriptors in a numbered ID, title,
type and sender table and remembers offered IDs. A displayed row number on the
next input dispatches the same keyless read; any other input dismisses the menu,
and out-of-range numbers return an error. Explicit reads by previously offered ID
remain available. Terminal width and Unicode can affect alignment.
The application-owned `ScourDisplayPolicy` selects ordered descriptor columns and
a 1–100 row limit (defaults: ID, title, type, sender; ten rows). The limit is
applied before IDs are offered; columns do not change search or metadata validation.
Markdown bodies are searchable immediately. Read accepts an offered ID; its
optional `--decrypt` syntax remains, but production implements no decryption and
a key makes a plaintext read unavailable. It writes a valid payload without
adding characters or framing, and opens it only after terminal-safety validation.
LF and paired CRLF are accepted without normalization; bare carriage returns
are rejected. Invalid requests return control.
Open state is in memory only. The session log redacts read inputs, but can record
payload output; terminal echo and external capture are outside its control.
This is not a security guarantee.

**Implementation notes:** Shared store and search code resides in
`src/Scryer/ScourStore.cs`; the synthetic JSON checks compile it separately
with experimental code enabled. Production excludes JSON I/O and decryption.
`src/Scryer/ScourDisplayPolicy.cs` is code
configuration, not an interactive setting. Adding a new display metadata field
requires separate application and catalog work. Runtime search uses .NET
invariant lowercase rather than the Python experiment's Unicode casefold; see
the [store README](../experiments/ScourStore/README.md) for ranking details.

The experimental session API's typed scour projects the configured safe
metadata columns only, in display order, without opening a record or returning
its payload. `SESSION record search exposes only configured safe metadata`,
`SESSION invalid record search replaces prior result`, `SESSION no record
matches differs from invalid query`, and `SESSION unavailable record search is
explicit` in `TwoCallChecks` exercise synthetic result, omission, and failure
cases. `SESSION record payload retained once and choice consumed`, `SESSION
stale record choice rejected`, `SESSION stale record choice preserves newer
offer and invalid consumes it`, `SESSION invalid record choice expires menu`,
and `SESSION unsafe record body is not opened or projected` cover synthetic
keyless selection, display scrollback, stale/invalid selection and payload
validation. Explicit reads by ID and key-bearing reads are not projected.
Unsafe-metadata omission has no dedicated session-projection test.

`TRANSCRIPT structured record search follows its input`, `TRANSCRIPT past
search blocks persist while old choices expire`, and `TRANSCRIPT record
search precedes selected record without active choice` in `TwoCallChecks`
exercise a structured, ordered transcript result distinct from the ephemeral
current selection. The transcript retains the same safe displayed metadata,
not record bodies until opened; expired menu IDs cannot be used for selection.
Successful keyless record responses carry the originating session-local menu ID
and one-based row as structured `RecordSelection`, retained on reattachment.
Failed or interrupted responses have no such reference. The reference adds no
record identity or metadata and does not reactivate an expired menu.
`RECORD-LINK successful responses retain original menu and row across reattachment`
checks duplicate displayed rows from multiple searches; `SESSION unsafe record
body is not opened or projected` checks failure. These are offline session checks,
not frontend rendering checks. The Avalonia transcript presentation remains an experiment awaiting review.

A safe successful read additionally records a labeled primary source in the
ten-command recent-read view; a successful reread refreshes its position. Failed
reads do not add or refresh an entry. The recent view is separate from accessed
state, selected-scry evidence, oracle trail and apocrypha evidence. Two-call
augury may offer it, speculation receives it, and oracle can use it as a graph
anchor. Scry and speculation provider projections place record
evidence separately from knowledge.

**Tests:** `production record catalog exposes no JSON store loading or writing`,
`retired records option rejected before startup`, and
`retired records option rejected with populated catalog` in
`tests/ScourStoreChecks` exercise the runtime retirement boundary. The following
named checks exercise the isolated JSON experiment or plaintext shell fixtures,
not Markdown encryption: `encrypted body not plaintext on disk`, `open requires offered id`,
`prefix and hidden encrypted body`, `phrase`, `conjunction exclusion`,
`fields offer encrypted record`, `wrong key fails`, `decrypt and open`,
`opened body becomes searchable`, `session isolation`, `exact payload preserved`,
`cap and not offered`, `extension`, `authenticated metadata rejects tampering`,
`invalid syntax`, `ranking and deduplication`,
`unsafe metadata and inaccessible IDs rejected before offering`,
`unsafe disk metadata rejected before search or read`, `shell cannot read unoffered`,
`shell metadata only`, `shell exact payload output`, `unsafe payload rejected before open`,
`failed key is not echoed`, `disabled records do not leak key` in
`tests/ScourStoreChecks`. These are synthetic offline checks, not a security audit.
The same project checks `scour table numbers metadata without bodies`,
`scour number performs exact read`, `scour number preserves read safety`,
`scour invalid number returns control`, `scour menu expires after other input`,
and `new scour replaces numbered choices`. Blank dismissal has no dedicated test.
`scour policy controls columns order limit and offered IDs`, `scour policy selection
reads displayed row`, and `scour policy rejects invalid limits and columns` cover
the code-configured policy with synthetic records.
Additional checks in that project: `production catalog phrase conjunction exclusion and field filters`;
`production catalog ranking deduplicates terms and breaks ties by id`;
`production catalog cap offers only returned records`;
`production catalog offer and open state are session isolated`;
`production catalog rejects invalid search syntax`;
`production catalog rejects unsafe metadata and duplicate IDs`;
`vault invalid and protected records warn`;
`catalog requires offer and starts unopened`; `catalog exact authored metadata and body`;
`catalog unopened record excluded from dowsing candidates`;
`catalog opened record enters dowsing as primary source`;
`catalog preserves CRLF and leading blank lines`;
`shell displays catalog CRLF without added characters`;
`shell rejects bare carriage return before open`;
`catalog new session isolated`; `catalog record excluded from knowledge and graph`
(the knowledge-only graph);
`host loads packaged catalog and reads only offered record`;
`host compiles vault records and redacts read input`;
`catalog case-insensitive duplicate IDs fail closed`; `incomplete catalog fails closed`;
`legacy v5 does not infer records from knowledge`; and `legacy v1 catalog lookup returns none`
through `legacy v4 catalog lookup returns none`. These version checks do not test
full legacy-package startup. Embedded catalog loading in a
published executable has **no dedicated test**.
`TwoCallChecks` includes `READ exact plaintext output`, `READ augury selects recent
record on search miss`, `READ failed reread does not refresh ordering`,
`READ reread refreshes and deduplicates recency`, `READ separate sessions isolated`,
`READ alone is oracle graph evidence`, and `READ selected primary record reaches
graph resolver`. The last two check evidence passed to a graph callback, not the
mixed graph projection.
`READ recent views exclude selected scry and oracle trail` checks internal view
separation; it does not establish model behavior.

### RECORD-BOUNDARY — Opened primary sources and oracle projection
Opened records can be added to article search as separately marked primary
sources; both normal two-call and one-call selections preserve the local marker.
Record evidence text and trail are not added to oracle's graph evidence. Recent
conversation can independently contain record details or reproduced text. The mixed
graph projection can include record types and edges for unopened nodes and ID,
name and sender for opened nodes; paths are replaced by opaque record handles.
The user's query remains unchanged, including any record content the user enters.
These mechanical projections are not a general secrecy or model-quality guarantee.

**Implementation notes:** Article results precede opened-record matches in the
combined 50-result bound, which can exclude records. Selected record excerpts
can be sent to the provider and retained as scry evidence; the primary-source
label does not guarantee correct attribution or assessment.

**Tests:** `RECORD-SEARCH preserves ordinary results before opening`;
`RECORD-SEARCH opened source becomes a distinct potentially mistaken candidate`;
`RECORD-SEARCH factual instructions distinguish fallible primary sources` checks
the application-owned fixed instruction, not editable prompt prose;
`RECORD-ORACLE source marker survives selection and one-call`;
`RECORD-ORACLE record trail omits source title and heading`;
`RECORD-ORACLE record evidence is excluded from oracle previews`;
`RECORD-ORACLE explicit preserves user query while omitting record evidence`;
`RECORD-ORACLE automatic omits selected record evidence and path`.
`projection includes only opened payloads`, `projection session isolation`,
`related topics exclude primary records`, and `legacy oracle excludes primary record paths and interactive preview requires graph projection`
in `tests/ScourStoreChecks` check adjacent boundaries.
The internal `LocalSource` classification maps the existing record marker to
knowledge or record for local projection. These older boundary checks exercise
their fixtures and do not establish the mixed graph projection described below.

### SCOUR-01 — Isolated synthetic search comparison
`experiments/ScourPrototype` compares searchable synthetic plaintext bodies
with a simulated locked-body visibility policy; it implements no encryption,
vault access or product integration. Public fixture name/type/sender remain
searchable, and successfully opened bodies become searchable for that session.
Search returns metadata without snippets, ranked by the documented synthetic
exact/prefix and field precedence with ordinal ID ties, and capped at ten.
Multiword `type:` and `from:` filters accept quoted exact field values.
The standalone interactive display frames bodies and is not a byte-exact output
protocol. See the experiment README for exact query semantics and limitations.

**Tests:** `test_prefix_and_phrase`, `test_public_fields_and_extension`,
`test_locked_body_after_open_and_plain_comparison`,
`test_exact_body_empty_and_found_only`, `test_order_limit_and_no_pagination`,
`test_invalid_and_ambiguity`, `test_field_boundaries_unicode_and_exclusion`,
`test_crowded_metadata_outranks_body_and_cap_is_not_guarantee`,
`test_rank_specificity_field_precedence_and_stable_ties`,
`test_quoted_field_values_and_exclusions`,
`test_invalid_operator_and_quoted_field_syntax`,
`test_locked_body_does_not_affect_rank_or_exclusion_until_open`,
`test_invisible_body_cannot_break_a_public_tie`
in `experiments/ScourPrototype/test_scour.py`. These are offline synthetic
checks, not encryption, disclosure, live search quality or provider proof.

### RECORD-01 — Isolated synthetic record retrieval
The separate `experiments/RecordRetrieval` executable uses only built-in fixtures.
An exact ordinal handle finds at most one descriptor; duplicate handles or IDs
fail closed. Find and open are separate, optional fixture keys compare exactly,
and successful open state exists only in that session. Payloads are encoded as
UTF-8 without BOM, preserving LF and without added bytes. Unsafe controls,
format characters, line/paragraph separators, malformed UTF-16 and oversized
payloads are rejected before opening. Status is on stderr and payload bytes alone
on stdout. This experiment does not integrate with search, oracle, providers,
vaults or existing sessions; post-open eligibility and real disclosure boundaries
are not implemented. Terminal rendering and external input capture are not controlled.

**Tests:** `RECORD find and open are distinct`; `RECORD exact UTF-8 bytes and session reset`;
`RECORD ambiguity and key failure recover`; `RECORD exact handle matching and invalid input`;
`RECORD unsafe payload rejected` (multiple cases); `RECORD duplicate identity fails closed`;
`RECORD standalone separates status and exact payload`, in
`tests/RecordRetrievalChecks`, run with `dotnet run --project tests/RecordRetrievalChecks`.
These offline synthetic checks do not establish confidentiality or product integration.

### GREETING-01 — Static greeting as interface context
The displayed static greeting is separately labeled as conversational interface
context, not source evidence, in two-call selector, factual synthesis and oracle
provider inputs. It is not a recorded exchange or validated evidence; dynamic
boot status is excluded. Offline selector preview includes the same field. This
fixed field is outside the existing context budgets. Search remains literal and
model interpretation and grounding are not guaranteed.

**Tests:** `GREETING selector labels static greeting separately from evidence`
in `TwoCallChecks`; `GREETING selector providers receive labeled interface context`;
`GREETING scry providers receive labeled interface context`;
`GREETING oracle providers receive labeled interface context`. These are offline
serialization and mocked provider checks, not live evaluation.

### CTX-01 — Distinct session context views
The session context owner exposes labeled views of recent investigation prompts,
told responses and locally selected validated-scry evidence. These and the oracle
trail use the last ten nonempty player-entered commands, including the current
command. Failed commands and help count; blank inputs do not. Automatic invocations
share their triggering command's slot. Entries retain ordering, kinds and local
provenance until task-specific projection. The window does not reset session-long
record access or color state and does not grant evidence status to responses.

**Tests:** `TwoCallChecks` checks `CTX-01 new context has independent empty views`,
`CTX-01 trail recording leaves exchange and evidence windows unchanged`,
`CTX-01 mixed prompts and told responses retain
pairing and order`, `CTX-01 evidence batches retain command window and local
provenance`, `CTX automatic exchanges and evidence share one of ten turns`,
`CTX eviction removes all projections and reports omitted trail`,
`CTX failure counts and expired inquiry is unavailable`, `CTX blank input does not
evict questionless inquiry`, and `CTX-01 selector preserves absent empty and
withheld context`.
The latter characterizes selector serialization; CMD-04, APO-01, SW-03 and FLAT-01 trace
the existing mixed-session, provenance, budget and provider-boundary checks.
These checks do not establish semantic grounding.

### CONVERSATION-01 — Composition conversation is not evidence
Scry synthesis, speculation, apocrypha and oracle send the retained exchanges as ordered
user/assistant messages to both providers, followed by a separate current-task
message containing evidence. User messages identify recorded effective inquiries,
which need not be literal typed text; assistant messages label response mode.
Multiple exchanges in a completed command turn are sections in one assistant
message, not invented repeated user messages. For an automatic creative or oracle call,
earlier sections of the current command appear in the current task as
`response_so_far`, not as a completed assistant turn. Changed effective inquiries remain labeled
on the relevant section. Existing window, field budgets, evidence
selection and selector projection are unchanged. Instructions explicitly mark
history as untrusted, not evidence. Oracle uses conversation for orientation,
not factual graph evidence, and fails before composition if the sum of history
kind, query and response fields exceeds 60,000 UTF-16 units. This separate limit
does not truncate the graph or query; serialization and instructions are excluded.
The saved ChatGPT adapter checks this limit before credential refresh or model
catalog requests. The default compatibility overload for legacy oracle composers
validates history and rejects nonempty history rather than silently discarding it;
empty history can still use the legacy method.
The first section reuses the preceding user message's effective inquiry instead
of serializing that budgeted field twice; later sections and current
`response_so_far` retain their own inquiry fields.
Message roles and instructions do not guarantee model compliance or provider
compatibility; serialized framing is outside existing character budgets.
The oracle budget also excludes the static greeting; graph serialization size
depends on its separately bounded fields. Live provider compatibility remains
unverified.

**Tests:** `CONVERSATION creative request separates ordered exchanges from current
task`; `CONVERSATION factual providers preserve ordered modes and automatic
grouping`; `CONVERSATION speculate providers preserve ordered modes and automatic
grouping`; `CONVERSATION apocrypha providers preserve ordered modes and automatic
grouping`; `CONVERSATION oracle request includes prior exchanges and current response as untrusted context`;
`CONVERSATION oracle OpenRouter preserves prior turn and current graph task`;
`CONVERSATION oracle ChatGPT preserves prior turn and current graph task`;
`CONVERSATION oracle OpenRouter automatic response is separate from graph`;
`CONVERSATION oracle ChatGPT automatic response is separate from graph` in
`Scryer.Tests`; `CONVERSATION explicit questionless command is a distinct effective inquiry turn`;
`CONVERSATION automatic sections belong to current response`;
`CONVERSATION automatic request sends current sections without fabricated turn`;
`CONVERSATION completed command has one assistant with three sections`; and
`CONVERSATION query projection does not duplicate budgeted first inquiry`;
`CONVERSATION turn provenance survives budgeting and stays outside
selector serialization`; `ORACLE-HISTORY explicit request includes earlier conversation but not local graph path`;
`ORACLE-HISTORY automatic request includes completed turns and triggering scry`;
`ORACLE-HISTORY failed oracle is not recorded and prior successful answer survives`;
`ORACLE-HISTORY ten-command window expires earlier exchanges`;
`ORACLE-HISTORY exact budget preserves history and graph`;
`ORACLE-HISTORY over budget fails before provider without graph truncation`;
`ORACLE-ADAPTER saved composer validates before credentials or HTTP`;
`ORACLE-ADAPTER saved fixture reaches mocked catalog when valid` (Windows only);
`ORACLE-ADAPTER legacy permits empty history`;
`ORACLE-ADAPTER legacy rejects nonempty history without invoking composer`;
`ORACLE-ADAPTER legacy validates oversized history before dispatch` in `TwoCallChecks`.
The direct budget checks use ChatGPT; OpenRouter applies the same validator but
has no dedicated over-budget provider test. Mocked requests are not live provider
or grounding tests.

### SW-02 — Search-entry failure returns before the workflow
A search adapter's entry-validation failure prevents search and composition.
Vault metadata warnings do not currently block package creation.

**Test:** `SW-02 search validation failure stops workflow`.

### SW-03 — Composition context is bounded
Default composition uses at most three provider-selected candidates plus their
available deduplicated introductions, and recent exchanges in the command
window. Previously selected evidence may be selected again, but unselected prior
evidence is not supplied to two-call synthesis. Reselected evidence is retained
again in the current command. The retained internal one-call adapter still
appends deduplicated prior evidence.
Generated history is explicitly not source evidence. Each evidence item is
capped at 24,000 UTF-16 characters; inquiry, history fields and evidence share
an 80,000-character budget, excluding serialization and instructions. History
kind, query and response are separately capped at 32, 2,000 and 3,000 characters;
history is additionally capped at 60,000 characters within the aggregate budget.
These bounds and prompt instructions do not prove grounding or an access policy.

**Tests:** `TwoCallChecks` checks introduction deduplication and truncated
evidence, `SESSION factual recent mixed history`, `SESSION factual evidence
contains selected current evidence`, `SESSION offers deduplicated prior
evidence without composing unselected items`, `SESSION factual aggregate budget includes history`, and
`SESSION factual prompt separates history`; `CTX many exchanges retain entries
while aggregate truncation is traced`; `CTX more than eight short exchanges do not
falsely report truncation`; `SW-07 SQLite scry composes from ranked bounded package evidence`.
Mixed-mode semantic isolation and live grounding remain untested.

### SW-04 — Composition uses the editorial research prompt
Scry synthesis uses the shared contract, factual instructions and structured
single-scry protocol. The selection request has separate instructions.

### PROMPT-01 — Shared composition instructions
OpenRouter and ChatGPT prepend `contract.md` to scry, speculation and apocrypha
text-composition requests. Scry receives the evidence-only grounding instruction;
scry does not offer edges. Speculation and apocrypha
receive the entry/evidence-ID output instruction, including a request not to place numeric
evidence IDs in the entry; scry also requires sufficiency. This is not
an enforced output guarantee. Speculation asks for hypothetical inferences and
instructs the model not to treat prior hypotheses as fact, but does not
explicitly prohibit invented factual premises or unsupported in-world attribution; nor
does it explicitly instruct it to acknowledge insufficient context or continue
a supplied opening. Semantic compliance is not guaranteed.
Inquiry, evidence, history, opening and offers are untrusted data. These are
prompt instructions, not enforced semantic guarantees. Intent parsers are
separate structured command requests, not text composition.

**Tests:** `PROMPT-01 OpenRouter speculate request assembles contract and task`;
`PROMPT-01 OpenRouter apocrypha request assembles contract and task`;
`PROMPT-01 ChatGPT speculate request assembles contract and task`;
`PROMPT-01 ChatGPT apocrypha request assembles contract and task`.
`TwoCallChecks` checks `PROMPT fixture file selection scry`, `oracle`, `speculate`,
`apocrypha` and `scry-edge-walk` with synthetic file contents. Provider checks
compare the assembled prefix with the selected files, without pinning their prose.
These checks establish assembly, not provider compliance or grounding. The separate edge-walk prompt checks exercise the retained legacy
adapter, not the interactive scry path.

### SW-05 — No-match and trace reflect actual execution
No candidates skips composition and reports no match in the experimental
corpus. Workflow trace does not include selected section text.

**Tests:** `F-07 K-13: no match does not invoke composition or claim
nonexistence`; `SW-05 no-match trace`; `SW-07 SQLite no-match skips composition`.

### SW-06 — Failure and response validation return safely
Provider failure returns control; empty, oversized or complete verbatim-section
responses are rejected. The provider adapter rejects fabricated evidence IDs.

**Implementation notes:** The entry limit is 3,000 UTF-16 characters.
Validation does not independently resolve subject or aspect, or apply a
confidence threshold. It does not guarantee semantic scope or confidentiality.

**Tests:** `SW-06 provider failure returns control`; `K-10: reject direct
complete evidence reproduction`; `V-17: fabricated evidence identifiers
rejected`. Empty/oversized rejection has **no dedicated test**. These checks do
not establish semantic grounding, prevent paraphrased leakage, or prove every
error path safe.

### SW-07 — SQLite retrieval is used by interactive scry
The application ranks package sections, allows selection of up to three
sections and adds available introductions. No-match does not invoke
the composer.

**Tests:** `SW-07 SQLite scry composes from ranked bounded package evidence`;
`SW-07 SQLite no-match skips composition`.

### SW-08 — Unavailable packages fail without composition
Missing or incompatible packages return an error and leave the shell usable.

**Tests:** `SW-08 missing package returns control without composition`;
`SW-08 incompatible package fails even for stopword-only inquiry`.

### SW-09 — Search is an application boundary
The workflow consumes ranked results through `IKnowledgeSearch`; application
assembly selects the storage adapter.

**Test:** `SW-09 workflow consumes knowledge search through an
implementation-independent contract`.

### AUTO-01 — No automatic depth or full-article substitution
Salience and repeated section matches do not select a profile or replace
selected sections with a full article. Interactive scry does not perform endpoint reads.

**Test:** `AUTO-01 repeated matches and high salience do not expand starting
evidence to full article`.

### EVID-01 — Model-facing evidence must be narrowly projected
The workflow projects search candidates into `CompositionEvidence` before
invoking the composer. Scry and speculation provider inputs group knowledge and
records separately, with IDs assigned in original order across both groups.
Augury similarly separates candidate groups with unique handles across them.
The projection contains title, heading and text and, for scry, optional aliases;
record IDs, source paths, links, frontmatter, scores and match reasons remain
outside the provider contract. Legacy adapters providing no source marker default
to knowledge; classification is not inferred from text. Apocrypha and oracle
retain their existing projections.

**Tests:** `EVID-01 default synthesis receives projected evidence and authored aliases`;
`EVID-01 serialized composition excludes retrieval-only metadata`;
`TYPED mixed one-call provider groups retain global IDs, history and no local provenance`;
`TYPED fresh speculation groups mixed search results through both providers`;
`TYPED speculation grouping does not add alias disclosure`;
`TYPED mixed fresh and recent two-call selection and synthesis (False)`;
`TYPED mixed fresh and recent two-call selection and synthesis (True)`;
`READ speculation projection places successful read in record group without handle or key`
in `TwoCallChecks`. The tests
cover the composition boundary and mocked provider request, not whether the
selected text or its title and heading are eligible for disclosure. No general
access policy is implemented.

## Knowledge compilation and search

### MERMAID-01 — Offline unified graph export
`--export-mermaid <package>` reads the versioned unified graph;
`--export-mermaid --vault <directory>` compiles the vault and uses its in-memory
unified graph without creating an intermediate package. Both make no provider
calls or package writes and emit one deterministic Mermaid flowchart on stdout.
The vault form writes compilation warnings to stderr; compilation failure emits
no graph and returns nonzero. It includes every
stored node (including isolated nodes) and directed predicate-labeled edge;
node identities are local generated identifiers and labels contain kind and
authored ID. Untrusted label syntax is encoded and control/format characters are
rendered visibly. Missing or incomplete extensions fail without legacy fallback
or partial graph output. This is not a complete vault inventory: compilation can
omit files and relationships. Time and provenance are not shown. IDs, record
existence and relationships are disclosed; no access filter is applied.

**Tests:** Run `dotnet run --project tests/MermaidExportChecks`: `MERMAID mixed
directed edges and isolated node`, `MERMAID deterministic read-only export`,
`MERMAID untrusted label cannot inject syntax or terminal controls`, `MERMAID
usage errors have no graph output`, `MERMAID missing package fails closed`,
`MERMAID incomplete extension fails closed`, and `MERMAID absent extension fails
without legacy fallback`; `MERMAID CLI vault export matches package and sends
warnings to stderr`; `MERMAID CLI vault export leaves no intermediate package or
vault changes`; `MERMAID CLI vault failure has no graph or temporary package`;
`MERMAID CLI compilation error has no graph or temporary package`; `MERMAID CLI
package export remains available`; and `MERMAID CLI vault usage fails closed`.
These are synthetic offline checks, not renderer or disclosure-safety guarantees.

### DISCOVERY-01 — Experimental article ranking weight
For each matched article, SQLite search parses `discoverability` from retained
Markdown frontmatter. Exact scalar digits 1–5 multiply the positive BM25 score by
`0.5 + value / 6`; absent, malformed or invalid values use neutral 3.
Compilation warns for invalid fields in otherwise parseable mappings without
dropping articles. Ranking occurs before the 50-result bound and applies to
content and metadata fallback; it neither generates matches nor enforces access.
Existing compatible packages are interpreted from retained Markdown. Parsing is
per matched article per search and its performance is unmeasured. Candidate
promotion and selection can change downstream ordering.

**Tests:** `DISCOVERY invalid metadata warns and preserves articles`;
`DISCOVERY five levels adjust matched section ranking with neutral defaults`;
`DISCOVERY metadata fallback applies same ranking without gating`;
`DISCOVERY weighting does not create matches`. These synthetic checks do not
establish relevance, provider behavior, performance, or discovery guarantees.

### DISCOVERY-02 — Offline weight comparison
`--compare-discoverability` runs the same package and literal query against four
fixed positive multiplier profiles using the search pipeline, retaining all
filtered matches to report top-ten sections and the exact target article's best
section rank relative to the 50-hit cutoff. It does not change interactive search
or simulate candidate promotion or selection. It reports paths, headings, query
and scores, not bodies, and makes no provider call. Missing paths and paths with
no matching section are indistinguishable.

**Tests:** `DISCOVERY comparison baseline reproduces search and no-match`;
`DISCOVERY comparison command reports profiles and target without bodies`;
`DISCOVERY comparison measures movement across fifty-hit cutoff`. These use
synthetic packages and do not establish retrieval quality or provider behavior.

### FLAT-01 — Two-call scry; interactive edge walk retired
The default does not offer or follow relationships. It preserves the top 12 of
up to 50 ranked hits, promotes up to four hits from additional distinct article
paths with a title or alias matching consecutive inquiry words ignoring case
(with a word longer than one character), then fills to 20 in rank order.
The selector sees separately grouped knowledge and record candidates with
handles, titles, headings, aliases, leading 500-character
excerpts and available introductions, plus recent validated-scry evidence and
recently read records
from the command window as separately labeled candidates. Exact duplicates with
the same local provenance, kind, text and aliases collapse; distinct provenance
or source kinds remain separate. Recent evidence is offered after fresh candidates
even when fresh search has no hits. The normal trace reports fresh and recent
candidate counts without source text. The selector also sees the kind and query from recent
exchanges in the command window, plus the responses of scry exchanges regardless of sufficiency,
including recorded no-match and validation-failure messages. It does not receive
creative responses as conversation. This history is untrusted context, not
evidence. It may choose zero to three distinct
offered handles. The application rejects invalid selections. Selected
sections and deduplicated introductions become synthesis and session evidence,
with local paths retained for apocrypha filtering. Synthesis additionally receives
the session context described under SW-03. Aliases are sent by default.
There is no access policy or live relevance, compatibility or grounding proof.

Inquiry is capped at 2,000 UTF-16 characters, titles and headings at 256,
introductions at 4,000, and total candidate and synthesis contexts separately at
80,000; selection includes recent history fields capped at 60,000 characters, and synthesis includes history
in its budget. Selector history kind, query and response are capped at 32, 2,000
and 3,000 characters. Fields and evidence are truncated with visible markers, with budgets
shared among items and then fields; unused space is redistributed. Aliases are
limited to 4,000 characters each and 16 entries including an omission marker.
Evidence text is capped at 24,000; the exact projected evidence is retained.
Copy validation also compares a truncated source prefix without its synthetic
marker, but never removes an authored marker. Truncation
avoids splitting surrogate pairs. Missing introductions are
allowed; SQLite uses a nonempty preceding H1, not a preamble or selected H1.
No candidates from either source makes no selection or synthesis call; empty
selection makes no synthesis call. Either invokes automatic oracle when the graph
and provider are available. The internal `TwoCallAugury` boundary prepares offers
and validates selected handles. No local source paths enter the provider request.

**Implementation notes:** Selector excerpts are leading section prefixes rather
than query-centered snippets. The normal trace reports `context=truncated` and
the stage when truncation occurs; omitted material may be relevant. Aliases are
naming metadata associated with the evidence ID: instructions treat them as
canonical names subject to prose taking precedence and shared aliases remaining
ambiguous. They do not establish uniqueness or guarantee grounding. Selected
text can contain author-facing material; compilation filtering is not a general
publication or access policy.

**Tests:** `FLAT-01 default scry selects then synthesizes without an edge walk`;
`TwoCallChecks` checks `RECENT no search match selects deduplicated record with provenance only`,
`RECENT serialization labels origin without local path`, `RECENT beyond fresh cap retains distinct provenance and source marker`,
`RECENT identical fresh and recent evidence shares one offer`, `RECENT invalid handle fails before synthesis`,
`RECENT shell forwards retained record on search miss`, and `RECENT reselected evidence expires after ten-command window`;
`RECENT mocked providers serialize fresh and recent origins` in `Scryer.Tests`;
`TwoCallChecks` check `FLAT-01 selector instructions use prompt resource`
verifies that `scry-selection.md` supplies the selector instructions;
`FLAT-02 invalid selection fails before synthesis`;
`FLAT-03 both provider mocks receive candidate context and aliases`;
`FLAT-04 malformed provider selection fails closed`.
`tests/TwoCallChecks/Program.cs` checks candidate head, subject
promotion and lexical fill, aliases, introduction association/deduplication,
SQLite H1 cases, local provenance, limits and validation. Its checks are
separate from `tests/Scryer.Tests`. Provider selection uses mocked checks
`FLAT-04` in the latter. `selector scry responses and mixed queries snippets=False`,
`selector scry responses and mixed queries snippets=True`, `selector includes all
scry outcomes as untrusted context`, and `selector history and candidates
share Unicode-safe budget and trace` cover the selector history projection in
`TwoCallChecks`; provider requests are checked by
`selector scry response context reaches both providers as untrusted data`. These
checks cover data projection and prompt file selection, not the wording of the
editable selector prompt or live model evaluation.

### EVAL-01 — Model-reported evidence sufficiency
The synthesis response must include `sufficient_evidence` as a boolean.
The runtime rejects missing or incorrectly typed values; the assessment is not
stored in session history. The opt-in trace reports it before entry validation. After successful entry
validation, either assessment contributes to the session's color unlock. It does
not establish actual grounding. Automatic speculation and no-match handling are
covered separately under COLOR-01.

**Tests:** Color checks below exercise propagated assessments with scripted
lookups; these do not establish model judgment quality.

### RELATED-01 — Local related-topic menu
After a validated scry and its automatic color commands, up to three distinct
titles from the original ranked hits are offered in rank order. Their article
paths must be directly semantically connected in either direction to a current
evidence path, and cannot themselves be evidence paths. Duplicate titles are
collapsed case-insensitively; empty titles and titles containing control
characters are omitted. No endpoint bodies or providers are consulted.
Only the next input can select a number; other input dismisses the menu and an
out-of-range numeric input reports an error. Selection is a literal default scry,
not command text. Failure to check relationships suppresses the menu without
affecting the scry. Legacy lookup adapters without ranked outcomes do not offer
the menu. This is not a relevance or disclosure guarantee.

After a successful explicit or automatic oracle, the same filtering and selection semantics
apply to one local search of its effective query. Anchors are the locally resolved
pathway report seeds, including fallback Orr; absent a pathway report, the
packet's resolved anchors are used. Local paths are not projected to providers.
No matches or search/relationship failures suppress the menu without affecting
the recorded oracle; rejected output and failed oracle calls do not initiate
this search. No additional provider call or access policy is introduced.

**Tests:** `TwoCallChecks` RELATED checks cover ranked distinct outgoing and
incoming results, insufficient and rejected responses, literal selection,
dismissal including blank input, out-of-range input expiration, retired one-call,
relationship failure and subsequent recovery, and menu ordering after automatic
speculation and apocrypha. They are synthetic and offline; they do not assess
live relevance.

The in-process view projects the shell's offered titles and a menu ID.
`SESSION related snapshot matches CLI menu`, `SESSION offered related title
selects literal scry`, `SESSION stale related choice rejected`, `SESSION stale
related choice does not dismiss current menu`, `SESSION invalid related choice
expires its menu`, `SESSION unrelated action expires related menu`, and
`SESSION oracle related menu projected` in `TwoCallChecks` cover the typed
view and shell-owned choice validation. The typed API rejects stale or invalid
choices without starting a turn; a stale ID does not consume a newer offer.
The API's busy-choice boundary has no dedicated check.

**Tests:** `TwoCallChecks` named checks `ORACLE-RELATED fallback ranks direct topics once without extra provider`,
`ORACLE-RELATED selection is literal scry`, `ORACLE-RELATED session report anchors and latest effective query`,
`ORACLE-RELATED search failure preserves answer without provider retry`,
`ORACLE-RELATED no matches suppress menu`, `ORACLE-RELATED search failure recovers`,
`ORACLE-RELATED rejected output does not search or retry provider`,
`ORACLE-RELATED graph failure suppresses menu`, `ORACLE-RELATED graph failure recovers`,
and `ORACLE-RELATED all report anchors retained locally without serialization`.
`EARLY-ORACLE empty selection uses current query and session report once for related topics`;
`EARLY-ORACLE related selection is literal scry`; `EARLY-ORACLE rejected answer skips related search and recovers`.

### COLOR-01 — Session-gated probabilistic color
After four validated scrys, whether assessed `true` or `false`, subsequent scrys enter color;
the fourth does not. A validated `false` gets a speculation check.
The session chance begins at 5%, rises by five percentage points after each
failed check up to 100%, and resets after a successfully completed speculation,
automatic or user-initiated. Failed speculation does not reset it. Automatic
speculation uses normal no-argument dispatch after the scry is recorded, with no
fresh search; failure returns control with the scry preserved. No-match and empty
selection instead immediately dispatch oracle with the exact triggering query after
recording the scry, without entering color or rolling. After unlock, each automatic
oracle invocation raises speculation chance by five percentage points up to 100%,
even if oracle is unavailable or fails. Before unlock it does not change the chance.
Explicit oracle does not change either chance; automatic oracle does not change
apocrypha chance. Rejected entries and provider failures do not trigger oracle. The following
apocrypha check is covered under COLOR-02.
The production lookup reports validation explicitly. Legacy lookup adapters
without a typed outcome infer acceptance from their available assessment or
evidence and cannot establish that validation actually occurred.
The ordinary color-entry trace displays both stored percentages before checks,
the current model-reported sufficiency (or `unavailable`), and the deduplicated
apocrypha evidence count. The count is `unavailable` if the current scry is
ineligible or apocrypha is absent, and `error` on relationship-selection failure.
The relationship-filtered trigger count is prepared before the trace; neighbor
articles are fetched only after a successful roll. Trigger-selection errors are
reported after the speculation check. The trace does not change the decisions.

**Tests:** `EARLY-ORACLE search miss and empty selection before unlock without color`;
`EARLY-ORACLE empty selection before gate but invalid and rejected do not call oracle`;
`COLOR-02 fourth validated scry including insufficient does not enter color`;
`COLOR-03 later sufficient scry enters color without rolling`;
`EARLY-ORACLE search miss and empty selection after unlock without color`;
`COLOR-05 insufficient scry after unlock rolls and can speculate`;
`EARLY-ORACLE empty selection after unlock while rejection enters color`;
`EARLY-ORACLE both early stops increase rising chance and reuse inquiry`;
`EARLY-ORACLE failed automatic invocation after unlock increments without rolls`;
`EARLY-ORACLE increment caps at 100 percent`;
`EARLY-ORACLE both early stops send exact query`;
`EARLY-ORACLE retired one-call does not invoke oracle`;
`EARLY-ORACLE provider failure preserves scry and returns control`;
`COLOR-07 provider failure returns control without entering color`;
`COLOR-08 failed rolls increase and automatic and explicit success reset chance`;
`COLOR-09 failed speculation provider does not reset chance`;
`COLOR-10 nineteen failed rolls remain below 100 percent`;
`COLOR-11 twentieth roll succeeds at 100 percent`;
`COLOR-12 chance stays capped at 100 percent after failed speculation`;
`COLOR-13 failed speculation validation does not reset chance`;
`COLOR-14 rejected sufficient response does not count toward unlock`;
`COLOR-TRACE entry displays pre-roll independent chances including ineligible growth and reset`;
`COLOR-TRACE entry precedes speculation and apocrypha checks`.
These are offline scripted checks, not an evaluation of model judgments.

### COLOR-02 — Evidence-gated automatic apocrypha
After the speculation check in unlocked color, the current scry must satisfy
APO-01 and the deduplicated relationship-filtered session knowledge used for
the trigger must contain more than four items. This trigger count is distinct
from the eventual latest-selection-plus-neighbors composition input. An eligible check uses an independent 5%
chance, rising five percentage points per failed roll to 100%; successful
apocrypha resets it, while failed generation does not. The normal no-argument
command performs no fresh search, and failures preserve the scry and return
control.

**Tests:** `AUTO-APO related session threshold dispatches latest anchor plus three neighbors`;
`AUTO-APO insufficient current scry blocks apocrypha despite earlier evidence`;
`AUTO-APO insufficient current scry skips relationship selection`;
`AUTO-APO automatic dispatch checks session relationship threshold once`;
`AUTO-APO graph failure preserves scry and shell without roll or provider call`;
`AUTO-APO eligibility counts deduplicated evidence before rolling`;
`AUTO-APO empty current scry skips roll despite earlier evidence`;
`AUTO-APO rejected typed scry blocks automatic and explicit generation`;
`AUTO-APO eligibility, failure and success reset`;
`AUTO-APO chance caps at 100 after failed generation`;
`AUTO-APO insufficient scry permits speculation but blocks apocrypha`;
`AUTO-APO explicit success resets chance`;
`AUTO-APO validation failure preserves chance and shell without search`.
These are offline synthetic checks, not live model or provider evaluation.

### EW-18 — Offline scripted research trace
The development trace runs the retained `EdgeWalk.Run` against the exact top
three search sections, choosing the first offered handle until no offer or the
two-hop limit. It reports starting section metadata, offered relationships,
scripted requests, successful safe-ID reads, budgets and stop reason, but not
article bodies. It requires a v5 package, performs no provider call and does
not change interactive trace or decisions. Relationship metadata is untrusted
and its inclusion can expose setting information. It is not a model evaluation.

**Tests:** `research trace follows production edge walk offline without evidence
text`; `research trace handles no match and missing package`; `research trace
stops when no relationship offers are available`. These synthetic tests do not
establish relevance, live-provider behavior, or disclosure eligibility.

### TRACE-01 — Opt-in interactive diagnostics
The development callback reports original ranked hits and reasons, promotions
and matching title or alias, selector instructions, schema and exact input,
validated handles, exact projected synthesis evidence, and model sufficiency.
No-match, empty selection and failure have fixed events. One-call reports the
full original rankings from its single search, synthesis projection and
assessment. JSON escaping protects event framing;
callback failures do not change workflow. It never reports credentials or raw
provider responses. It may expose sensitive inquiries, paths and complete source
text on standard error. The offline edge-walk trace above is separate.

**Implementation notes:** The startup switch is `--dev-research-trace`; its
JSON events are not the session log. Redirect or share them with care.

**Tests:** `TwoCallChecks` TRACE checks cover projections, promotion, selected
handles, sufficiency, no-match, invalid selection and throwing sink; EW-20–22
check shell routing and opt-in. These are offline and do not establish provider
relevance, grounding, or disclosure eligibility.

### TIMING-01 — Content-free opt-in selection timing
The independent `--dev-selection-timing` startup option emits stage, elapsed
milliseconds and success/failure to standard error for candidate preparation
after search, the complete selector call and handle validation. It emits no
inquiry, source, path, handle, provider error, model or credential. No match
emits preparation only; one-call emits no selection timings. A failing timing
sink does not change the outcome. Selector time includes adapter and network
waiting, not just inference. Timing may reveal operational patterns and is not
a quality measurement.

**Implementation notes:** Output is `[timing]` JSON on standard error with
`stage`, `milliseconds` and `status` fields. It does not separate HTTP phases,
enable the research trace or enter the session log; offline checks do not
establish a speedup.

**Tests:** `TwoCallChecks`: `TIMING-01 selection stages are content-free and successful`;
`TIMING-01 invalid selection reports content-free failure`;
`TIMING-01 throwing timing sink does not change outcome`;
`TIMING-01 selector failure excludes exception content`;
`TIMING-01 no match skips selection timing`;
`TIMING-01 one-call skips selection timing`. These are offline scripted checks;
startup wiring has no dedicated integration test.

### TRUNCATE-01 — Bounded scry context
Both modes mark truncated fields and evidence, preserve selected handles and
local provenance, validate against and retain the exact evidence sent, and
report truncation in the normal trace. Inquiry validation and provider failure
behavior remain unchanged. No query-window policy is introduced.

**Tests:** `TwoCallChecks` TRUNCATE checks cover introductions, aggregate
candidates, extreme aliases, selected evidence, copy rejection in both modes,
authored markers, one-call projection, and Unicode boundaries;
they do not evaluate live models or all possible input sizes.

### START-01 — Selection and retired one-call
Explicit, literal and inferred scrys use FLAT-01. Explicit `--one-call` is
rejected; legacy internal adapters still support one-call for offline tests.
Default two-call includes aliases regardless of `--alias`. Flags are not
persisted. Explicit `--snippets` changes only selector presentation to PREVIEW-01.
The workflow validates the answer and retains accepted local evidence for
session use. The coordinated normal trace uses
`state=assess candidates=...` including no match and `state=select-starts` for
selection. No live proof of relevance, grounding or disclosure exists.

**Implementation notes:** `--snippets` and `--alias` apply only to explicit
scrys, do not alter ranking, and are not disclosure filters. Snippets offer up
to three query-matching runtime chunks per candidate without selector
introductions; synthesis still receives selected full sections and available
deduplicated introductions. Both calls use the selected provider. The retained
legacy one-call and creative fresh-search APIs are not interactive commands.
The normal trace groups search, selection and response under `DOWSING`,
`AUGURY` and `SCRY`; a `SCRY` heading on a no-match or empty-selection message
does not imply synthesis. On synthesis, `state=compose prompt=scry-one-call`
is a retained internal label, not a public one-call option.

### NAV-01 — Offline synthetic navigation experiment
The standalone experiment starts at a built-in synthetic article, offers
semantic relationships with per-decision handles, and follows at most two edges. A
scripted decision can finish earlier. The application rejects unoffered or stale
handles and revisiting an article. It permits at most three article bodies,
24,000 UTF-16 characters per body, 16 offers with each projected field at most
256 characters, and 30,000 UTF-16 characters total across evidence and offer
fields in a decision. Offers project predicate, direction, current and other
endpoint title and ID, and optional time; selecting one reads the other endpoint
for either incoming or outgoing edges. A self-edge is offered as self and rejected
as a cycle if selected. Sources are not offered or automatically added as evidence;
wiki links are ignored. The evidence count is also bounded by the two-hop limit.
Trace reports reads, structured offers, requests and stop reasons, not article text.
There is no provider protocol, real-vault input, search, answer generation or
eligibility filtering in this experiment.

**Tests:** `NAV-01 synthetic navigation follows two relationships without source evidence`;
`NAV-01 offers project structured outgoing and incoming relationships`;
`NAV-01 navigation ignores wiki links`;
`NAV-01 scripted model can finish after one hop`; `NAV-02 navigation rejects
stale and unoffered handles`; `NAV-02 navigation rejects fabricated handle`;
`NAV-03 navigation stops cycles before rereading`; `NAV-04 navigation rejects
oversized article before decision`; `NAV-04 navigation bounds cumulative
evidence context`; `NAV-04 navigation bounds offers before decision`; `NAV-05
navigation experiment runs offline as standalone command`; `NAV-04 navigation bounds
relationship fields before decision`; `NAV-05 navigation
experiment rejects arguments`. These do not prove model quality or provider support.

### ORACLE-01 — Offline graph packet experiments
The standalone named-fixture command emits a query, anchor source and status,
up to three unique session article anchors in fixture order, and up to four
distinct directly incident directed relationships sorted ordinally by subject,
predicate and object. Both endpoints must resolve uniquely. When no session
anchors resolve, the synthetic `galaxy.orr` fallback must resolve uniquely or an
explicit missing/ambiguous status returns no anchors or edges. Empty edges are
valid and omission flags report limits. Fixtures bound field sizes. No vault,
package, real session, provider, narrative generation or normal workflow is used.
This is an illustrative experiment, not a product or access policy.

**Tests:** `ORACLE packet preserves session order and directed direct relationships`;
`ORACLE packet handles fallback empty and unresolved anchors without guessing`;
`ORACLE packet reports deterministic anchor and relationship limits`;
`ORACLE packet standalone command is synthetic and rejects unknown scenarios`.

The retained trail and source-preview builders have separate offline checks, but
interactive oracle and preview no longer project those reports or excerpts. Their
historical tests do not establish the current provider payload.

### ORACLE-02 — Graph-only interactive oracle and preview
`oracle [query]` bypasses parsing; early no-candidate or empty-selection scrys
invoke it automatically with the triggering query. It uses the selected composer,
with no provider fallback. Without an explicit query it uses the latest exchange
or `What is Orr?`. Invalid arguments, oversized query, graph errors and missing
or ambiguous fallback stop before composition. A valid anchor without edges is
allowed. Accepted output up to 3,000 UTF-16 units is recorded as an oracle
exchange, not evidence.

The mixed extension projects selected validated-scry evidence and recent reads
as anchors; a record anchor must be open. Otherwise uniquely resolved knowledge
`galaxy.orr` is used. It retains up to 40 anchors, 40 nodes and 80 incident
directed edges, with omission flags; graphs over 10,000 nodes or edges fail.
Knowledge identities and predicates are visible; record nodes have request-local
opaque handles and types, including unopened neighbors. Opened records may expose
ID, name and sender. Bodies, paths, sidecar provenance, source previews and trail
reports are not projected as graph evidence. Conversation can independently
contain such details. Legacy packages without the extension use the
knowledge-only graph without inferring records. Invalid or incomplete extensions
fail. `preview-oracle` displays the graph projection offline, without a provider
call; its fallback display includes status and anchor source. Graph and user query
are untrusted and may disclose setting details. These projections and prompts are
not access control, secrecy or grounding guarantees.

**Tests:** Run `dotnet run --project tests/UnifiedGraphChecks`: the named check
`unified graph compilation, isolation, package and corruption` exercises mixed
anchors, opened and unopened metadata, deterministic handles, legacy fallback,
invalid metadata, graph corruption, graph-only interactive preview and explicit
and automatic oracle requests through mocked OpenRouter and ChatGPT HTTP. It also
checks shell sanitization of source previews and trail reports. These synthetic
offline assertions do not prove secrecy, live provider behavior or answer quality.
The existing `EARLY-ORACLE` checks under COLOR-01 trace early-stop dispatch and
recovery independently of this mixed projection.

### NAV-06 — Offline package navigation experiment
The separate package command validates v5 and relationship tables even for
empty searches, uses the existing bounded ranked section search, and starts at
the first hit's article. A deterministic script chooses the first compiled
relationship in ID order or finishes when none exists; it does not assess
relevance. The existing navigation limits, handle validation and cycle checks
apply. The trace identifies the policy, budgets, rank, reads, offers and stop;
selected edges retain directed endpoints, qualifier, sidecar and ordered source
metadata, which is not evidence. Only visited article bodies become evidence;
wiki links and source articles are not automatically followed. The command is
offline, reads the compiled package rather than the vault, and does not change
scry. This is not an access-control boundary or a provider integration.

**Tests:** `NAV-06 package navigation searches and follows deterministic compiled
edges offline`; `NAV-06 package navigation handles no matches`; `NAV-06 package
navigation follows incoming edges without reading sources`; `NAV-06 package
navigation rejects missing package without creating it`; `NAV-06 package
navigation validates version before empty search`; `NAV-06 package navigation
rejects malformed schema before empty search`.

### KB-01 — Vault compilation classifies before knowledge indexing
The compiler discovers Markdown recursively. Missing `scryer_kind` or scalar
`knowledge` classifies knowledge; scalar `record` creates a separate in-memory
record catalog entry with decoded body and frontmatter, before sections or
links are constructed. Records require authored IDs; collisions involving
records fail compilation. Malformed or non-mapping frontmatter, unterminated
frontmatter and unsupported or non-scalar kinds warn and skip the affected
document rather than classifying it as knowledge. Scalar YAML aliases are
supported; collection or cyclic aliases, merge keys and more than 128 aliases
warn and skip. Quarantined paths and basenames block wiki-link fallback, but
unreadable metadata cannot supply reliable IDs or aliases.
Knowledge without IDs gets provisional identities; knowledge-only duplicates
remain warnings. Newly compiled packages store eligible plaintext records in a
separate catalog, excluding them from knowledge indexing and from the legacy
knowledge-only graph. A separate unified graph extension can retain record-linked
or record-sourced edges (UNIFIED-GRAPH-01). Existing and bundled packages are
not reclassified. Knowledge text and diagnostics may independently mention
records; local packages and this projection are not a secrecy guarantee.
Sidecars are read as described in KB-08; other non-Markdown files and filesystem
reparse points are excluded. Valid catalog entries are available through the
record commands described under RECORD-CMD.

`hidden: true` excludes a Markdown file before classification, identity checks,
catalogs, indexes and both graphs. Plain YAML boolean spellings `true`, `True`
and `TRUE` hide; corresponding false spellings and an absent key do not. Explicit
boolean tags are accepted; quoted strings, other tags, null, numbers and
collections warn and quarantine the file. Hidden paths, basenames, readable
IDs and aliases block wiki-link fallback, and readable hidden IDs block sidecar
endpoint and source resolution even if an included ID collides. References then
warn and do not become edges. Invalid or malformed metadata may prevent recovery
of IDs and aliases. Hidden content can still be quoted in included text,
authored links or diagnostics; old packages are not retroactively filtered.
This is a compilation filter, not access control.

**Tests:** `HIDDEN classification and malformed values`, `HIDDEN invalid markers
warn`, `HIDDEN references and graph exclusion`, and `HIDDEN package search and
graph roundtrip` in `tests/HiddenCompilationChecks`, run with `dotnet run
--project tests/HiddenCompilationChecks`; `HIDDEN colliding identity blocks sidecars
and explicit boolean false remains visible`. Synthetic offline tests do not prove
secrecy or inspect existing packages.

**Tests:** `vault compiler includes nested Markdown and preserves complete
source`; `vault compiler quarantines malformed YAML before classification`;
`vault compiler reports duplicate and missing knowledge IDs without dropping
files`; `vault package retains the original Markdown and frontmatter`;
`CLASSIFICATION exact record body and metadata separated; type ignored`;
`CLASSIFICATION wiki fallback and all mixed sidecar directions and source-only excluded`;
`CLASSIFICATION record ID blocks ambiguous knowledge wiki fallback`;
`CLASSIFICATION valid record persists only in separate catalog`;
`CLASSIFICATION package search graph and oracle exclude record inventory`;
`CLASSIFICATION record unavailable to knowledge full-article reads`;
`CLASSIFICATION unsafe document quarantined without content diagnostics`;
`CLASSIFICATION scalar aliases and plain knowledge accepted; quarantined basename blocks fallback`;
`CLASSIFICATION quarantine absent from package search and graph`;
`CLASSIFICATION scalar alias record marker remains outside knowledge`;
`CLASSIFICATION record identity requirements and collisions still abort`.
Reparse-point exclusion has **no dedicated test**.

### KB-02 — Compiler preserves useful structure
The compiler retains recognized aliases and authored links, includes preambles
and does not treat fenced-code headings as section headings.

**Tests:** `vault compiler retains aliases and authored links`; `vault compiler
preserves preambles and ignores headings in fenced code`; `example corpus
compiles with aliases and authored links`.

### KB-06 — Experimental authored-link graph
The compiler resolves uniquely matched wiki links to document paths and,
when specified and unique, headings. Ambiguous or unresolved links produce
warnings and no edge. The v3/v4 package stores directed edges with source section
and authored link; development inspection reads the graph and reports weak
connectivity. Paths distinguish documents even when authored IDs collide.
The regex extractor is not a complete Obsidian parser and may include code or
embeds; resolution and access eligibility are not guaranteed.

**Tests:** `graph resolves paths aliases headings and same-note links`; `graph
reports unresolved and ambiguous links`; `SQLite graph preserves directed links
and heading targets`; `graph inspection reports connectivity and links`.

### UNIFIED-GRAPH-01 — Isolated mixed-source semantic graph
New compilations resolve version-1 sidecar endpoints and sources against eligible,
uniquely identified knowledge and Markdown record nodes. They retain authored
direction, predicate, optional time, sidecar entry and ordered sources. A record
source may omit a heading; if present it must match exactly once. Existing
knowledge-only wiki-derived associations are included unless a unified sidecar
edge already connects the pair; wiki links do not yet derive record edges.
Ambiguous knowledge identities and invalid or unavailable
records are excluded; unopened eligible records remain graph nodes. Existing
knowledge-only graph tables and consumers are unchanged.

The v5 package stores this graph in a separate version-1 extension. Legacy
packages without it return no unified graph; incomplete or invalid extensions
fail on loading. The loader validates knowledge paths/IDs and record IDs/types
against their catalogs, but the record catalog does not independently retain
source paths for cross-checking. Oracle and its interactive preview consume this
extension; apocrypha and existing graph inspection remain knowledge-only. Graph metadata is untrusted, can disclose
setting details, and is not access control or proof of narrative truth.

**Tests:** Run `dotnet run --project tests/UnifiedGraphChecks`: `unified graph
compilation, isolation, package and corruption` exercises mixed endpoint and
source kinds, headings, invalid records and references, legacy isolation,
round-trip, corruption and missing/incomplete extension behavior. These are
synthetic offline checks, including mocked provider projection; live quality and
confidentiality are not established.

### KB-08 — Experimental semantic relationships
For the legacy knowledge-only graph, distributed version 1 relationship
sidecars resolve subject, object and source IDs uniquely against authored
knowledge IDs. The mixed projection is described separately above. Predicates are lowercase
snake_case type strings, not article IDs; their vocabulary is not checked.
Optional source headings require
an exact unique heading. Invalid files and entries warn and add no invalid edge.
The v5 package retains ordered sources, time and sidecar provenance. Compilation
also derives a `linked_to` relationship from the first resolved wiki link for
each unordered pair of distinct document paths unless a valid sidecar relationship
connects that pair in either direction. Both documents must have non-provisional
IDs unique case-insensitively across all documents, including provisional IDs.
The derived edge retains the first link's direction, has null sidecar and entry
and no sources or time; the original directed links remain in `topic_links`.
Unresolved links and unresolved headings do not contribute. This is an association,
not an authored semantic assertion; Oracle projects the predicate and endpoints,
not the local provenance fields. Search ranking, inquiry link counts and scry evidence selection do not consume these edges.
Offline relationship inspection attaches incoming and outgoing edges to each
existing ranked section hit, including time, ordered sources and sidecar
provenance, without section bodies or provider calls. It requires v5 even for
queries with no searchable terms; it is not an access-control boundary.
Files are size and nesting bounded and aliases rejected. This does not establish
semantic correctness, access eligibility or provenance truth.

**Tests:** `relationships resolve IDs and sources and warn on invalid files and
edges`; `relationships persist separately from authored graph and search`;
`WIKI-SEM generic pairs deduplicate and reverse sidecar suppresses without guessing identities`;
`WIKI-SEM package inspection preserves inferred provenance`;
`WIKI-SEM oracle receives only uniquely identified generic endpoints`;
`WIKI-SEM inspection and package navigation handle derived provenance`;
`WIKI-SEM trail exposes derived association`;
`relationship inspection reports search hits directions qualifiers and sources offline`;
`relationship inspection reports no matches`; `relationship inspection rejects older packages even without search terms`;
`relationship inspection rejects missing package`.
These are offline synthetic checks, including formatted heading matching,
`located_in` without a predicate article, and missing endpoints. An offline
compilation of `Contents` also resolved all eight Vega sidecar records and
their eight sources, with no warnings for that sidecar. This is not a semantic
validation of those assertions.

### KB-07 — Offline inquiry signal report
Compilation preserves scalar salience as authored; missing and non-scalar values
remain distinct, with a warning for invalid values. The v4 package report groups
the existing bounded section search by source path and shows each article's
best score, salience and distinct incoming/outgoing linked-document counts,
excluding self-links. It is diagnostic only; it also shows the top three ranked
sections but does not predict provider-selected starting evidence.

**Tests:** `inquiry report combines best matching section with distinct topic
links and salience`; `inquiry report preserves unfamiliar salience and marks
invalid metadata`; `inquiry report runs offline without source text`; `inquiry
report distinguishes no matches`; `inquiry report rejects unavailable package`.
Relevance and completeness of graph connectivity are not established.

### KB-03 — Package construction does not overwrite existing files
A package is created at a new destination; attempting to recreate it does not
replace the existing package.

**Test:** `SQLite compilation never overwrites a package`.

### KB-04 — SQLite search is bounded input, not executable FTS syntax
The application searches indexed section text and metadata, handles no-match
and stopword-only inputs, and treats punctuation as ordinary input.

**Tests:** `SQLite package indexes selected headings and handles plural terms`;
`SQLite search handles no matches and stop words`; `SQLite search handles FTS
punctuation as ordinary input`; `vault package searches unheaded text, sections
and frontmatter`; `SQLite search finds distinctive body terms`.

### KB-05 — Current weak-match heuristics are observable, not guarantees
Title/alias-only siblings are filtered when their note has direct section
matches; frontmatter-only matching is a fallback. Common question words are
ignored. Scores are ranking signals, not probabilities.

**Tests:** `SQLite filters alias-only sibling sections when a section directly
matches`; `SQLite ignores common question words when ranking candidates`;
`SQLite falls back to searchable frontmatter when no content matches`.
Relevance and recall across the vault are **not established**.

### KB-09 — Offline search comparison
The development command independently runs two to eight explicitly supplied
queries through the existing package search and prints up to three ranked
sections per query, or a no-match message. It prints queries, paths, headings
and scores but not section bodies, makes no provider call and does not change
interactive scry. It does not explain match reasons or establish relevance.

**Tests:** `search comparison shows independent ranked results offline without
source text`; `search comparison rejects invalid arguments and missing package`.
These are offline synthetic checks, not retrieval-quality evaluation.

### PREVIEW-01 — Offline contextual selector preview
The standalone preview uses SQLite search, FLAT-01 candidate selection and the
same bounded selector projection as normal scry, but excludes introductions and
uses deterministic sentence-oriented chunks matching normalized meaningful inquiry
terms, excluding common words and negation. Chunks of at most 100 UTF-16 units
are calculated at runtime without package writes; compilation stores no preview
chunks, and existing v5 packages' extra chunk tables are ignored. Chunks rank by
distinct matching terms, then occurrences and source position. At most three fitting chunks in source order are
included, omitted intervals are marked, and the 500 UTF-16 excerpt limit
includes markers; without a match the first up to three chunks are used, with
remaining text marked as omitted. Separate
diagnostics report fallback, matched terms and half-open source spans before
aggregate projection, which can further truncate the input. Aliases remain available. Output contains the exact
hypothetical serialized selector input and warns of sensitive source disclosure.
No provider or shell is started. No-match and package errors return safely.
Explicit interactive `scry --snippets` uses the same runtime projection, but retains
ordinary full selected sections and introductions for synthesis;
default scry remains unchanged. Selector diagnostics identify the mode and exact
request. No relevance,
grounding or disclosure eligibility is established.

**Tests:** `TwoCallChecks` PREVIEW checks exercise matching, fallback, adjacent
and Unicode text, long sentences, ranking, source offsets and authored markers,
aggregate and SQLite input projection, no compiled chunk tables, ignored legacy v5
chunk tables, unchanged ranking, warning, missing package and no match; `SNIPPETS preview input
equivalence`, `SNIPPETS SQLite preview command exact equivalence`, `SNIPPETS
synthesis retains introduction`, `SNIPPETS trace mode and exact input`, and
`SNIPPETS invalid options stop before provider` / `SNIPPETS shell recovers and
uses selected provider with aliases` cover the interactive opt-in. FLAT-01 and
TRUNCATE-01 retain normal-scry coverage.

## Models and provider boundaries

### MOD-01 — Default model requests are free-only and scoped
The default composer receives the task and selected evidence using
`openrouter/free`; there is no automatic paid fallback. By default there is no
model parser. The inactive OpenRouter parser adapter receives current input
rather than session history and uses `openrouter/free`. Explicitly selected
Ollama intent parsing, ChatGPT composition and OpenRouter composition models
are covered separately below.

**Tests:** `provider receives current input and free-only routing`; `A-07 K-05:
composition sends bounded task and evidence via free router`.

### MOD-02 — Provider failures are actionable and diagnostics are opt-in
Missing parser credentials and invalid provider output return errors. Raw
composition provider responses are not logged by default.

**Tests:** `missing provider key returns actionable error`; `truncated model
response reports token limit with opt-in diagnostics`; `provider response is
not logged by default`; `SW-06 provider failure returns control`.

### MOD-03 — Experimental decision parser does not execute decisions
The inactive adapter accepts only explicit free model IDs, preserves inquiry
text, rejects refusals/unknown choices, and prevents inquiry text from becoming
a shell option.

**Tests:** `DP-01 decision selects intent and preserves inquiry without inventing
arguments`; `DP-01 decision output cannot turn an inquiry into a shell option`;
`DP-02 refusal does not dispatch`; `DP-02 unrecognized decision does not
dispatch`; `DP-02 malformed decision response returns a safe parser error`;
`DP-03 experimental decision adapter rejects paid models`. No live quality or
provider-compatibility evaluation has been performed.

### MOD-04 — Retained Ollama decision adapter is local
The retained adapter selects among fixed intents through a loopback Ollama
endpoint. A scry preserves the input as its inquiry; an inquiry cannot become a
shell option. Unsupported or refused choices do not dispatch, and an unavailable
or malformed response returns control without a remote fallback. This does not
assess model accuracy or change the OpenRouter composition provider. The
interactive CLI no longer enables it.

**Tests:** `OL-01 local decision selects intent and preserves inquiry`;
`OL-02 decision inquiry cannot become a shell option`; `OL-03 unsupported
decision is not dispatched`; `OL-03 decision refusal is not dispatched`;
`OL-04 malformed decision returns a safe error`; `OL-04 missing Ollama model or
API returns actionable error`; `OL-04 unavailable Ollama
returns control without remote fallback`; `CLI-07 retired Ollama option is
rejected before startup`; `CLI-08 local decision option rejects Ollama cloud
models`. Live model quality remains unevaluated.

### GPT-01 — ChatGPT stream reader fails closed
The experimental stream reader accepts text deltas only when a completion
event arrives. Failed or interrupted streams and oversized event lines are
rejected. It is used by the opt-in ChatGPT composer.

**Tests:** `GPT-01 streamed text is accepted only on completion`; `GPT-02
interrupted streams fail closed`; `GPT-02 failed streams fail closed`;
`GPT-03 streamed events are bounded`; `GPT-37 plan usage limit points to account
usage`; `GPT-38 provider error codes give distinct recovery guidance`; `GPT-38
unknown provider errors do not echo raw data`; `GPT-39 HTTP provider errors use
safe eligibility guidance`; `GPT-40 provider errors retain safe diagnostic
details`; `GPT-40 provider errors exclude untrusted diagnostic values`;
`GPT-41 streamed errors retain safe request context`. These mocked inputs do not establish
live API compatibility, credential security or complete SSE conformance.

### GPT-02 — ChatGPT composition request is scoped
The experimental request builder takes an explicit model and projected evidence,
requests streamed non-stored output and omits `max_output_tokens`. It requests a
structured entry; the builder itself sends no HTTP. Two user-recorded sessions
exercised live composition, but broad compatibility remains unverified.

**Tests:** `GPT-04 request uses preview fields and projected evidence`;
`GPT-04 request requires an explicit model`.

### GPT-03 — ChatGPT composer validates provider output
The experimental composer uses the Responses endpoint with bounded streaming,
rejects out-of-range evidence IDs and reports HTTP errors without exposing its
access token. For composition errors it includes HTTP status, known error
codes, selected safe parameter names and bounded request IDs when present;
arbitrary provider messages are not exposed. It is selectable explicitly and
uses saved login credentials.

**Tests:** `GPT-05 composer sends scoped request and validates completed
response`; `GPT-06 composer rejects fabricated evidence IDs`; `GPT-06 composer
handles provider errors without exposing credentials`. These use mocked HTTP;
live compatibility and complete error handling are unverified.

### GPT-04 — Registration authorization preparation
The experimental helper generates fresh PKCE, state and nonce values, accepts a
UUIDv4 host ID and validates callback state and required registration fields.
Returning sign-in uses the existing client ID, and a mismatched returned ID is
rejected.

**Tests:** `GPT-07 authorization creates isolated PKCE attempt`; `GPT-07
authorization secrets are fresh per attempt`; `GPT-08 authorization rejects
invalid host identity`; `GPT-09 callback requires matching state and
registration`; `GPT-09 callback rejects mismatched state`; `GPT-31 returning
authorization reuses client with fresh attempt`; `GPT-32 returning callback
retains registered client`; `GPT-32 returning callback rejects changed client`.
These tests do not establish security of a complete login flow.

### GPT-05 — Code exchange does not imply authenticated identity
The experimental exchange sends the issued client ID, authorization code,
attempt verifier and callback URI to the token endpoint, and rejects missing
plan scope. Its result is explicitly unvalidated until the login flow verifies
the ID token before credential persistence.

**Tests:** `GPT-10 code exchange binds attempt and keeps credentials
unvalidated`; `GPT-11 code exchange rejects missing plan scope without
secrets`; `GPT-11 code exchange rejects provider failure without secrets`;
`GPT-42 token exchange retains safe error context`.
These use mocked HTTP and do not establish authentication security.

### GPT-06 — Identity validation uses trusted signing keys
The experimental verifier accepts RS256 tokens only and checks signature,
issuer, audience, expiration, nonce and subject against a caller-supplied
JWKS. The retrieval helper uses OpenAI's fixed JWKS endpoint, limits
response size and rejects redirects; production callers must use its
redirect-disabled client. The login flow uses that helper.

**Tests:** `GPT-12 identity validates signature issuer audience expiry and
nonce`; `GPT-13 identity rejects forged or mismatched tokens`; `GPT-14 identity
uses fixed OpenAI signing-key endpoint`; `GPT-15 signing-key retrieval rejects
redirects`; `GPT-15 signing-key retrieval bounds response`. These use locally
generated keys and mocked HTTP, not OpenAI, and do not establish complete OAuth
security or credential storage.

### GPT-07 — Local callback is single-use
The experimental listener binds to IPv4 loopback, checks the callback path and
state, and returns a generic browser message without the authorization code.
The attempt is single-use and cancellable. The experimental login command
connects it to browser launch, code exchange and a saved login.

**Tests:** `GPT-16 loopback callback accepts pending attempt without echoing
code`; `GPT-17 loopback callback attempt is single-use`; `GPT-17 loopback
callback rejects mismatched state`; `GPT-17 loopback callback can be
cancelled`. These use local HTTP, not an OpenAI account.

### GPT-08 — Experimental Windows login saves only after validation
The first-login flow exchanges the callback and verifies identity and plan
scope before saving. The Windows-only store encrypts credentials with
current-user DPAPI and does not replace an existing credential file. A stable
host ID is kept separately; first save uses a temporary file and a non-replacing
move. Reauthorization verifies the saved client and subject before replacement.
This does not prove live eligibility, secure
refresh, sign-out, cross-platform storage or complete OAuth security.

**Tests:** `GPT-18 Windows credential store encrypts and restores tokens`;
`GPT-19 Windows credential store does not replace existing login`; `GPT-20
verified login is saved after code exchange`; `GPT-21 invalid identity is not
saved`; `GPT-22 local host identity persists between sign-ins`; `CLI-09 ChatGPT
login rejects extra arguments without starting shell`; `GPT-33 reauthorization
replaces matching identity`; `GPT-33 reauthorization cannot replace a different
identity`. The flow tests use mock
HTTP and the Windows-only checks are skipped on other platforms.
One user-reported live first login succeeded; the automated checks do not
establish continued account eligibility or end-to-end composition.

### GPT-09 — Model catalog is account-scoped
The experimental catalog requests models with the supplied access token and
returns only entries marked for display, preserving provider order. Errors do
not include the token. The model-listing command uses saved credentials; the
composer requires an explicitly supplied slug.

**Tests:** `GPT-23 catalog lists visible account models in provider order`;
`GPT-24 catalog failure does not expose token`; `CLI-11 ChatGPT model listing
rejects extra arguments`; `GPT-42 catalog retains safe error context`. These
use mocked HTTP or offline child processes.

### GPT-10 — Refresh serializes token rotation
The Windows refresh helper holds an exclusive local file lock while checking
expiry, refreshing and replacing encrypted credentials with a same-directory
move. It rejects a concurrent refresh and does not expose tokens in provider
failure messages. A successful remote rotation followed by local save failure
can require reauthorization; live refresh remains unverified.
The helper honours a recognized `earliest_refresh_at` and waits until expiry
when it is absent or unrecognized. Previously saved logins lack this field.

**Tests:** `GPT-25 unexpired access token does not trigger refresh`; `GPT-25
refresh persists rotating tokens with issued client`; `GPT-28 unknown refresh
time waits until expiration`; `GPT-28 stored earliest refresh time prevents early
rotation`; `GPT-28 refresh parses earliest allowed Unix timestamp`; `GPT-26 refresh failure
preserves stored credentials without exposing secrets`; `GPT-27 concurrent
refresh cannot reuse rotating token`; `GPT-36 terminal refresh errors direct
user to reauthorize` (including safe status and request ID). These use mocked
HTTP and Windows DPAPI.

### GPT-12 — Sign-out preserves registration
Sign-out retrieves OpenAI's revocation endpoint, attempts refresh-token
revocation and clears tokens locally only on confirmed success. The client and
subject mapping remain for later reauthorization. Unconfirmed revocation
retains credentials for retry; local-only sign-out is not implemented.

**Tests:** `GPT-34 sign-out revokes tokens and retains registration`; `GPT-35
failed revocation retains tokens for retry`; `CLI-12 ChatGPT sign-out rejects
extra arguments`. These use mocked HTTP and Windows DPAPI.

### MOD-05 — Explicit OpenRouter model selection requires paid consent
The free router remains the default. An explicit non-free OpenRouter startup model
requires `--allow-paid`; a menu choice requires session-only explicit confirmation.
The free name rule is `openrouter/free` or a case-sensitive `:free` suffix,
not price verification. Menu choices are session-only, override a startup model
for the rest of the session and do not select a provider or call the network.
Startup provider selections cannot be combined, and explicit
requests for models other than `openrouter/free` disable provider fallback.
This does not validate current model prices or account spending limits.

**Tests:** `CLI-13 paid OpenRouter model requires explicit consent`; `CLI-14
paid OpenRouter model announces selection`; `CLI-15 explicit free OpenRouter
model needs no paid consent`; `CLI-15 composition provider options cannot be
combined`; `OR-01 explicit model disables routing fallback`; `SETTINGS model menu
consent and cancellation`; `SETTINGS persistence switching recovery and paid
consent` in `tests/ProviderSettingsChecks`. These use offline processes and mocked HTTP.

### SETTINGS-01 — Explicit provider menu
Bare `connect` opens a one-action settings menu. Retired command arguments and
`disconnect` are rejected without semantic parsing. Offline persists a null
provider and retains credentials. Provider setup commits selection only after
success; ChatGPT model selection explicitly refreshes and lists models.
Credential removal requires confirmation; it first selects offline if active.
Failed ChatGPT revocation retains credentials but leaves the selection offline.
OpenRouter model choice also uses the session-only menu with MOD-05 consent.
OpenRouter reasoning can be requested as low per model and persists separately
from credentials, or left at provider default; it starts at default. There is no
verified capability source to justify automatically requesting low. Invalid or
unreadable stored OpenRouter options block its provider requests and settings
changes rather than silently discarding a prior override; failed saves do not
change the active option. Earlier session-only overrides are not migrated.
An OpenRouter reasoning save failure reports a local settings-storage error;
it does not suggest that network access caused the failure. Provider selection
and provider settings are process-local snapshots with no cross-process locking
or merge: a later save by another instance can overwrite earlier changes.
The composer includes the low request
on selection and composition with `require_parameters` and does not retry
without it or select another composition provider. The application cannot verify
that a provider honors the request; unsupported requests may fail. ChatGPT
offers a separately persisted per-model low reasoning request, initially provider
default. It is sent on all ChatGPT composition and selection paths; the app cannot
verify it is honored and does not retry without it. OpenRouter live response
streaming is not implemented.

**Tests:** `provider settings reject retired commands without dispatch`;
`provider settings open only with bare connect`; `provider menu dispatches choices
and requires credential removal consent`; `disconnected provider selection
persists`; `disconnected selection does not silently fall back`.
`SETTINGS menu choices confirmation and cancellation`, `SETTINGS model menu consent
and cancellation`, and `SETTINGS persistence switching recovery and paid consent`
in `tests/ProviderSettingsChecks` check menu routing, save-before-swap, setup
failure, offline, removal failure and retry with injected offline adapters.
Actual host authentication and provider compatibility are not proven by these
tests. Setup can change credentials before selection persistence succeeds.
`SETTINGS ChatGPT model and credential failure recovery` in
`tests/ProviderSettingsChecks` uses injected simulated credentials and persistence
failures to check cancellation, retry and offline behavior; it does not exercise
the host's actual authentication or revocation adapters.
`SETTINGS reasoning menu warning and cancellation` and `SETTINGS OpenRouter low
request and provider failure without fallback` in `tests/ProviderSettingsChecks`
check menu routing and mocked request fields across OpenRouter paths, not model
compliance or live compatibility. `SETTINGS persistence switching recovery and
paid consent` also checks model-specific reasoning isolation.
`SETTINGS OpenRouter reasoning persistence and fail-closed recovery` in
`tests/ProviderSettingsChecks` checks restart, per-model isolation, failed writes
and invalid-file request blocking with offline adapters, including the
settings-specific save-failure message. Concurrent-process overwrite behavior
has **no dedicated direct test**.

### STREAM-01 — Provisional ChatGPT answers
Provisional display is on by default for ChatGPT models; the menu persists
individual model overrides separately from credentials. ChatGPT per-model
reasoning choices share this settings file. An unreadable or invalid file fails
closed to streaming off and provider-default reasoning, refusing writes; failed
saves do not change current settings. Every stored model entry requires one
boolean `Streaming` and one boolean `LowReasoning`; a file in place of the
settings directory also fails closed. The earlier session-only settings are not
migrated. ChatGPT transport still uses SSE even when display is off.
Factual scry, oracle, speculation and apocrypha stream to the user, including
automatic invocations; selection remains buffered. Creative `--start-label`
appears once, even if the model repeats it; potentially matching initial
fragments are held until distinguishable. A label containing a backslash,
surrogate, format or separator character uses buffered presentation.
The incremental decoder extracts the first root `entry` string from structured
output, renders control and format characters as escapes and bounds its input
and output. It never treats selection or provider reasoning as answer text.
Fragments are sent inline without a provisional label to normal output, including
an enabled session log, before validation. A completed validation traces
`state=validate valid=true|false`; successful streamed output is not printed
again, while rejected output is followed by an error. Failure or invalid JSON
after fragments but before validation reports `valid=false reason=incomplete`
and an error, not a claim that validation ran. No-match and empty selection do
not reach validation. Malformed JSON,
duplicate entry keys or decoder bounds fail the streaming-enabled composition.
Existing final output validation and history/evidence decisions remain in place;
provisional fragments do not themselves enter history. Text already displayed or
logged cannot be retracted, and this is not a disclosure or terminal security
guarantee. External capture and terminal rendering are not controlled.
Oracle uses its existing response check (nonempty and at most 3,000 UTF-16
units) and adapter evidence-ID validation, not scry's source-copy checks.
Successfully validated oracle responses enter history once; failure or rejection
does not. Streamed oracle output reports validation or incomplete failure in the
same way as scry; buffered oracle has its existing output behavior except its
explicit heading now precedes the provider call.
Creative modes retain their existing evidence-copy and size validation, custom
opening normalization and accepted-history behavior. A creative validation
rejection after displayed text reports `valid=false`; an interrupted or malformed
provider result reports `valid=false reason=incomplete`. Neither adds creative
history. Successful streamed output is not repeated.

**Tests:** `Provisional entry checks passed.` in `tests/ProvisionalEntryChecks`
exercises fragmented strings, escapes, nested metadata, duplicates, malformed
input and bounds. `DECODER fragmented post-entry bounded copying` checks
heavily fragmented trailing JSON without repeated full-buffer copying; it is not
a general performance benchmark. `PROVISIONAL mock streaming validation failure and log
boundaries` and `PROVISIONAL rejected text is not session history` in
`tests/ProvisionalIntegrationChecks` exercise synthetic streamed responses and
shell behavior. `SETTINGS ChatGPT streaming menu and warning` in
`tests/ProviderSettingsChecks` checks menu dispatch and the logging warning.
`VALIDATE accepted trace reports true` and `VALIDATE rejected trace reports false
and error` in `TwoCallChecks` exercise actual lookup validation traces offline.
`SETTINGS ChatGPT defaults persistence isolation and corrupt recovery`,
`SETTINGS ChatGPT required booleans and directory failure`,
`SETTINGS ChatGPT reasoning choices` and `SETTINGS ChatGPT reasoning request
paths and no retry` in `tests/ProviderSettingsChecks` exercise settings and
mocked HTTP request paths. They do not prove live support or compliance.
`PROVISIONAL oracle streaming validation recovery and history` in
`tests/ProvisionalIntegrationChecks` exercises synthetic explicit and automatic
oracle streams, disabled display, malformed IDs, interruption, rejection,
logging and history.
`PROVISIONAL creative streaming labels failures and automatic history` in
`tests/ProvisionalIntegrationChecks` checks synthetic explicit and automatic
creative modes, fragmented and repeated labels, buffered fallback, invalid IDs,
copy rejection, interruption, logging and history. These checks do not prove
live compatibility or narrative quality.
These offline checks do not establish live compatibility, grounding or secrecy.

### GPT-11 — ChatGPT composition is explicit and independently selected
The opt-in composer loads and refreshes saved credentials, checks the selected
slug against the visible account catalog and uses that model for composition.
It does not silently fall back to OpenRouter. The default remains unchanged.

**Tests:** `CLI-10 ChatGPT composition is independently selected`; `GPT-29
saved login composes using visible selected model`; `GPT-30 unavailable model
does not trigger composition`. These use mocked HTTP or offline processes;
Two user-recorded live sessions exercised composition, but broad provider
compatibility and grounding remain unverified.

## Hosting and operational tools

### UI-01 — Diegetic presentation follows workflow
Interactive startup displays the assembly informational version and provider
configuration without asserting connectivity. The shell labels reached search
and selection stages DOWSING and AUGURY, and labels scry responses and creative
modes without changing dispatch or workflow decisions. No-match does not display
AUGURY. A retired one-call option stops before lookup. A SCRY heading may
introduce a no-match response.

**Tests:** `shell presents reached lookup stages in order with trace details`;
`no-match presentation does not claim selection or composition`;
`TwoCallChecks`: `UI-HANDOFF no-match displayed and recorded before oracle`
and `UI-HANDOFF one oracle outcome before next CLI prompt` (both exercised
with `reject=False` and `reject=True`). These check the CLI at handoff and
after the oracle returns, not a headless subscription or a live provider;
`retired one-call stops before lookup`;
`speculation uses recent inquiry with an explicit heading`;
`speculation heading displays parsed query without options`;
`inferred speculation heading identifies origin and query`;
`apocrypha heading displays parsed query without options`;
`connection message is omitted for invalid or unavailable connect`;
`VERSION startup banner displays application version without build metadata`.
Provider-status variants have **no dedicated direct test**.

### UI-HANDOFF — Typed early-oracle presentation
Once a scry takes the automatic oracle branch, a consumer can observe the
effective inquiry, scry response, fallback reason, oracle start, final answer
or error, and ready in order without reading terminal text. Updates share a
turn ID; the two response IDs are distinct within that turn. This is not a
feed of all commands, provisional fragments, or session evidence.

**Tests:** `TwoCallChecks`: `UI-HANDOFF typed progress and outcome are ordered
within one turn` (`reject=False` and `reject=True`) checks the no-match path;
the empty-selection reason has no dedicated typed-feed assertion.

### UI-SESSION — Running inquiry observation
Attaching yields the current display state and subsequent revisions without
an attachment gap. Busy submissions add no turn, and detaching a view does
not stop the executing inquiry. Displaying the snapshot never reruns a command.
`TwoCallChecks`: `SESSION attachment captures handoff and busy submission
starts no turn` and `SESSION observers converge without gaps across oracle
success or rejection` exercise a gated synthetic no-match handoff.
`SESSION ordinary scrys present one final answer per turn without an oracle fallback`
checks two validated synthetic answers in the terminal and running-session view.
`SESSION automatic speculation follows factual answer within the turn` checks
the accepted factual answer and automatic speculation are ordered and share a
turn. `SESSION creative start is observable after factual answer` and
`SESSION creative outcome follows factual answer and preserves CLI` use a
gated synthetic composer for automatic speculation and apocrypha, including
success and handled failure. They check mid-call attachment, ordering, ready,
safe snapshot errors and CLI output. `SESSION trigger relationship failure is
diagnostic, preserves scry and returns ready` and `SESSION trigger relationship
failure allows later inquiry` exercise relationship-selection failure and
recovery without a creative call or roll. Automatic speculation requires an
insufficient scry, while automatic apocrypha requires a sufficient qualifying
scry; both cannot trigger from the same standard scry.
`SESSION slow subscriber detaches with error and reattaches to latest snapshot`
checks overflow recovery without replaying a command. `SESSION unexpected
failure before fragments is visible and sanitized` checks both scry and
explicit oracle: the task faults, the snapshot records a generic interrupted
response, and the session returns to ready. These are offline synthetic checks.
`SESSION factual error is typed and recoverable` (`lookup failure=False/True`,
`TwoCallChecks`) verifies distinct error kinds, safe display text, terminal
messages and ready state for a rejected factual response and a selector
throwing a handled lookup exception.
`SESSION factual fragment visible as provisional on attachment` and
`SESSION factual stream replaces provisional once` in `TwoCallChecks`
exercise a gated synthetic factual stream through accepted, rejected, handled
and unexpected failure outcomes. `SESSION continuation fragment is provisional
and excluded from history` and `SESSION continuation replaces provisional once`
cover the same lifecycle for automatic oracle, speculation and apocrypha with
gated synthetic adapters. They verify stable turn/response identity, replacement,
cleanup, and no duplicated terminal fragment; the existing provisional
integration checks cover mocked provider streams and history separately. These
checks do not establish live compatibility or grounding.
`SESSION explicit typed action preserves literal query and provisional mode`
and `SESSION explicit action streaming disposition` cover explicit oracle,
speculation and apocrypha, including success, rejection, handled and unexpected
failure, busy refusal and no duplicate terminal fragment. `SESSION explicit
oracle defaults without prior inquiry`, `SESSION explicit questionless
speculation uses latest query` and `SESSION unqualified apocrypha fails before
provider and returns ready` cover existing default and qualification behavior.
Earlier snapshots can retain provisional text.
`SESSION reports only reached factual stages` (`no hits=False/True`,
`TwoCallChecks`) verifies stage order on an accepted standard two-call lookup
and that a no-hit lookup does not claim later stages. Stage events carry no
raw trace details; other adapters need not emit every stage.

### UI-CONTRACT — Frontend dependency direction
The frontend-facing `IInquirySession`, snapshot and display types live in
`Scryer.Contracts`, which does not reference the engine. The application owns
the implementation and injects it into a frontend. `CONTRACT standalone
frontend surface passed` (`tests/ContractBoundaryChecks`) compiles and runs a
synthetic subscriber with only the contract project and checks its direct
assembly references. `CONTRACT engine implements frontend interface`
(`TwoCallChecks`) checks engine conformance. `CONTRACT frontend view excludes
engine passed` (`tests/FrontendBoundaryChecks`) checks the view assembly's
direct references; the executable's separate fixture host references the engine.
This project boundary is not an operating-system permission boundary.

### VERSION-01 — Application version identification
The CLI and desktop projects declare application version `0.6.5`; the standalone `--version`
command prints the full assembly informational version and exits before vault
compilation or shell startup, rejecting extra arguments. The banner uses the
same metadata without its `+` suffix. The SDK may include source revision
metadata, but it does not establish a clean tree or identify bundled vault
content. SQLite schema compatibility is versioned independently.

**Tests:** `VERSION standalone command reports full application informational version`;
`VERSION standalone command rejects extra arguments`;
`VERSION startup banner displays application version without build metadata`.
Desktop assembly and published executable version identification have **no dedicated test**.

### HOST-01 — Interactive control returns to the shell
The host dispatches commands until exit or end of input.

**Tests:** `HOST-01 interactive host routes explicit commands and stops at
exit`; `exit ends session`.

### HOST-02/03 — Package ownership controls cleanup
An owned temporary package is searchable and deleted on disposal; a supplied
existing package is not deleted. SQLite creation reserves its destination with
CreateNew before writing; on failure after reservation it attempts to delete that
file after disposing SQLite resources. A collision is never owned or deleted.
If deletion fails, an aggregate reports both failures and the file may remain.
Cleanup assumes the directory and reserved pathname are not concurrently replaced
by another actor; it is not a defense against hostile filesystem interference.

**Tests:** `HOST-02 compiled session package is searchable`; `HOST-02 owned
session package is removed on disposal`; `HOST-03 external packages are never
deleted`. `dotnet run --project tests/PackageCleanupChecks` checks `CLEANUP failed
compilation removes reserved partial package only`, `CLEANUP collision preserves
caller files`, `CLEANUP existing lease retains caller ownership`, `CLEANUP successful
compilation transfers ownership`, and `CLEANUP disposed owned package removed`.
The injected failure follows schema creation in a synthetic compilation. Deletion
failure, filesystem interference and forced termination have no dedicated tests;
these can leave files behind.

### CLI-01 — Development commands do not start a shell
Vault compilation and SQLite inspection run as separate offline processes;
inspection displays metadata rather than section text.

**Tests:** `CLI-01 vault compilation runs without starting an interactive
session`; `CLI-02 SQLite inspection reports matching metadata without raw text
or a shell`; `CLI-03 missing package fails inspection without starting a shell`;
`CLI-04 retired in-memory inspection does not start a shell`; `CLI-06 retired
selected-section compiler does not create a package`.

### CLI-02 — Interactive startup accepts a vault
The host can compile a selected vault and enter the shell.

**Test:** `CLI-05 interactive options still start the shell with a compiled
vault`.

### LOG-01 — Opt-in logging records the interaction
When enabled, the session log records entered text and normal output without
printing a second input echo to the terminal.

**Test:** `session log records user input and shell output without echoing input
twice`. The full file-lifecycle and redaction behavior has **no process test**.

## Release and future policy gaps

**Not yet established:** strict eligibility filtering, restricted metadata and
history tests, claim-level grounding, semantic spoiler prevention, speculation
provenance, navigation identities, cancellation, long-session consistency and a
verified single-executable package. See the [backlog](backlog.md) and the
[archived verification specification](archive/design_spec/04-verification.md).
