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

**Latest existing commit:** `acbca9f` — Visual polish.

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

- Design and implement selection of editorial Oracle results as frontend
  follow-ups, including turn-zero suggestions. Coordinate UX and the session
  contract: define opaque identity, stale-offer invalidation, duplicates,
  accessibility, selection semantics and disclosure.
- The legacy related-topic menu already has shell-owned choice IDs; it is not
  evidence that editorial Oracle selection is implemented. Evaluate ranking
  and usefulness separately from synthetic interaction checks.

### Records in editorial Augury and Oracle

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
