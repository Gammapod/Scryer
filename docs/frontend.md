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

The latest editorial turn's actionable Oracle results appear in Current Offers
as numbered, underlined button links; earlier Oracle lists are not retained or
duplicated in transcript history. Selecting one starts an ordinary editorial
inquiry using its label, not a direct source read or pinned evidence. The view
retains an unfinished prompt draft. Offer buttons are disabled while busy or
submitting, when the subscription fails, or when editorial capability is
unavailable or requires recovery; stale selections produce an error.
Accepted citation labels appear with their responses and persist in transcript
history. Citations are read-only; their future click behavior is undecided.
Labels do not guarantee source relevance or factual grounding.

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

Display history, current offers and bounded model context are distinct. Legacy
related and record menus use a menu ID and one-based choice; a stale ID leaves a
newer menu intact, and an invalid number consumes the matching menu. Editorial
offers instead carry one opaque ID per item, including duplicate labels. They
expire on another accepted command or session drain, not on a timer; settings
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
with offline fixtures; synthetic host checks cover parts of startup and
handoff. They do not establish native input, rendered pixels, accessibility,
production shutdown, published packaging, live provider compatibility,
grounding or disclosure safety. Use synthetic fixtures for routine checks;
real vault use and paid provider calls require explicit authorization.

The view follows transcript and state-panel updates when already near the bottom
and rebuilds transcript controls. Review accessibility, focus, contrast,
scaling, long transcripts, view-local state across updates, subscription
recovery, provider recovery and published builds. The editorial opening turn
remains planned, not implemented UX. Coordinate changes with the engine and authoring owners.
See [editorial workflow](editorial-workflow.md), [operations](operations.md),
[backlog](backlog.md) and [invariants](invariants.md).
