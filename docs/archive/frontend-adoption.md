---
purpose: "Temporary Windows-focused checklist for adopting Avalonia alongside the supported CLI."
when_to_read: "When planning or reviewing a desktop adoption checkpoint."
when_to_update: "At each adoption checkpoint; record evidence and unresolved decisions, not just completed code."
---

# Desktop frontend adoption: Windows checklist

This is a temporary migration checklist, not a release announcement. The user
has chosen Avalonia as the intended desktop frontend while retaining the CLI as
a supported interface. Preserve the approved visual direction; an unchecked item
is work or a decision, not permission to redesign it. The
[cross-platform matrix](cross-platform.md) tracks longer-term platform support.

## Architecture and scope

- [x] Establish an initial application-owned desktop executable and view; retain
  the synthetic hosts as development tools. The view depends on the typed
  contract, not terminal-output parsing or a duplicate workflow engine. This
  foundation retains experimental startup and is not a release.
- [ ] Define the supported CLI and desktop surfaces side by side. Inventory
  every command and option, including help, preview, exit, creative start labels,
  explicit record reads and key-bearing reads. Decide intentional differences
  with the user; add contract actions only where needed. Preserve deterministic
  commands, validated proposals, evidence boundaries and error recovery.
- [ ] Replace debug-only action controls with agreed player-facing controls,
  without assuming that the current presentation needs a visual redesign.
- [ ] Define ownership of session, package, provider, subscriptions and window
  state across startup failures and shutdown; keep the CLI independently usable.

## Windows startup and operational safety

- [ ] Provide in-window source/package selection, provider and exact model
  selection, settings and actionable errors. No implicit provider or model
  fallback; saved settings are not consent.
- [x] Bridge the saved supported provider and exact model into desktop startup,
  retaining explicit approvals and CLI settings for that standard path. Synthetic
  checks cover invalid selections and snapshot rechecks, not rendered error UI.
- [ ] Complete and verify the approved split: `--dev-compile` resolves
  launch working directory `Contents`; no-argument desktop startup uses an
  embedded precompiled package without compilation or fallback. Both retain
  approvals. Packaged-build verification and recovery remain open; bundling is
  not secrecy. The opt-in Windows settings host has an amber provider panel with
  credential-only connection and removal, separately approved exact-model changes,
  and separately authorized OpenRouter and ChatGPT discovery. ChatGPT refresh
  can leave a recovery marker on cancellation or failure.
  Frontend lifecycle, visuals and live OAuth remain under verification.
- [ ] Preserve explicit disclosure and approval before compilation and before
  starting a provider-backed session, including recipient, data, potential
  multiple automatic calls and cost. Decline must not start the corresponding work.
- [ ] Specify compilation warning inspection and recovery. Explain that compiled
  packages are plaintext and are not access control.
- [ ] Design temporary-package location, ownership, normal cleanup and
  crash/forced-termination recovery without deleting unrelated files. SQLite
  creation now attempts cleanup of its reserved partial file on ordinary failure;
  deletion failure and concurrent path replacement remain limitations.
- [ ] Decide close, wait and cancellation behavior. Drain accepted work before
  resource disposal; current drain can wait indefinitely and does not cancel.
- [ ] Review logging, provisional output, sensitive input and credential handling.
  Do not imply a secrecy guarantee.

## Experience and reliability

- [ ] Preserve scroll, focus, open-document and theme state as appropriate when
  snapshots update; address rebuilding controls, long transcripts and memory.
- [ ] Recover from subscription overflow by an explicitly tested reattachment
  strategy without resubmitting an action. Define scrollback limits separately.
- [ ] Review keyboard operation, screen readers, focus, contrast, scaling,
  resizing, error recovery and state/trace visibility with the user.
- [ ] Decide settings persistence and safe behavior when multiple CLI/desktop
  instances change settings; current stores can overwrite one another.

## Verification and release

- [ ] Keep named engine and CLI regression checks; add synthetic offline
  contract, host, failure, resource-ownership and UI interaction checks.
- [ ] Test real Windows input and rendering, long sessions, close during work,
  interruption and packaged builds; document what is actually observed.
- [ ] Assess and remediate the desktop dependency advisory
  [GHSA-xrw6-gwf8-vvr9](https://github.com/advisories/GHSA-xrw6-gwf8-vvr9),
  and verify patched runtime packs and dependency audit in shipped builds.
- [ ] Define versioning, installation, update and distribution procedures.
- [ ] With separate explicit authorization, evaluate live provider compatibility,
  disclosure, retrieval and output quality independently. Offline mocks do not
  prove any of these, and this checklist authorizes no provider calls or vault use.
- [ ] Update operational documentation, invariant-to-test traces and the
  [backlog](backlog.md) at each checkpoint; retire this checklist when its
  remaining items have an agreed home.

## Starting point

For user review, the independent `experiments/StartupPreview` opens the actual
startup window with fixture-only backend and session. Its banner distinguishes
simulated operations from production disclosures. Its headless factory check
and the separate window handoff check do not establish native input or pixels;
review these interactively before treating the startup experience as accepted.

The Windows `src/Scryer.Desktop` foundation connects the view to the shared
package workflow using exact saved ChatGPT selection and two in-window approvals.
Offline launcher checks now also cover saved-selection read failure, unsupported
provider rejection and preservation of the approved request when opening fails.
The asynchronous lifecycle and production backend stage both approvals and
cleanup in the startup window. Synthetic desktop checks raise actual startup
button events and exercise UI-thread close and handoff with an injected backend
and session window. They do not establish native input, rendered pixels, actual
application shutdown, the production session view or real compilation.
It is not a general desktop settings flow; live compatibility and real-vault
operation have not been verified by its offline checks. See
[desktop-host.md](desktop-host.md) for current limitations and
[inquiry-display.md](inquiry-display.md) for the session contract.
