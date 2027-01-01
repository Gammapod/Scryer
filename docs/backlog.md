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

**Latest existing commit:** `54514d2` — graph prototypes; Avalonia 12 upgrade forthcoming.

## Now

### Recent research graph experiment

- An isolated `experiments/graphx-live-snapshot` synthetic snapshot experiment
  is available for review. It is not integrated; its README records offline
  checks, the synthetic layout substitution and unverified native behavior.
- An isolated `experiments/graphx-transition` synthetic transition spike is
  available for evaluation; it is not integrated. Its README records the narrow
  offline and Windows pointer evidence and unverified motion/accessibility gaps.
- Target: upgrade production Avalonia to 12 first, then evaluate and integrate
  GraphX as a replacement for only the current research diagram, retaining the
  existing citation detail and action flows and the existing session contract.
  The user prefers the revised synthetic GraphX prototype; this preference is
  not product approval. The uncommitted phase-1 upgrade uses Avalonia 12.2.2;
  graph integration remains future work. Review native behavior and release
  dependencies separately.
- Two isolated synthetic graph-library comparison prototypes are being
  evaluated separately from the desktop view. Their offline builds and
  limitations do not establish native interaction, accessibility or UX value.
  The user preferred Nodify as first shown; a subsequent GraphX-only revision
  addresses obscuring edge labels and input, with narrow Windows screenshot and
  simulated-pointer checks. User review and broader interaction remain open.
- The host exposes an experimental article graph for a future desktop view;
  review the contract and evaluate native rendering, accessibility, disclosure,
  and usefulness separately. This is not a claim of grounding. See
  [invariants](invariants.md#editorial-research-graph--recent-article-projection)
  for scope and offline verification.
- Citation article identities and recent-window node occurrence references are
  available in the host contract; coordinate frontend grouping and graph display,
  and separately test duplicate-title citation resolution and native interaction.
- The host now projects nullable citation recency in created runner packets for
  displayed nodes; visual fading remains an experiment, not implemented behavior.
  Evaluate its disclosure and usefulness separately; add focused older-than-window
  and ambiguous-identity checks.

## Next

### Editorial evidence selection and previews

- Desktop presents generated Null Readings with a distinct origin-based
  label in current responses and history. `FrontendBoundaryChecks` passes synthetic
  presentation checks; native rendering and interaction remain unverified.
- Evaluate candidate ordering and text-budget competition, especially history
  omitted when fresh previews consume the aggregate budget.
- Follow up with an experiment on more useful search-result presentation for
  Augury, including query-centered snippets. Evaluate selection and retrieval
  quality separately; existing snippet code and synthetic checks do not establish
  that previews improve relevance or grounding.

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
  disclosure, focus and real rendering; the opening has no Oracle suggestions.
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
