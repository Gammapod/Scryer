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

## Implemented experience

`src/Scryer.Desktop.View` presents a pseudo-terminal transcript, not just chat:
input, generated output, record searches and opened records have distinct
presentations. A separate state panel shows activity and diagnostics; current
offers are distinct from historical output.

The prompt submits an editorial turn when the optional capability is available.
Up/Down navigate prompt history and restore an unfinished draft. Debug controls
offer Scry, Oracle, Speculation, Apocrypha, Scour and Editorial modes and a theme
picker; these controls are not the settled player-facing action interface.
Record results remain in transcript order; active rows can be selected and
previously opened documents reopened in an overlay. Related-topic buttons
represent current offers.

Responses distinguish mode and provisional or interrupted output; legacy
responses can also be rejected. Editorial fragments are cumulative and use a
reveal effect. A rejected editorial proposal produces a sanitized stage failure,
and any remaining provisional response becomes interrupted; earlier accepted
responses can survive. Final results replace provisional text. The state panel presents available progress,
including failures and skips. Where available, the provider settings panel
offers account and model operations with separate approvals; editorial identity
changes require explicit context-transfer confirmation.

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

Display history, current offers and bounded model context are distinct. Use
the current opaque offer ID and one-based choice; a historical row alone does
not authorize selection. A stale ID leaves a newer offer intact; an invalid
number consumes the matching offer, and another accepted action dismisses
existing offers. Record selection is keyless; explicit ID and key-bearing reads
are not exposed by this contract. Reopening a historical row displays its
retained body rather than making a fresh read or permission check.

Editorial responses are keyed by turn and mode, and cumulative snapshots replace
that response rather than append it. Read editorial availability again after
settings changes and before offering submission; it is not a snapshot update.
Transfer confirmation is single-use and bound to the question and exact provider
identities; never automatically confirm or retry it.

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

`tests/FrontendBoundaryChecks` exercises contract and presentation behavior
with offline fixtures; synthetic host checks cover parts of startup and
handoff. They do not establish native input, rendered pixels, accessibility,
production shutdown, published packaging, live provider compatibility,
grounding or disclosure safety. Use synthetic fixtures for routine checks;
real vault use and paid provider calls require explicit authorization.

The view follows transcript and state-panel updates when already near the bottom
and rebuilds transcript controls. Review accessibility, focus, contrast,
scaling, long transcripts, view-local state across updates, subscription
recovery, provider recovery and published builds. Selectable editorial Oracle
results and the opening turn are planned,
not implemented UX. Coordinate changes with the engine and authoring owners.
See [editorial workflow](editorial-workflow.md), [operations](operations.md),
[backlog](backlog.md) and [invariants](invariants.md).
