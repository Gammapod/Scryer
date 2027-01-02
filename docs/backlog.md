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

**Latest existing commit:** `af760fd` — Added some error messages.

## Now

- Desktop bundled builds now accept `-Vault` as an alternative to `-Package`;
  synthetic mocked script checks and a real synthetic fixture publish cover the
  build path. Published desktop launch and clean-machine behavior remain unverified.
- The optional session application-version contract is implemented and covered
  by offline desktop host checks; frontend presentation and packaged version
  metadata remain to be verified separately.

### User-prioritized graph follow-up

The current workspace places State, Scryer and Input alongside the research
asterism and selected echo. The user manually tested and accepted its splitters,
and accepted removal of legacy related-topic choices from the desktop view.
Broader native and accessibility verification remains open. Changes at this
checkpoint are not yet a commit.

1. Simplify the citation API: the view now consumes host-projected
   `ResolvedCitations` rather than joining runner turns to the transcript.
   Synthetic host and frontend checks cover the boundary; a non-pointer native
   synthetic probe also checks a selected citation refresh. Verify mixed actions,
   wrong-subsection cases and real input separately. Focused synthetic
   host checks now cover partial failure, provisional/rejected output and equal
   citation labels on distinct articles; graph omission for ambiguous mappings
   remains untested at the session boundary.
2. Continue separating view responsibilities: a pure reconciliation planner and
   UI-thread-confined layout request ownership are extracted, while broader
   lifecycle and interaction work remains.
3. Maintain the synthetic harness in `src/Scryer.ResearchHarness` and portable
   checks in `tests/ResearchHarnessChecks` for repeatable interaction checks.
   The typed synthetic session uses the public session window and an opt-in Windows
   geometry probe. Its non-pointer assertions have passed in multiple Windows runs with
   synthetic data; pointer/drag, accessibility and screenshot interaction checks
   remain unimplemented.

### Recent research graph experiment

- The experimental desktop research diagram already uses GraphX and Avalonia
  12.2.2, retaining the citation detail and action flows and the session contract.
  This implementation is not product approval or a release-readiness claim.
  Review native behavior, accessibility and release dependencies separately.
- Local, untracked synthetic graph-library and transition experiments are
  historical comparison work, not dependencies of the implemented diagram;
  their source and evidence are not guaranteed to be present in a checkout.
- The host exposes an experimental article graph consumed by the desktop view;
  review the contract and evaluate native rendering, accessibility, disclosure,
  and usefulness separately. This is not a claim of grounding. See
  [invariants](invariants.md#editorial-research-graph--recent-article-projection)
  for scope and offline verification.
- Citation article identities and recent-window node occurrence references are
  available in the host contract; coordinate frontend grouping and graph display,
  and separately test duplicate-title citation resolution and native interaction.
- The host projects nullable citation recency in created runner packets for
  displayed nodes; the experimental view uses recency bands for fading.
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

- OpenRouter discovery now exposes conservative indicative pricing metadata to
  the host contract; frontend integration and live schema/billing verification
  remain separate. Zero token rates alone are not classified as free.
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

- Evaluate the implemented graph and selected-echo Oracle follow-up controls, especially accessibility,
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
