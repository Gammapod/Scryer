---
purpose: "Avalonia frontend experience, integration and UX boundaries."
primary_audience: [scryer-ux]
when_to_read: "When changing or reviewing the desktop experience."
when_to_update: "When user-facing behavior or UX decisions change."
---

# Avalonia frontend

Avalonia is the intended desktop frontend alongside the CLI. The desktop
remains an experimental foundation, not a release. Synthetic probes are
development tools, not approval of final presentation.
The desktop view targets Avalonia 12.2.2; the upgrade has offline synthetic
build and lifecycle coverage, not comprehensive native input, visual or
accessibility verification.

## Implemented experience

The default workspace shows State, Scryer transcript and Input on the left,
and the Research Asterism and Selected Echo on the right. Four splitters resize
the columns and the adjacent panels. Debug controls are hidden initially and
can be revealed with Show debug controls. The research view updates from session snapshots.
Its graph distinguishes cited research, starting research and current offers.
It reports missing selections, truncation and stream
failure. The selected article lists host-resolved recent citation display items
and current offers, using the existing citation inquiry and offer selection flows.
It does not join packet turn numbers to transcript turn numbers;
missing identities and unavailable offers are not guess-matched. Selected-echo
links display the exact inquiry they will submit;
identical citation inquiries are shown once, without turn or response labels.
The transcript retains its original citation history.
The experimental graph uses stars for starting research and circles for other
articles. Cited nodes have a fill that fades across four
host-reported editorial-turn recency bands; uncited nodes are hollow. A dashed
outline marks a current offer independently of citation, and an outer ring
marks selection. Unknown age is stated in the selected echo and accessible
node label. Recency counts created
editorial packets since the latest accepted non-opening citation, not elapsed
time or unrelated actions; it may use retained history beyond the research
window. The selected echo gives the exact available age, including for an
offered node whose prior citation has left that window.
The experimental selectable GraphX diagram initially uses force-directed layout,
with dragging, pan, zoom, Fit graph and Fit recent research controls. The recent
fit targets latest-turn citations and current Oracle offers; it reports when
neither is available. Initial fitting and automatic recent fitting on visual
updates are subject to viewport interaction and layout timing. Later snapshot changes update the
existing graph incrementally: arriving elements fade in and departing elements
use noninteractive approximate drawings that fade out. After topology changes,
surviving nodes move toward a model-only force-directed target based on the
graph's edges, current positions and measured node sizes. This is not GraphX
FR/FSA and does not guarantee an overlap-free layout. Departing node drawings
retain the star or circle, dashed offer outline, fill and selected ring;
departing edge drawings include an approximate direction arrow. Labels can
overlap, and departing drawings can clip or differ from the real shapes and routed edges,
and automatic fitting does not guarantee that every node stays onscreen. A selectable text
list and a relationship list are currently hidden for the presentation
experiment, so they are not available as an accessibility fallback. Links use
the node symbol's circular connection point; stars use a circular-envelope
approximation. Parallel links can overlap visually; self-links are represented
by a star indicator. Edges incident to Suggested nodes are hidden visually,
including when those nodes are also cited, but remain in the graph for layout.
Package links are not
evidence or recommendations. This rolling view is not complete research history.
One Windows synthetic integrated-view probe observed selection, dragging,
same-title identity and offer-outline expiry; broader native interaction and
accessibility remain unverified.

`src/Scryer.Desktop.View` presents a pseudo-terminal transcript, not just chat:
input, generated output, record searches and opened records have distinct
presentations. A separate state panel shows activity and diagnostics; current
offers are distinct from historical output.

The prompt submits an editorial turn when the optional capability is available.
Up/Down navigate prompt history and restore an unfinished draft. Debug controls
offer Scour and Editorial modes and a theme picker; legacy inquiry modes are no
longer offered there. These controls are not the settled player-facing action
interface. The debug mode selection change has not been checked with native input.
Record results remain in transcript order; active rows can be selected and
previously opened documents reopened in an overlay. The user has accepted
removing the legacy related-topic choices from this desktop workspace; this does
not remove the underlying legacy session or CLI semantics.

Graph nodes are selectable for inspection, not direct offer activation. Only
host offers associated with a displayed node are actionable in Selected Echo;
offers omitted from or unresolved in the graph have no separate list. Earlier
Oracle lists are not retained or duplicated in transcript history. Selecting an
offer starts the host-owned ordinary
inquiry `Tell me about {label}`, not a direct source read or pinned evidence. The view
retains an unfinished prompt draft. Offer buttons are disabled while busy or
submitting, when the subscription fails, or when editorial capability is
unavailable or requires recovery; stale selections produce an error.
Selected Echo offer feedback belongs only to the uninterrupted selection that
initiated the action. Changing selection or losing it invalidates delayed
feedback, even if the same node is selected again; a retained selection can
receive its feedback across graph updates.
Accepted structured citations appear with their responses and persist in transcript
history. Citations with both titles are grouped by session-local article identity;
citations without an identity remain separate, even when titles match. Their
experimental links submit the fresh ordinary inquiry
`Tell me more about {article title}: {subsection title}`. Citations missing either
title remain plain text. A source without a heading uses its article title as its
subsection title. Both kinds of link show the exact inquiry in
their hint and use the existing availability and context-transfer flow; citation
links preserve the prompt draft as well. Neither kind pins a source, and labels
do not guarantee source relevance or factual grounding. Synthetic presentation
checks do not establish native interaction, rendering or accessibility.

Responses distinguish mode and provisional or interrupted output; legacy
responses can also be rejected. Editorial fragments are cumulative and use a
reveal effect. Application-authored Null Readings use an explicit origin to display
`[NULL READING]` in current and historical responses; static openings retain the
ordinary Scry label. The view does not infer origin from response text. A rejected editorial proposal produces a sanitized stage failure,
and any remaining provisional response becomes interrupted; earlier accepted
responses can survive. Final results replace provisional text. The state panel presents available progress,
including failures and skips. Where available, the provider settings panel
offers account and model operations with separate approvals; editorial identity
changes require explicit context-transfer confirmation.

The experimental Turn metrics button in Debug opens a read-only, session-local
report of up to ten finalized or interrupted editorial turns. Collection is
on by default and independent of stderr logging. The stage table compares the latest ended turn
with host-calculated medians from up to nine preceding ended turns, excluding
the latest; medians include sample counts and available failed or interrupted
observations. It presents stage and call durations, input/output tokens and
call-start-to-first-safe-provisional timing, with selected provider/model where
available. Missing samples are unavailable, not zero; multiple latest calls in
a stage are directed to the details rather than collapsed into one value.
An experimental stage-duration line graph uses the host's same bounded ten-ended-turn
snapshot, with one series per stage. Stage toggles rescale the shared y axis;
skipped or unavailable measurements are gaps, not zero. Measured observations
from failed and interrupted turns remain visible. Point buttons and a selectable
text list select a turn and stage; hovering a point also shows a tooltip. Details
show the observed stage status and duration and, for each call, its outcome,
provider, model, input, output, reasoning and cached tokens, and first safe
provisional interval. Unknown values remain unavailable, not zero. The details
also show the host-provided recent baseline medians and sample counts: these
cover preceding ended turns excluding the latest, so a historical selected turn
can itself be included. Stage duration samples can include skipped or failed
stages when a duration was observed. A selected point can expire as the bounded
snapshot rolls forward. An expandable secondary bar chart shows total
durations and outcome text for recent ended turns; bars start at zero and scale
relative to the longest shown. Duration measures runner time, not rendering.
Expandable recent-turn details include failed and interrupted
turns, stages and calls. There is no export or new provider call. The report
contains no transcript or source content and refreshes after editorial submissions and offer selections, on
opening, or by manual refresh. In-progress turns are excluded; timing and model
identity can reveal activity and configuration. Disabled collection and snapshot
failure are not distinguished. First safe provisional timing is not turn-entry
fragment timing, screen rendering or provider TTFT.

## Integration and UX boundaries

The view consumes the typed experimental `IInquirySession` contract in
`src/Scryer.Contracts`, not parsed CLI output or a duplicate workflow engine.
The host owns provider selection, authorization, startup and resource
lifetime. `Attach()` captures the initial snapshot and subscription together;
apply the snapshot first, dispatch updates to the UI thread and dispose the
subscription on close. Disposing observation does not cancel work. An overflowed
subscription can reattach to obtain the current snapshot; the current view
instead disables submission and requests a restart. Do not automatically
resubmit after a fault or reattachment.

Display history, current offers and bounded model context are distinct. Legacy
related and record menus use a menu ID and one-based choice; a stale ID leaves a
newer menu intact, and an invalid number consumes the matching menu. Editorial
offers instead carry one opaque ID per item, including duplicate labels. They
also expose the exact host-constructed `Inquiry`, submitted on selection; it is
an ordinary search, not a source pin. Accepted editorial responses and their
historical transcript entries expose `EditorialCitations` with a display label
 and nullable `ArticleTitle` and `SubsectionTitle`; null means unavailable, and an article without
 a heading uses its title as the subsection title. Titles are single-line presentation
 values and are not source identities; duplicate article titles can refer to different sources.
Offers expire on another accepted command or session drain, not on a timer; settings
changes alone do not dismiss them. A historical row does not authorize selection.
Record selection is keyless; explicit ID and key-bearing reads
are not exposed by this contract. Reopening a historical row displays its
retained body rather than making a fresh read or permission check.

Editorial responses are keyed by turn and mode, and cumulative snapshots replace
that response rather than append it. Read editorial availability again after
settings changes and before offering submission; it is not a snapshot update.
Transfer confirmation is bound to the question and exact provider identities,
and for offer selection to the exact offer. The view requests explicit approval
and passes the confirmation back only after approval; never automatically confirm
or retry it. Declining the dialog does not explicitly revoke the host token;
the view discards it. Capability changes are checked again before submission.
If the approved identities no longer match at runner start, the accepted action
returns `InvalidConfirmation` without a replacement proposal; the originating
offer is no longer current. The view must not automatically retry it.

Provisional text is unvalidated and may remain in
earlier snapshots. Stage diagnostics are observations, not verified reasoning
or evidence; acceptance and citations do not establish grounding.

Desktop startup requires separate source/package and session approvals; saved
settings are not consent. Provider-backed actions can transmit inquiries,
selected material and history, trigger multiple calls and incur cost. Explicit
offline startup has no provider. Closing waits for accepted work to drain;
there is no editorial cancellation control and blocked work can delay closing.
Packages and retained record bodies are not confidentiality guarantees.

## Verification and follow-up

`tests/FrontendBoundaryChecks` exercises contract and presentation behavior,
including link identity, enabled-state logic and prompt-history draft behavior,
and comparison metrics report state and value presentation with offline fixtures.
Its synthetic `CONTRACT turn duration chart presentation passed` and
`CONTRACT stage duration line chart points passed` and
`CONTRACT selected stage point details passed` checks exercise chart and selection
presentation data, not native interaction, rendering or accessibility; synthetic host checks cover parts of startup and
handoff. They do not establish native input, rendered pixels, accessibility,
production shutdown, published packaging, live provider compatibility,
grounding or disclosure safety. Use synthetic fixtures for routine checks;
real vault use and paid provider calls require explicit authorization.
Its `CONTRACT workspace panel minimum dimensions passed` checks the sizing
calculations, not native splitter interaction. The user manually tested and
accepted splitter behavior; this is not broader native or accessibility verification.
`CONTRACT research offer feedback selection ownership` checks synthetic selection
ownership, not end-to-end UI feedback or native interaction.

`src/Scryer.ResearchHarness` provides a separately launched synthetic
session host and an opt-in Windows native geometry probe of the actual view.
Windows runs exercised staged graph and action updates, connection-point
retemplating and coarse edge geometry using programmatic activation. It does
not establish real pointer input, dragging, focus, accessibility, visual quality
or backend validation. Its runner and platform prerequisites are documented in
the harness README; routine checks do not use a vault or provider.

The view follows transcript and state-panel updates when already near the bottom
and rebuilds transcript controls. Review accessibility, focus, contrast,
scaling, long transcripts, view-local state across updates, subscription
recovery, provider recovery and published builds. The static editorial opening
is implemented; see the invariant trace for its scope. Coordinate changes with the engine and authoring owners.
See [editorial workflow](editorial-workflow.md), [operations](operations.md),
[backlog](backlog.md) and [invariants](invariants.md).
