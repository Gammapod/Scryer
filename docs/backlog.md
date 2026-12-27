---
purpose: "Current work queue and dependencies, not a development diary."
primary_audience: [scryer-dev, scryer-designer, scryer-ux, scryer-author]
when_to_read: "Before choosing or planning work."
when_to_update: "When priorities or dependencies change, and at each checkpoint or commit boundary."
---

# Backlog

This queue separates planned work from implemented behavior. The previous
full backlog, including uncommitted notes and historical checkpoints, is
preserved in [archive/backlog.md](archive/backlog.md). Consult
[invariants](invariants.md) for established boundaries and named tests.

## Previous

**Latest existing commit:** `5b3f02d` — documentation cleanup.

## Now

### Documentation migration

- Deeper pass extracted current editorial, frontend, provider-recovery,
  compilation and author-facing details from archived manuals. The archive
  remains historical, not a current source of truth. Review the migrated
  references with the user before treating cleanup as complete; preserve
  operational warnings and named invariant-to-test traces.
  Verification: 25 `EditorialRunnerChecks` pass offline; active documentation
  links and anchors and the archive inventory were checked. No live provider
  or vault evaluation was performed.
- Once documentation cleanup is complete, plan deprecation and removal of the
  old scry commands and routing rules in favor of the editorial workflow. They
  remain implemented until separately changed and verified. Preserve explicit
  command semantics, consent, recovery and evidence boundaries during migration.

### Editorial opening turn

- Provisional `src/Scryer/prompts/editorial/turn_0.md` exists but is not loaded,
  displayed or included in packet history. Implement a promptless turn-zero
  packet with package-resolved seed evidence and authored Oracle suggestions,
  then project it to the frontend. Preserve first-user-turn numbering and
  distinguish static copy from validated model output and actual diagnostics.
- Use synthetic checks for missing or ambiguous articles and
  history/projection behavior; coordinate presentation with UX. Resolve seed
  choices with the author; do not invent canon or modify vault articles.

### Editorial topic resolution (in progress)

- CLI editorial turns now show read-only Oracle topic labels and resolved
  citation labels, using exact packet source identities and the response
  stage's own projection. Missing or ambiguous mappings show `Source unavailable`;
  labels are not identities, and duplicate titles remain distinct entries.
  The desktop session now projects those read-only citation labels, retains
  them with accepted transcript responses, and exposes Oracle topic labels in
  the latest editorial snapshot. The Avalonia view displays actionable current
  offers as numbered links; earlier Oracle lists are not retained.
- The session now supplies session-owned opaque Oracle offers and a
  select-to-follow-up path. Fake-session checks cover settings-gate busy,
  offer argument forwarding and pre/post-dispatch recovery routing.
  Selection must start a normal editorial follow-up using the topic as the
  inquiry: Dowsing and Augury find and select evidence as usual. Do not pin,
  directly open, or automatically promote the suggestion's original source.
  Opaque offer identity guards against stale or substituted choices, not source
  selection. Preserve disclosure and context-transfer approval. Test that the
  selected inquiry goes through normal search and validated Augury even when
  titles collide. Keep citation clickability undecided; coordinate UX and designer.
  Turn-zero suggestions are separate because turn zero is not implemented.
- Verification: 27 runner checks, 13 editorial package checks, focused
  `EditorialDesktopChecks` and 11 `FrontendBoundaryChecks` pass
  offline, including stage-local resolution, CLI output, session projection,
  late attachment, historical citations and presentation logic. The normal output-directory build
  was blocked by an already-running Scryer process; the desktop checks passed
  using an isolated output directory. Existing NU1903 and CS9113 warnings remain.
  No provider or vault was used. On this review, `DesktopHostChecks`,
  `ProviderCoordinatorChecks`, `FrontendBoundaryChecks` and
  `EditorialDesktopChecks` passed with isolated output directories; these do
  not directly test native controls. A
  concurrent editorial-check build hit an intermediate output file lock, then
  passed when rerun sequentially.
- Desktop transfer approval is rechecked against exact prior and destination
  identities at runner start; late changed-selection outcomes fail closed with
  `InvalidConfirmation`, without a new proposal or retry. `EditorialRunnerChecks`
  (28/28), `EditorialDesktopChecks`, and `DesktopHostChecks` pass offline with
  isolated output directories, including deterministic boundary races and
  synthetic pre/post-dispatch recovery. The legacy public runner boolean
  overload and uncoordinated selection changes after runner start do not receive
  that boundary guarantee.

## Next

### Provider settings and recovery

- Review and test the desktop provider panel, model configuration, frontend
  lifecycle, discovery and recovery. Extend synthetic checks for the editorial
  settings gate and run broader offline regression checks. Live OAuth, real
  provider compatibility and visual behavior remain separately unverified.
- Design independently verifiable recovery for ambiguous credential and
  configuration writes; there is no automatic retry or in-app marker clear.
  The stores are not atomic. Cooperative leases do not control old binaries,
  direct APIs or hostile processes; do not bypass recovery through another
  entry point. Account refresh failures can require recovery.
- Keep exact provider/model selection and separate approvals. An automatic
  budget default would require a maintained provider-specific policy for
  prices, freshness and availability; until then retain the saved exact choice
  or ask the user. OpenRouter local key removal is not remote revocation.
- Review dependency advisories, packaged operation and patched runtime packs
  separately before distribution; local tests do not establish release safety.

### Selectable editorial Oracle follow-ups

- Evaluate the implemented Oracle follow-up controls, especially accessibility,
  disclosure, focus and real rendering; turn-zero suggestions remain
  unimplemented.
  A selected topic is an ordinary inquiry, not a direct file lookup or a
  guaranteed evidence source. Evaluate ranking and usefulness separately.
- Review stronger provider binding for uncoordinated direct callers and changes
  after runner start; cooperative settings coordination is not a hostile-process
  guarantee.

### Records in editorial Augury and Oracle

- The user intends sessions to track accessed records; accessed records should
  be available as separately labeled Augury evidence, while Oracle should
  offer both accessed and unaccessed records. This is direction, not implemented.
- Design how records become Augury evidence and Oracle results, including
  identity, source attribution, opened versus unopened material, disclosure,
  eligible content and safe selection. Coordinate with designer and UX; avoid
  treating graph edges as evidence of a claim or inventing record permissions.
- The existing mixed-graph legacy Oracle can expose unopened record types and
  relationships and opened record metadata. That does not establish that
  editorial Augury consumes record bodies or that editorial Oracle offers
  selectable records. Current Markdown records are plaintext, not access control.

## Later

- If puzzle-gated records are pursued, specify authoring, matching, failure,
  recovery and pre-/post-opening disclosure. A game mechanic is not encryption.
- Task-focused model and retrieval evaluation, save/load, and session research
  inventory remain ideas in the [archived backlog](archive/backlog.md), not
  committed designs. Assess retrieval, generation and provider compatibility
  separately; synthetic checks do not prove grounding or confidentiality.
