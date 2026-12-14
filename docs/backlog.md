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

**Latest commit:** `2cfb62a` — llm streaming.

## Now

**Review the unlisted experiment:** newly compiled packages exclude unlisted
articles from search until session unlock while retaining oracle graph visibility. Explicit authored
prerequisites unlock for the session after validated scry evidence encounters;
unlocked bodies are not automatically supplied as evidence. Review metadata
warnings, existing package rebuilds, discovery diagnostics and usability separately.
Offline checks do not establish live grounding or secrecy; live evaluation
requires consent. This is distinct from the unapproved secret-article proposal.
`research` now lists cumulative selected evidence articles and separately unlocked
unlisted articles locally. Review normal search relevance and subsequent evidence
reuse after unlock separately; synthetic checks include `SESSION-SEARCH locked
excluded`, `SESSION-SEARCH unlocked eligible offline and locked excluded`, and
`RESEARCH inventory cumulative and distinguishes unlocked` in `TwoCallChecks`.
Inventory records supplied evidence even on failed or rejected compositions;
the `INVENTORY` synthetic checks exercise those cases and discovery isolation.
Both oracle fallback preview paths now omit unlisted bodies conservatively.

**Security follow-up:** `Microsoft.Bcl.Cryptography` is directly pinned to
10.0.16 for CVE-2026-128145; the application package audit reports no vulnerable
packages with the current sources. The local .NET 10 runtime observed during
review was 10.0.11, within the advisory's affected range. An upgrade to SDK
10.0.405 was started but was not confirmed; it may require a Windows UAC
approval. When the user is back at the computer, complete the upgrade and verify
the installed SDK and runtime (10.0.16 or later), then update the `global.json`
SDK pin and rerun checks. Verify patched runtime packs in rebuilt self-contained
feedback executables before distribution. Offline tests do not establish
exploitability or patch deployed builds.

**New authoring-aware directions for product review.** These are proposed
features, not implemented behavior or an approved metadata schema. Their relative
priority and interaction with the existing work below remain to be decided.
Any vault metadata or article changes require separate author coordination and
user authorization.

1. **Secret articles:** explore a `secret` label for information known to few
   in-universe or otherwise protected. The initial proposal permits selection
   only when the secret article is the top search result, permits oracle graph
   visibility from an adjacent explored node, and permits answers when the user
   searches directly for its contents. Define what constitutes a direct search,
   how section-level ranking maps to an article, and how the selection rule
   applies to one-call scry, prior session evidence, oracle previews, menus and
   creative modes. A top rank alone does not establish user intent or provide
   access control; graph labels and excerpts can themselves disclose information.
2. **Truth and familiarity:** explore separate authored scores for how true and
   how widely known information is. The initial proposal boosts well-known
   information in search and favors true information in factual synthesis.
   Decide scale, defaults, granularity, conflict handling and how such metadata
   may be disclosed or supplied to a provider. These are authored editorial
   inputs, not facts that search scores or the application can independently
   establish. Evaluate retrieval and synthesis separately.
3. **AetherNet files:** explore a separate deterministic protocol for exact
   retrieval and display of authored in-universe messages, broadcasts and other
   files, using exact filenames, passwords or similar discovery mechanisms.
   Define commands, file format, matching, credential handling, failure behavior
   and whether or how retrieved text enters later scry context. Exact display
   is intentionally distinct from mediated encyclopedia answers; local
   packaging and passwords do not guarantee secrecy against a local user.

The portability premise also needs validation: an experiment now derives generic
semantic associations from resolved wiki links with unique authored endpoint IDs,
while preserving the separate authored-link graph and sidecar provenance. Ordinary
scry does not walk either graph, but oracle, menus and apocrypha can use these
associations. Review synthetic results, identity exclusions, disclosure and
graph-size limits before promising arbitrary-vault compatibility. Link parsing is
not a complete Obsidian implementation.

Review the static greeting as separately labeled interface context for selector,
factual synthesis and oracle. Search still uses the literal inquiry; evaluate
first-turn references and grounding separately with consent.

The default scry selector instructions now live in `src/Scryer/prompts/scry-selection.md`,
with wording preserved; evaluate selection quality separately as below.

Review the experimental `preview-oracle` structured scry provenance
and one-hop supporting neighborhood report. Synthetic checks cover recording-time association,
gaps, graph bounds and privacy; evaluate its usefulness, disclosure and limits
separately. The explicit oracle now sends the same structured report to the selected
provider. No live provider or vault
review is implied. Evaluate pathway-first readability, bounded disclosure, shared
neighbor connections and substantive source selection.

Review the explicit `oracle [query]` experiment alongside `preview-oracle` and the
synthetic packet fixture. The explicit command sends bounded graph metadata and
validated-scry or compiled Orr source previews to the
selected provider, also automatically on no candidates or empty selection. Offline mocked checks do not
establish provider compatibility, semantic quality or disclosure safety. Evaluate
live only with consent. First-turn fallback
now targets the explicit authored ID `galaxy.orr`; verify with consent in a
future interactive review.

Review the experimental terminal presentation in an interactive transcript:
boot framing, bracketed labels, bullet traces, response spacing and Unicode
legibility. These are presentation changes, not new workflow stages.

Review the experimental related-topic menu in an interactive transcript, including
ranking, duplicate titles and disclosure after scry and explicit or automatic oracle;
oracle uses a local search of its effective query and report anchors. Offline
tests do not establish relevance or disclosure safety.

Application version `0.5.0` is declared in the project; `--version` reports the
informational version. Decide prerelease labels and release/tag policy before
distribution; clean-tree verification, tag agreement and published-build version
checks are not implemented. A source revision does not identify the bundled vault.

Review the color trace's sufficiency and filtered apocrypha evidence count in
an interactive transcript; neither value establishes narrative quality. The
apocrypha roll threshold is now more than four items; review its frequency.

Review the revised early-stop experiment: no search candidates or an empty selector
result immediately invokes oracle without entering color or rolling. After unlock,
each invocation raises speculation chance by five percentage points, capped at 100%;
apocrypha chance is unchanged.
It sends graph metadata and excerpts and can incur provider costs. Evaluate output,
disclosure and cost separately with consent.

Questionless speculation and apocrypha now reuse the latest recorded exchange's
query, including during automatic color; review this behavior in an interactive
session. Explicit `--new-search` still requires a supplied question.

**Diegetic UI and shared context, in priority order.** The user wants the
existing interface and provider-facing experience to share a diegetic framing.
The first wrapper is implemented for review; the shared provider context is
being reviewed:

1. Review the diegetic boot, command and workflow-stage presentation in an
   interactive transcript. It wraps existing workflows; dowsing and augury
   are proposed interface labels, not established canon.
2. Review the shared session context experiment: factual scry now receives
   recent exchanges and prior validated-scry evidence, which may support the
   answer, while its prompt excludes generated history as source evidence. The
   selector also receives recent queries and kinds and all recent scry responses,
   but not creative responses or prior evidence. Evaluate whether that improves
   follow-up selection without treating generated responses as source evidence.
   Speculation and apocrypha retain their existing evidence policies, including
   apocrypha's relationship filter. Scry has a shared context budget; creative
   evidence still has no aggregate cap. Evaluate mixed-mode contamination,
   disclosure, relevance and cost separately from offline prompt-assembly tests.
   Further boot/intro framing is a product idea. Live provider evaluation
   requires explicit consent.

   A behavior-preserving internal context owner now labels investigation prompts,
   told responses and selected evidence separately; existing task-specific
   projections and provider payloads remain the comparison baseline. Offline
   checks do not replace the mixed-session review.

The evaluation work below remains important but follows these priorities.

**Evaluate two-stage scry.** Default scry now selects and composes separately,
with aliases, bounded introductions and subject-aware candidates from existing
lexical hits; scry no longer walks edges. Offline checks do not establish retrieval
quality, grounding or provider compatibility. Compare query-relevant selection
  windows with the current leading excerpts. An initial offline
  [window probe](search-experiments/query-window-probe.md) found more exact query
  terms but also displaced causal context; it did not evaluate model selection.
  A subsequent [prefix-plus-window probe](search-experiments/combined-window-probe.md)
  retained some opening context and later qualifications but also lost
  antecedents and causal details. The [chunk-first probe](search-experiments/chunk-window-probe.md)
  split sections before matching but also omitted connecting context; it did not
  test model selection. A subsequent [search-snippet probe](search-experiments/search-snippets-probe.md)
  compared one or two contiguous groups; it did not establish whether people or
  models can select better from them. The offline `--preview-snippets` command
  now previews up to three approximately 100-character snippets without
  introductions, a provider call or a change to default scry. Snippet chunking
  runs at preview or selection time; section search indexing remains unchanged.
  The explicit `scry --snippets` option now applies the same presentation during
  interactive selection, while ordinary scry remains the comparison baseline.
  Opt-in `--dev-selection-timing` now measures preparation, the whole selector
  call and handle validation without content; compare performance separately,
  with consent for live calls. It does not isolate HTTP or inference, and a
  general speedup is not established. ChatGPT two-call selection now defaults to
  low; launch flags also allow explicit low, none, or provider-default (omitted)
  effort. Limited user-reported `gpt-5.6-luna` observations: low 1.6–3.5s,
  none similar with one missed article, versus a 3.8–4.0s unspecified-effort
  baseline. This is not proof of quality or general speedup. Model and parameter
  compatibility remain uncertain; rejection has no fallback. Compare further
  only with explicit live-call consent.
  Compare selection and preservation of qualifications on independently reviewed
  questions. Replacement of introductory context
  remains deferred. Conduct live evaluation only with
explicit consent. Graph-slot policies, graph presentation, local rerankers and
BM25 retuning remain separate experiments.

**Explore editorial investigation.** The user endorsed a working conceptual
flow: Ready → Scry (Search → Research → Compose → Present) → Ready. Search
finds starting evidence; bounded research may request more; composition
editorializes to suit the inquiry, with contextual speculation and creative
color whose status remains clear. This replaces shallow/deep, conflicting with
the draft profiles in
[functional specification §3–4](design_spec/02-functional.md#3-inquiry-lifecycle-proposed-state-machine);
the current implementation no longer selects those profiles. The conceptual
states are not a claim of implemented transitions.

- Preserve deterministic explicit commands, validated model proposals, user
  control, failure recovery, the evidence boundary and explicit provider choice.
- Evaluate search and response behavior separately: use representative inquiries
  and observable traces, and distinguish no result, weak results and provider
  failure. Do not treat mock checks as proof of relevance or grounding.
- After four validated scrys (sufficient or insufficient), subsequent scrys enter a
  color step. Insufficient scrys may trigger ordinary speculation through a rising
  random chance; successful color or explicit speculation resets it. No-match and
  empty selection instead immediately invoke oracle without rolling; after unlock
  they increase speculation chance by five percentage points, capped at 100%. The model's
  judgment is shown in opt-in diagnostics, not verified grounding. Evaluate this
  transition and speculation quality separately with consent.
- `apocrypha` is an explicit sibling of speculation using the user-provided
  prompt, recent session history and relationship-filtered scry evidence.
  In unlocked color it may also run automatically when the current scry is
  validated and has
  evidence and the filtered context has more than four distinct items; evaluate
  the frequency separately. Evaluate its generated anecdotes and
  provenance separately with consent; no canonical promotion is implemented.
- **Prioritize starting search.** Standard scry now uses provider selection from
  up to 20 candidates before synthesis. Earlier paired cases of a different
  selector were promising, but relevance and broad provider compatibility of the
  new workflow are not yet established.
  Compare hand-selected search phrases offline too. Include multiple subjects,
  aspect-sensitive questions and missing or ambiguous subjects. The retired
  shallow/deep prompts were consolidated for the new workflow; hold further
  editorial prompt tuning and judgments of model research quality until starting
  search is more consistent. Live selector evaluation requires user consent.
- The offline scripted edge-walk trace remains a development experiment, not
  the default scry workflow or evidence of model behavior.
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
- Expand the starting-search evaluation set with weak matches, aliases,
  multiple subjects, ambiguity and no result. Assess SQLite ranking independently
  from generated-answer quality. Existing, non-held-out question sets are indexed
  in [search experiment queries](search-experiments/queries.md).
- Continue the incremental v2 architectural cleanup where concrete tests and
  responsibilities justify it. Avoid a generic workflow or agent framework.

## Later

- **Chunk-level indexing:** separately explore indexing precomputed chunks rather
  than whole sections. Compare retrieval quality, duplicate-result crowding,
  package size, compilation time and query latency; it changes ranking and is
  not part of the current section-indexed preview.
- **Retrieval arguments:** compare deterministic and model-assisted search-term
  selection while preserving the original inquiry for composition. Evaluate
  subject-only versus aspect-aware searches before wiring either in.
- **Session and speculation:** evaluate the experimental speculation command
  with and without direction on live sessions; prior scry evidence now goes by
  default, while new search and custom opening remain optional. Review context
  size and evidence eligibility before broader use. The current speculation prompt
  does not explicitly separate prior hypotheses from fact or prohibit invented
  premises and unsupported attribution; it also lacks explicit insufficient-context
  and custom-opening instructions. Evaluate and resolve these gaps with the user.
  No-match or empty selection immediately invokes oracle instead of speculation;
  automatic speculation may follow insufficient-evidence scrys after color
  unlocks. Evaluate frequency and quality. Explore
  random opening phrases later. Strengthen provenance-aware history and tests
  preventing hypotheses from becoming canon.
- **Inquiry and navigation:** subject/aspect resolution, false premises,
  ambiguity and back navigation. Allow for bounded
  model-requested operations such as following authored links; runtime
  validation and state remain application-owned.
- **Typed relationships and edge walk:** retain for separate offline research experiments.
  The v5 package compiles distributed relationship sidecars and experimental
  wiki-link-derived associations; offline reports and scripted navigation can inspect them. The
  former standard `scry` permitted two model-requested hops. One user-reported ChatGPT session exercised
  that retired workflow; mocks and that session do not establish broad provider
  compatibility, retrieval quality, grounding or disclosure safety. Review
  relationship and link warnings, source eligibility and
  disclosure, and compare initial-result and offer budgets on labeled queries.
  Future experiments may compare multiple handles per decision, more hops, and
  bounded model-requested searches; these are ideas, not implemented behavior.
  Conduct live evaluations only with user consent.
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
