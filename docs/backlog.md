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

**Latest commit:** `691aa82` — added ChatGPT subscription login and configurable
composition providers.

## Now

**Explore the inquiry experience.** Extend the state machine and refine search,
commands and scry options toward the intended user experience. Start by
reviewing the current shell and `Search → Assess → Compose → Validate` workflow
against the proposed lifecycle in [functional specification §3](design_spec/02-functional.md#3-inquiry-lifecycle-proposed-state-machine).
Choose the next small user-visible slice with the user before treating draft
state names, command grammar or transitions as implemented or settled.

- Preserve deterministic explicit commands, validated model proposals, user
  control, failure recovery, the evidence boundary and explicit provider choice.
- Evaluate search and response behavior separately: use representative inquiries
  and observable traces, and distinguish no result, weak results and provider
  failure. Do not treat mock checks as proof of relevance or grounding.
- Evaluate the new automatic depth and full-article selection on representative
  inquiries. This explicitly overrides the draft's match-count-independent
  depth policy; do not treat the experimental rule as verified model quality.
- Review the experimental compiled topic graph and its unresolved-link warnings
  against the vault before designing bounded model-requested link following.
  `--experiment-navigation` now demonstrates a scripted, synthetic-only two-hop
  semantic-relationship loop, including incoming and outgoing edges, with
  application-validated handles, cycles and limits; it is not wired
  to scry or a provider. `--experiment-package-navigation` also starts from
  ranked package search and follows the first compiled edge deterministically;
  this is not relevance-based selection. The opt-in `scry ... --edge-walk`
  now connects bounded two-hop navigation to the selected provider, with
  retrieved authored IDs in the trace when safely identifiable; mocked tests do not
  establish live compatibility, quality or disclosure safety. Evaluate only
  with user consent and review disclosure boundaries.
- Review the separate experimental v5 semantic relationship tables and
  sidecar warnings with authored material using the offline relationship search
  report; review its experimental opt-in scry use. Synthetic tests do not prove
  semantic correctness or source authority.
- Review full-article evidence size, author-facing content and disclosure risks
  before broader use; no publication or eligibility policy is implemented.

## Next

- **Provider follow-up:** ChatGPT login and explicitly selected composition work
  in initial user-reported Windows sessions. Live refresh, reauthorization and
  sign-out remain unverified; multiple accounts, consent-declined handling and
  non-Windows credential storage are not implemented. Preserve registration
  recovery and never log secrets. OpenRouter supports the environment key and
  explicit model selection with paid consent; verify pricing and live behavior
  only with user consent. Investigate OpenRouter OAuth separately.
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
- Define a small labeled retrieval evaluation set, including weak matches,
  aliases, multiple subjects, ambiguity and no result. Assess SQLite ranking
  independently from generated-answer quality.
- Continue the incremental v2 architectural cleanup where concrete tests and
  responsibilities justify it. Avoid a generic workflow or agent framework.

## Later

- **Scry depth and retrieval arguments:** experiment with choosing shallow or
  deep treatment from natural language, including whether specificity should
  imply depth. Compare deterministic and model-assisted search-term selection
  while preserving the original inquiry for composition. Initial small local
  depth tests were unreliable; evaluate representative cases before wiring in.
- **Session and speculation:** evaluate the experimental labeled speculation
  with and without direction on live sessions; compare past scry output against
  the optional past-evidence, new-search and custom-opening options. Explore
  random opening phrases and
  automatic speculation later. Strengthen provenance-aware history and tests
  preventing hypotheses from becoming canon.
- **Inquiry and navigation:** subject/aspect resolution, false premises,
  ambiguity, related-topic menus and back navigation. Allow for bounded
  model-requested operations such as following authored links; runtime
  validation and state remain application-owned.
- **Knowledge and policy:** stable identities, heading context, link resolution,
  diagnostics policy and contextual glossary handling. Compile Markdown and
  frontmatter by default; author-facing material is currently an authorship
  concern. Explore explicit access and epistemic metadata later. If restrictions
  are introduced, filter content and metadata before model access.
- **Settings and distribution:** support another vault without a general
  plug-in framework; verify an executable containing the package and resources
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
- **Authoring agent:** consider a setting-author scope that can work with vault
  Markdown and an author-facing behavior contract without implementation access.
  Agent permissions and inherited context must be verified; this is not yet
  configured.
- **Deferred concepts:** source precedence and conflicting claims, mundane
  definitions, rumors, illustrations, session persistence and a reusable
  runtime. Decide each from demonstrated product needs.
