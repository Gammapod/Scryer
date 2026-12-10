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

**Latest commit:** `60da10d` — added opt-in one-call and alias scry options.

## Now

**Explore editorial investigation.** The user endorsed a working conceptual
flow: Ready → Scry (Search → Research → Compose → Present) → Ready. Search
finds starting evidence; bounded research may request more; composition
editorializes to suit the inquiry, with contextual speculation and creative
color whose status remains clear. This replaces shallow/deep, conflicting with
the draft profiles in
[functional specification §3–4](design_spec/02-functional.md#3-inquiry-lifecycle-proposed-state-machine);
the current implementation no longer selects those profiles. The conceptual
states are not a claim of implemented transitions.

- **Target: one or two model decisions per factual inquiry.** Prefer
  deterministic identification, section search, and graph analysis followed
  by one synthesis call. If deterministic retrieval supplies plausible
  candidates but semantic selection materially helps, compare one batched
  model-selection call followed by one synthesis call. This is an experimental
  target, not implemented default behavior or a guarantee of total HTTP requests:
  provider credential/catalog operations and optional color can add requests.
  Compare evidence coverage, answer quality, latency and cost separately before
  changing the default; do not rely on model-reported sufficiency as proof.
- **Two-call experiment is implemented as an explicit option.** It assembles
  bounded lexical, exact-name, and graph-source candidates; sends short excerpts
  and available level-one introductions for one validated batch selection; then
  synthesizes selected sections and introductions. Focused offline checks
  cover control flow and boundaries; a local seven-question candidate-assembly
  smoke completed without provider calls, but did not judge relevance. Neither
  establishes provider/model quality. The additional `--two-call --graph-view`
  experiment presents the same candidate sections as bounded article nodes and
  typed edges. A user-authorized [seven-question paired live comparison](search-experiments/graph-presentation-live-2026-12-09.md)
  did not establish a graph-presentation benefit; keep it opt-in.
  With `--alias`, both flat and graph selectors receive candidate alias metadata.
  Further provider evaluation requires authorization.
- **Investigate selection excerpts before adding more graph machinery.** In the
  paired live comparison, one relevant elemental-origins section was offered
  but its important passage occurred beyond the 500-character leading excerpt;
  another connecting antecedent was cut off. Compare bounded query-relevant
  windows with leading snippets while holding candidates and presentation
  constant. Consider specifically scoped author-reviewed restructuring when
  appropriate, with user authorization before vault edits.
- **Corpus quality is an experimental variable.** A missed result may reflect
  search, model selection, incomplete or ambiguous aliases, graph connectivity,
  article structure, or some combination. When evidence points to a corpus
  issue, coordinate with the author on specific proposed alias, relationship, or
  article-splitting changes, after explaining them and obtaining authorization.
  Do not alter setting facts to fit a retrieval benchmark or assume metadata
  establishes lore. Compare before/after on a recorded corpus snapshot.
- Preserve deterministic explicit commands, validated model proposals, user
  control, failure recovery, the evidence boundary and explicit provider choice.
- **Next retrieval priority: preserve qualifying context.** A user-authorized
  [seven-question ChatGPT evaluation](search-experiments/seven-questions-live-2026-12-09.md)
  exposed child sections being presented without an article-level exploratory
  qualifier. The opt-in two-call experiment supplies available level-one
  introductions as separate sourced context; this is not a general parent
  qualification policy and not every introduction necessarily qualifies every
  subsection. In the paired live comparison, both variants supplied an
  exploratory introduction for U07, but both answers omitted the qualification.
  Context presence is not proof of model compliance. Evaluate before changing
  default behavior.
- The user favors making two-call plus aliases the default and retaining
  comparison modes; this remains a product direction, not implemented behavior.
  The current default, `--one-call`, and `--alias` behavior is unchanged. The
  live comparison showed lower one-call latency but missed context; aliases did
  not show an isolated benefit on the seven questions. Model sufficiency remains
  an unverified judgment, not a safe fallback trigger.
- **Evaluate the opt-in local cross-encoder reranker.** `--local-reranker`
  enables in-process `ms-marco-MiniLM-L6-v2` scoring using user-supplied local
  model and vocabulary files; it changes session search, not the selected
  synthesis provider. Real-model smoke and focused checks do not prove ranking
  quality, performance or grounding. An initial
  [seven-question local smoke](search-experiments/minilm-local-smoke-2026-12-09.md)
  observed both useful promotions and important evidence displacement,
  including a TODO candidate. Compare reviewed evidence coverage and
  distractors at fixed cutoffs and measure CPU and latency before promotion.
  The initial offline
  [BM25 title/alias weight comparison](search-experiments/bm25-field-weights-2026-12-09.md)
  found no aggregate top-three anchor gain from boosting both weights together;
  production weights remain unchanged. An offline
  [suppression-rule comparison](search-experiments/bm25-suppression-2026-12-09.md)
  likewise found no labeled-coverage gain from removing it; retain the current
  rule pending broader evidence, and move on to the local reranker experiment.
- **Evaluate local Qwen listwise selection.** The user requested an opt-in
  `--qwen-selector` experiment replacing only the two-call provider selection
  decision, keeping candidate assembly and provider synthesis. Focused offline
  checks do not establish local model quality, latency, native-file safety or
  tokenization compatibility. The real model passed its smoke tests; an
  initial [two-question local comparison](search-experiments/qwen-selector-local-smoke-2026-12-09.md)
  took over two minutes per candidate set and omitted some reviewed evidence.
  Broader representative quality and performance remain unknown. Compare
  against saved provider selections on identical candidates, including
  qualifications and distractors. No new provider calls without authorization.
- Evaluate search and response behavior separately: use representative inquiries
  and observable traces, and distinguish no result, weak results and provider
  failure. Do not treat mock checks as proof of relevance or grounding.
- After four validated scrys (sufficient or insufficient), subsequent scrys enter a
  color step. No-match and insufficient scrys may trigger ordinary speculation
  through a rising random chance; successful speculation resets it. The model's
  judgment is shown in opt-in diagnostics, not verified grounding. Evaluate this
  transition and speculation quality separately with consent.
- `apocrypha` is an explicit sibling of speculation using the user-provided
  prompt, recent session history and relationship-filtered scry evidence.
  In unlocked color it may also run automatically when the current scry is
  validated and has
  evidence and the filtered context has more than six distinct items; evaluate
  the frequency separately. Evaluate its generated anecdotes and
  provenance separately with consent; no canonical promotion is implemented.
- **Prioritize starting search.** Standard scry now uses provider selection from
  up to 20 candidate titles/headings before bounded research. Four user-run
  paired cases of the earlier opt-in selector were promising, but selection
  relevance and broad provider compatibility are not yet established.
  Compare hand-selected search phrases offline too. Include multiple subjects,
  aspect-sensitive questions and missing or ambiguous subjects. The retired
  shallow/deep prompts were consolidated for the new workflow; hold further
  editorial prompt tuning and judgments of model research quality until starting
  search is more consistent. Live selector evaluation requires user consent.
- An offline scripted trace observes the production edge-walk loop; an
  authorized live comparison also recorded provider decisions on seven
  questions. Neither scripted choices nor that small live run establish general
  model behavior.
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
  from generated-answer quality.
- Continue the incremental v2 architectural cleanup where concrete tests and
  responsibilities justify it. Avoid a generic workflow or agent framework.

## Later

- **Exact glyph transcription:** the user does not consider this an active
  priority. Four water-question outputs altered authored notation in the live
  evaluation; retain that finding and revisit exact, validated quotation if
  needed. Do not silently normalize fictional symbols.
- **Retrieval arguments:** compare deterministic and model-assisted search-term
  selection while preserving the original inquiry for composition. Evaluate
  subject-only versus aspect-aware searches before wiring either in.
- **Retired retrieval prototypes:** do not promote the specific unconditional
  one-graph-slot, incidental-word coverage, or blanket `will/go/to` removal
  rules tested in `docs/search-experiments/`. They caused regressions or only
  narrow gains. This does not rule out query-aware graph retrieval, entity
  identification, or selective query cleanup.
- **Session and speculation:** evaluate the experimental speculation command
  with and without direction on live sessions; prior scry evidence now goes by
  default, while new search and custom opening remain optional. Review context
  size and evidence eligibility before broader use. The current speculation prompt
  does not explicitly separate prior hypotheses from fact or prohibit invented
  premises and unsupported attribution; it also lacks explicit insufficient-context
  and custom-opening instructions. Evaluate and resolve these gaps with the user.
  Automatic speculation may follow no-match or insufficient-evidence scrys
  after color unlocks; evaluate its frequency and quality. Explore
  random opening phrases later. Strengthen provenance-aware history and tests
  preventing hypotheses from becoming canon.
- **Inquiry and navigation:** subject/aspect resolution, false premises,
  ambiguity, related-topic menus and back navigation. Allow for bounded
  model-requested operations such as following authored links; runtime
  validation and state remain application-owned.
- **Typed relationships and edge walk:** use for bounded research experiments.
  The v5 package compiles distributed relationship sidecars separately from
  wiki links; offline reports and scripted navigation can inspect them. The
  standard `scry` starts with up to three model-selected sections and permits
  two model-requested hops. One user-reported ChatGPT session exercised
  this workflow; mocks and that session do not establish broad provider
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
