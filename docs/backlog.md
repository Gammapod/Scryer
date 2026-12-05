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

**Latest commit:** `3a9904d` — initialized the public repository with a fresh
history, MIT licence, example corpus and experimental Ollama decision adapter.

## Now

**ChatGPT plan text composition:** implement the documented
[Sign in with ChatGPT](https://developers.openai.com/siwc/token-sharing-open-source)
flow as an opt-in alternative, independently of intent parsing. Scryer is now
MIT-licensed and public; actual account and preview eligibility remain to be
verified, not assumed.

1. Implement dynamic registration, browser consent, PKCE, ID-token and scope
   validation, stable host identity, and protected local credential storage,
   refresh and sign-out. Never reuse OpenCode credentials or log tokens.
2. Add an independently selected composer using the account's available model
   catalog and streamed Responses API. Preserve the narrow evidence boundary.
   The [preview restrictions](https://developers.openai.com/siwc/token-sharing-open-source/preview-limitations)
   require `store: false` and `stream: true` and exclude `max_output_tokens`;
   design bounded failure and cancellation handling accordingly.
3. Test consent, security, request shape, streaming, limits and recovery with
   mocks first. Verify structured output and account eligibility in a separate
   user-authorized live experiment. Treat subscription usage explicitly; never
   silently fall back to it or to paid API calls.

Checkpoint: an experimental Windows `--chatgpt-login` command connects browser
consent, loopback callback, token exchange, identity validation and DPAPI
credential storage. A user-reported live first login and two manual sessions
succeeded, including shallow and deep ChatGPT composition. It
now supports same-account reauthorization and revocation-based sign-out with
mocked tests; those operations and non-Windows storage remain unverified or
unimplemented respectively. Multiple account selection is not implemented.

The composer, streamed-response reader and request builder
have offline checks for bounded processing, preview request fields and evidence
ID validation. The authorization helper prepares PKCE and validates callback
fields. Token exchange checks the granted plan scope and the ID-token verifier
and fixed-endpoint JWKS retrieval have local signing-key and mocked HTTP tests.
The single-use loopback callback listener has local HTTP tests. Account-specific
model listing, Windows token refresh and explicitly selected ChatGPT composition
are wired with mocked tests. Two recorded sessions exercised live composition
and structured output; live refresh, full SSE conformance and broad model
quality remain unverified. A successful rotation
followed by a local write failure can require reauthorization.

Next for guide alignment: provide account selection and appropriate consent-declined
handling, and evaluate live refresh/reauthorization/sign-out separately. The
local-only sign-out fallback and token cleanup after terminal refresh errors
remain unimplemented.
Composition, catalog and token HTTP failures now report bounded safe status,
recognized codes and request IDs; unknown provider messages remain private.

**Cross-cutting:** select intent and composition providers independently;
provider choice must not weaken command validation or the evidence projection.
No silent remote, paid or subscription fallback. Handle unavailable providers
without losing the shell. Never log secrets. Do not implement a generic
provider framework until a second real adapter demonstrates the required seam.

## Next

- **OpenRouter text BYOK:** explicit model selection and paid consent are
  implemented with mocked checks; retain the free default. Evaluate current
  pricing, spending limits and live behavior only with user consent. Investigate
  OpenRouter OAuth separately if a user-facing login is needed.
- **Local intent decisions:** keep the experimental Ollama adapter opt-in.
  Initial user testing found `tev1:0.8b` fast and reasonably competent; evaluate
  routing accuracy, ambiguity, argument preservation and cold/warm latency on
  labeled inputs before considering a default change.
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
