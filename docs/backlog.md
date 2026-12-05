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

**Latest commit:** `5c7182a` — separated model-facing composition evidence from
the broader knowledge-section contract.
Update this section at the next checkpoint to describe the most recent commit;
do not predict the hash of an uncreated commit.

## Now

**Public repository preparation:** staging copy is not yet audited or published.
Exclude private setting material, generated databases and legacy assets; review
remaining source, tests and specifications for setting-derived content before
creating a fresh history. Implement ChatGPT plan sign-in only after the provider
flow and credential storage are tested; eligibility remains unconfirmed.

**Investigate independently selectable providers.** The first evidence-boundary
slice is complete and tested. It does not implement eligibility rules or retain
source provenance with a completed answer; those remain future workflow needs.

1. **Local intent decisions:** an opt-in Ollama adapter for the documented
   [`/v1/systemone`](https://docs.ollama.com/capabilities/decision) choice API
   is implemented experimentally. Initial user testing found it fast and
   reasonably competent; broader accuracy and latency remain unevaluated.
   Keep it opt-in while focusing on text providers.
   Keep explicit commands deterministic and separate intent selection from
   argument handling. First use mocked transport tests for unavailable server,
   unsupported model/version, malformed or unexpected choice and safe recovery;
   then evaluate a local model on labeled Scryer inputs. Measure intent accuracy,
   argument preservation, ambiguity and cold/warm latency. Decisions are not
   automatically calibrated correctness guarantees. `tev1:0.8b` is a small
   candidate to benchmark, not an assumed quality baseline; verify its current
   license and download size. Preserve the current provider as the default
   until the experiment is reviewed.
2. **OpenRouter text BYOK:** the existing `OPENROUTER_API_KEY` already supplies
   a user's key, but composition is hard-coded to `openrouter/free`. Plan a
   configurable text model with explicit free/paid selection; keep the free
   default and never silently fall back to paid calls. Initially support the
   existing environment variable; investigate secure credential storage and
   [OpenRouter OAuth](https://openrouter.ai/docs/guides/overview/auth/oauth)
   separately if a user-facing login is needed. Test configuration, evidence
   boundary, errors and cost safety without live calls.
3. **ChatGPT plan login:** investigate the documented
   [Sign in with ChatGPT](https://developers.openai.com/siwc/token-sharing-open-source)
   plan-usage flow for open-source/local apps. Verify Scryer's licensing and
   eligibility before relying on it; the repository currently has no license
   file. A possible adapter needs its own consent/PKCE, secure token lifecycle
   and streamed Responses API handling. The current
   [preview restrictions](https://developers.openai.com/siwc/token-sharing-open-source/preview-limitations)
   require `store: false` and `stream: true`, and do not permit
   `max_output_tokens`; evaluate how to bound work without it. Test that flow
   and failure recovery with mocks first; validate structured output support
   and account eligibility in a separate user-authorized live experiment. Do
   not reuse OpenCode's credentials, treat an API key as a Plus login, or assume
   the plan covers a dedicated decision API.

**Cross-cutting:** select intent and composition providers independently;
provider choice must not weaken command validation or the evidence projection.
No silent remote, paid or subscription fallback. Handle unavailable providers
without losing the shell. Never log secrets. Do not implement a generic
provider framework until a second real adapter demonstrates the required seam.

## Next

- Use the evidence boundary to improve task-specific context assembly and
  evaluate grounding and narrow scope without exposing retrieval internals.
  Design internal evidence references and eligibility policies when those
  workflows need them; do not treat model-generated IDs as source provenance.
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
- **Session and speculation:** actual labeled speculation with optional user
  direction; automatic model-initiated speculation where appropriate;
  provenance-aware history and tests preventing hypotheses from becoming canon.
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
- **Authoring agent:** consider a setting-author scope that can work with vault
  Markdown and an author-facing behavior contract without implementation access.
  Agent permissions and inherited context must be verified; this is not yet
  configured.
- **Deferred concepts:** source precedence and conflicting claims, mundane
  definitions, rumors, illustrations, session persistence and a reusable
  runtime. Decide each from demonstrated product needs.
