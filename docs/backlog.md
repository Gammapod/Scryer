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

**Latest existing commit:** `3414f1a` — augury now sees aliases.

## Now

### Citation-based research experiment

- Working-tree experiment: direct research comes from accepted citations in
  Scry, Apocrypha and Speculate, not uncited selections. The opening remains a
  seed; same-turn Oracle sees accepted citations. Synthetic tests check the
  stage-local identity, failure and context boundaries. Evaluate this isolated
  behavior before deciding whether to retain it or change Null Reading's graph
  projection. No live provider evaluation is authorized by implementation alone.

### Augury alias experiment

- Implemented an isolated offline experiment: Augury receives bounded
  article aliases for fresh and prior-only candidates, without adding them to
  later-stage evidence. Synthetic package and protocol checks cover projection,
  safety and budgets; they do not establish selection quality, disclosure
  suitability or live provider compatibility. The user confirmed that Augury
  sees aliases and reported improved results; checkpoint `3414f1a` retains it.

### macOS provider settings and build

- The user wants to focus on macOS first: investigate and implement compatible
  provider settings, then verify the Mac build pipeline, then have the user test
  execution on a Mac. Provider coverage and exact Mac architecture remain to be
  determined. No macOS support or successful native test is established.
- Evaluate an OpenRouter-first slice using the existing experimental macOS
  Keychain store and shared settings coordination. The desktop factory, account
  setup and removal currently contain Windows-specific dependencies; preserve
  explicit approval, exclusive lease, recovery and exact provider/model choice.
  ChatGPT credential storage and refresh need a separate macOS design; do not
  imply that OpenRouter work supplies ChatGPT support. Use synthetic offline
  tests before native Keychain and explicitly authorized live provider checks.
- First preparation slice: the staged OpenRouter credential commit accepts the
  existing `IOpenRouterKeyStore` instead of only the Windows store, retaining
  create-only, single-use and indeterminate-write behavior. The new synthetic
  `OPENROUTER-STAGED-STORE platform store commit boundary passed` check failed
  to compile before the seam changed and passes afterward;
  `StagedCredentialCommit.OfflineTests`, `TypedProviderSetupChecks` and
  `OpenRouterStagingChecks` pass offline. This does not yet connect macOS
  Keychain to desktop settings at that checkpoint.
- The working tree now routes normal macOS desktop settings to an experimental
  OpenRouter-only Keychain backend with shared staged OAuth, model selection,
  discovery and confirmed removal; ChatGPT is unsupported and never a fallback.
  Synthetic `MAC-ROUTER` checks in `SavedProviderBackendChecks`, platform
  checks in `ProviderCoordinatorChecks`, and the legacy-import check in
  `RealSessionHost.OfflineTests` pass on Windows. The new backend/platform
  checks failed to compile before their respective APIs existed. See
  [invariants](invariants.md#settings-seam--provider-settings-coordination)
  for the exact trace and limitations. No Mac, real Keychain, browser or
  provider was tested. Verify the Mac publish pipeline and native offline
  behavior next; live provider authorization remains separate.
  Offline Windows runs also passed `TypedProviderSetupChecks`,
  `TypedProviderRemovalChecks`, `ModelDiscoveryChecks`, `DesktopHostChecks`,
  `FrontendBoundaryChecks`, `StagedCredentialCommit.OfflineTests`,
  `OpenRouterStagingChecks`, `Scryer.Tests` (530) and `TwoCallChecks`.
  `SavedProviderBackendChecks` emits a CS0436 test-host `Program` warning.
- macOS synthetic cross-publish experiment: on Windows, compiled only
  `tests/fixtures/example` (two files, four sections, zero warnings) and
  published self-contained, multi-file `osx-arm64` and `osx-x64` desktop builds
  under `artifacts/macos-feasibility`. Explicitly selected runtime pack
  10.0.16; each output's `libcoreclr.dylib` and `System.Private.CoreLib.dll`
  match the corresponding local 10.0.16 runtime pack by SHA-256, and the exact
  synthetic SQLite bytes occur in `Scryer.dll`. Mach-O headers match the
  intended architectures and ZIP CRC checks pass. ZIPs include both builds'
  complete outputs and offline launch instructions. These checks do not
  independently authenticate the NuGet package, cover all bundled dependencies
  or establish native execution, current advisory status or release safety.
  Single-file trial outputs also exist, but native runtime bytes were not
  independently verified there; do not use them for this test.
- Next: user tests the matching unsigned, unnotarized multi-file ZIP on a Mac
  offline, restores the executable bit if necessary and reports OS, architecture
  and results. Native Keychain, browser OAuth and provider use need separate
  checks and authorization. Signing, notarization, distribution and
  clean-machine behavior are separate questions.

### Distribution experiment

- The user has de-prioritized web/itch in favor of exploring macOS/Linux desktop
  and Android/iPhone possibilities. See the active
  [cross-platform matrix](cross-platform.md) for present evidence, missing
  hosts and proposed offline-first experiments. Platform order and support
  commitments are not yet decided. Browser results below are retained as
  historical experiment evidence, not the next priority.
- First local Windows x64 feedback test: compiled only `tests/fixtures/example`
  and published a self-contained desktop ZIP under `artifacts/distribution-spike`.
  It is an unsigned synthetic test, not a release. `BundledPreparationChecks`,
  `DesktopHostChecks` and `FrontendBoundaryChecks` passed with offline fixtures;
  the published executable, clean-machine operation, native UI and providers
  remain unverified. No provider calls were made.
- The pinned SDK selected runtime pack 10.0.11 for the initial script build.
  A separate manual publish explicitly requested 10.0.16; its restore assets
  record that runtime pack. The existing bundling script does not enforce a
  patched runtime. Independently verify the embedded runtime and remedy the
  packaging workflow before distribution; the earlier unpatched output is not
  for distribution. Restore can access the network.
- Provider setup verification remains open. Web host, browser-compatible provider flows,
  itch channels and butler publishing are not implemented. Review authorized
  content, dependency advisories, licenses and signing before a public build.
- Previous browser priority is superseded by the platform focus above. If resumed,
  investigate provider-supported browser OAuth,
  browser requests and itch embedding separately; do not use credentials or make
  provider requests without explicit authorization. A production architecture,
  backend or provider choice has not been decided.
- Initial investigation: both current desktop OAuth flows depend on loopback
  listeners and native credential stores, neither usable as-is in a browser.
  OpenRouter documents an HTTPS-callback PKCE flow and warns against persisting
  its spend-capable key in browser storage. Its documented flow does not establish
  CORS or callback behavior in an itch embed. itch hosts HTML games in an iframe.
  Ordinary ChatGPT plan sign-in for a third-party browser app is not established;
  ChatGPT and OpenAI API billing are separate. No real OAuth or provider calls
  were made. The user has an OpenRouter account and is creating a private itch
  project. A static `experiments/BrowserProviderProbe` ZIP tests only a
  credential-free same-origin dummy popup and callback, including synthetic
  origin/source/state/cancel checks in `probe-checks.cjs` (passed with Node).
  The user reports the same-origin dummy popup and callback passed in a Chrome
  itch embed. This is one browser and upload, not evidence of real provider
  redirects, CORS, credential security or inference. `html-classic.itch.zone`
  is the observed frame origin, not a per-project security guarantee. A real
  OAuth attempt may create a remote spend-capable key and needs explicit
  authorization and a separate credential-handling design.
- User explicitly approved a real OpenRouter sign-in probe, with no inference.
  `experiments/OpenRouterBrowserProbe` is a disposable static PKCE popup/callback
  and separately activated exchange, with transient in-memory handling and
  manual remote revocation guidance. The Node `probe-checks.cjs` passed against
  synthetic state, code, key and mocked fetch; this does not establish real
  OAuth, CORS, iframe behavior or security. The user must check remote keys
  even on an ambiguous failure. The experiment requests but cannot guarantee
  a one-hour expiry and $1 limit; confirm in the provider UI.
- The user reports opening the live OpenRouter authorization from the private
  itch embed, signing in, observing one-hour/$1 defaults and revoking the test
  key. The user also confirms the matching callback and successful code exchange
  displayed by the probe, with screenshots. This is one user-observed Chrome
  session on the private itch embed, and evidence that this exchange endpoint
  worked from that origin then; it does not establish inference CORS/streaming,
  other browsers, safe persistent credential storage or production security.
  The user then authorized one final OpenRouter experiment: one separately
  initiated streaming inference with a fixed synthetic prompt and an exact
  user-entered model, with no automatic retry. The updated disposable probe
  retains the issued key in memory for at most five minutes before that action
  and drops its reference after the attempt; it cannot securely erase strings.
  `OpenRouterBrowserProbe/probe-checks.cjs` passes mocked exchange and stream
  checks, not live inference or security. The user reports the same generic
  failure or incomplete-stream message with `prime-intellect/intellect-4:free`
  and `langchain/raven-1:free`. The probe suppresses error details; this does
  not distinguish CORS, HTTP/provider rejection, model availability, timeout,
  stream shape, output limits or parser assumptions. The user designated this
  the final OpenRouter test and confirms the keys were revoked; do not assume
  further live requests are authorized. Offline inspection found the probe
  requires both `stop` and `[DONE]` and uses a 32-token budget, while Scryer's
  editorial adapter accepts either termination indication and requests 3,072
  tokens with a structured schema. These differences could affect outcomes but
  do not establish the cause of either reported failure.
- User reports the extracted synthetic executable opened the bundled package
  with their existing ChatGPT selection; the display described the connection as
  not verified. The separate `--offline` launcher opened without a provider,
  settings or enabled editorial input, consistent with the documented offline
  host. The user subsequently reports a successful live ChatGPT inquiry,
  citation and Further Exploration follow-ups, and Null Reading in this package.
  This is one user-reported provider session with a synthetic fixture; it does
  not establish fresh-account setup, other providers or clean-machine behavior.
  The packaged UI displayed `VERSION UNAVAILABLE` despite the opening showing
  v0.6.0; the view hard-codes the placeholder separately from the host's version.
  UI messaging for explicit offline mode is unclear.
- `experiments/BrowserHello` is a standalone static Avalonia 11.3.7 browser
  hello-world, without engine, vault or provider. Installed the .NET `wasm-tools`
  workload (10.0.16) and restored dependencies; Release build and publish succeeded.
  The user reports the published page rendered and its interaction button worked.
  The spike now embeds the compiled example fixture and has a browser-side
  read-only SQLite integrity and FTS5 query button. Release publish succeeded
  with WASM0001 warnings about unsupported varargs `sqlite3_db_config` calls;
  the user reports the browser integrity and FTS5 check passed. A new button
  invokes the actual `SqliteKnowledgeSearch` on the synthetic fixture; publish
  succeeded after disabling SDK self-contained executable-reference validation
  for this experiment, with IL2026 trimming warnings for search JSON decoding
  as well as WASM0001. The user reports Scryer search failed with the generic
  package-unavailable error; that wrapper masks multiple possible causes. The
  next diagnostic build experimentally enables JSON reflection and adds separate
  schema, exact search SQL, JSON and empty-query probes. The user reports that
  this build passed Scryer search and all displayed probes in their browser.
  Reflection configuration is a plausible explanation, not a proven root cause
  or evidence that the trimmed application is generally safe.
  This does not establish general search behavior, a suitable production project
  boundary, the shared view, provider support or itch hosting.

### Editorial failure visibility

- The desktop displays recognized sanitized stage failure explanations and a
  generic fallback for other reasons. Synthetic `FrontendBoundaryChecks` cover
  formatting; native rendering and actual provider failures remain unverified.

### Null Reading presentation contract

- Offline investigation of two user-reported failed Null Readings found that
  both provider transport allowlists rejected `null_reading` locally before
  HTTP, with `invalid_proposal`. Both now allow that task; instructions also
  explicitly state empty citations and the configured answer limit. Synthetic
  desktop tests reproduce the reported stage sequence over two turns through
  each mocked streaming adapter, and test invalid output and HTTP failure with
  no retry. The real turns' reasons are not established by the report.
  `EditorialDesktopChecks`, `EditorialRunnerChecks`
  (51), `EditorialProtocolChecks` (10), `EditorialGuardChecks` (11), both
  editorial adapter checks, `Scryer.Tests` (530), and `TwoCallChecks` pass
  offline. No provider or real vault was accessed. Live compatibility and model
  compliance remain unverified; consider safe, actionable failure-reason
  presentation separately.
- Null Reading now generates after Oracle for a normal empty combined pool or
  validated empty selection, using bounded conversation, recent research titles
  and actual Oracle labels rather than current unselected bodies or raw graph.
  It uses the user-supplied prompt and the existing guarded provider selection,
  validation and failure handling. See `NULL-READING boundary` in
  [invariants](invariants.md). `EditorialRunnerChecks` (51),
  `EditorialWorkflowChecks`, `EditorialDesktopChecks`, `EditorialProtocolChecks`,
  `EditorialGuardChecks`, `EditorialPackageChecks` (15), both editorial adapter checks, `DesktopHostChecks`,
  `FrontendBoundaryChecks`, `Scryer.Tests` (530), and `TwoCallChecks` pass
  offline with synthetic fixtures and mocked HTTP. Live providers, model quality,
  real-vault behavior and native rendering remain unverified.
  The package fixture's Setext-heading comparisons now normalize line endings;
  its first Windows run exposed the prior CRLF-sensitive assertion.
- The backend and CLI distinguish generated Null Readings from
  generated Scry via `EditorialResponseOrigin`; the session preserves it on
  current responses and historical transcript entries. See
  [editorial workflow](editorial-workflow.md) for the exact contract and stage
  reason distinctions. The desktop view uses the origin; verify native rendering
  separately.

### Editorial workflow revision

- The working tree implements combined recent/fresh selection, bounded Augury
  previews, question type and evidence state policy, and distinct generated Null
  Readings. Fresh search remains capped at 20 but the combined pool is bounded
  by aggregate text and serialization limits, not by 20. Offline
  `EditorialWorkflowChecks` covers the >20 pool, deduplication and preview
  boundary; runner (49), protocol (10), guard (11), ChatGPT adapter (13),
  OpenRouter adapter (10), package (15), desktop session and desktop host checks
  pass using synthetic fixtures and mocked HTTP. `EditorialBindingChecks`,
  `EditorialCliRoutingChecks` (without the optional subprocess host),
  `Scryer.Tests` (530), and `TwoCallChecks` also pass offline. Evaluate real
  retrieval, model behavior, provider compatibility and native rendering separately.

### Editorial structural context

- Validated Augury selections now expand to separately citable preamble and
  heading ancestors for downstream direct evidence, with exact selection retained
  and selected sections prioritized under projection limits. See `EDITORIAL-CORE`
  for scope and synthetic verification. Evaluate real-vault usefulness, additional
  disclosure and live provider behavior separately; no Contents/Orr edits or live
  evaluation are part of this change. Offline `EditorialPackageChecks` (15),
  `EditorialRunnerChecks` (49), `EditorialDesktopChecks`, `Scryer.Tests` (530)
  and `TwoCallChecks` passed.

### Oracle recency ranking

- Editorial Oracle now prioritizes candidates adjacent to the most recent
  directly selected research turn, with existing connectivity and inverse-degree
  rules applied within each turn. Older candidates fill remaining slots; an
  empty selection falls back to earlier research in the recent window. See
  `EDITORIAL-CORE` for the rule and synthetic test trace. Evaluate actual
  suggestion usefulness separately; no vault or live provider evaluation was
  performed. Offline `EditorialRunnerChecks` (45), `EditorialDesktopChecks`,
  `Scryer.Tests` (530) and `TwoCallChecks` pass.

### Version and build maintenance

- The latest commit updates the CLI and desktop versions to 0.6.0, YamlDotNet
  to 18.1.2 for GHSA-r5w3-c3gf-w53h and the desktop's transitive
  Tmds.DBus.Protocol to 0.21.3 for GHSA-xrw6-gwf8-vvr9. CLI, desktop and
  offline test builds cleared the observed warnings. `Scryer.Tests` (529
  checks), `TwoCallChecks`, `FrontendBoundaryChecks` and `DesktopHostChecks`
  passed offline with synthetic fixtures. Linux native D-Bus and desktop
  smoke testing remain outstanding; this does not establish release safety or
  native/provider compatibility.

### Editorial timing experiment

- The default collector attaches finalized per-turn metrics to immutable
  editorial packets, including interrupted turns, and derives the existing
  ten-ended-turn report from them. Packet history is uncapped, so metrics remain
  in memory beyond the rolling display. Static openings, in-progress turns and
  collection failures have no metrics. Offline `EditorialRunnerChecks` (51),
  `EditorialDesktopChecks` and `FrontendBoundaryChecks` pass with synthetic
  fixtures and mocked HTTP. Native rendering and live providers remain unverified.
  See `EDITORIAL-METRICS` for boundaries.
- CLI and desktop offer an explicit create-only sensitive export of retained
  editorial packets, including actual results, projections, and all retained
  packet-associated metrics rather than just the ten-turn report. Existing packet
  projections are not exact wire payloads. In-flight packets may be partial and metrics
  absent; unretained provider output and pre-packet rejections are not captured.
  See `EDITORIAL-EXPORT` for privacy, interruption and filesystem boundaries.
  Offline `EditorialRunnerChecks` (53), `EditorialCliRoutingChecks`,
  `EditorialDesktopChecks` and `FrontendBoundaryChecks` pass with synthetic
  fixtures; native dialog interaction remains unverified. The user reported a
  successful short export; the exported file was not inspected.
- Schema 3 export omits the derived report and packet `Direct`/`Adjacent` graphs
  while retaining raw per-packet metrics and all other retained fields; the
  in-app report and session retention are unchanged. Schema 2 consumers must
  handle the version change. Synthetic size comparison and test scope are
  recorded under `EDITORIAL-EXPORT`; native dialog behavior remains unverified.
  Offline `EditorialRunnerChecks` (53), `EditorialCliRoutingChecks`,
  `EditorialDesktopChecks`, `FrontendBoundaryChecks`, `Scryer.Tests` (530)
  and `TwoCallChecks` passed. The revised runner export check failed on schema 2
  before the implementation changed.
- An in-memory recent-turn metrics snapshot is available through
  `IEditorialMetricsSession` independently of stderr; see `EDITORIAL-METRICS`
  for its ten-turn window, backend-calculated stage/call aggregates, interrupted
  turn status, pull interface, test trace and limitations. The desktop Debug
  Turn metrics view presents the latest ended turn against preceding baseline
  medians with sample counts, an experimental stage-duration line graph, an
  expandable secondary zero-baseline total-duration bar chart, and expandable
  recent-turn details. The line graph uses one series per stage; toggles rescale
  its shared y axis, skipped or unavailable observations are gaps, and measured
  failed or interrupted observations remain. Point buttons and a selectable text
  list open turn/stage details, including observed status and duration, each call's
  outcome, provider/model, input/output/reasoning/cached tokens and first safe
  provisional interval. Unknown values are not zero. The host-provided recent
  baseline medians have sample counts and exclude the latest ended turn; they can
  include a historical selection, and stage durations can include observed skipped
  or failed stages. A selection may expire as the window rolls forward. Points
  also have hover tooltips. The charts use the existing bounded ten-ended-turn snapshot,
  make no new provider calls. The view refreshes after editorial actions; synthetic
  `FrontendBoundaryChecks` includes `CONTRACT turn duration chart presentation
  passed`, `CONTRACT stage duration line chart points passed`, and
  `CONTRACT selected stage point details passed`.
  `CONTRACT stage chart decoration preserves point selection passed` checks
  synthetic decoration hit-test settings; native input, rendering and contrast
  remain unverified.
  Accessibility, interaction, live provider behavior and
  collector-to-view mixed interruption behavior remain unverified. Do not imply
  complete usage or billing accuracy.
- Backend comparison snapshots separate the latest ended turn from the
  preceding bounded baseline and include sample-counted call, stage and safe
  fragment timing medians. `EditorialRunnerChecks` passes 44 and
  `FrontendBoundaryChecks` passes offline synthetic checks; no live provider,
  vault, native interaction or rendering evaluation was performed.
  Sequential offline `EditorialDesktopChecks`, `DesktopHostChecks`,
  `ProviderCoordinatorChecks`, both editorial adapter checks, `Scryer.Tests`
  (529 checks) and `TwoCallChecks` also passed. The NU1903, CS9113 and
  test-host CS0162 warnings observed then are addressed in the working tree.
- An opt-in, content-free stderr timing experiment now covers runner stages,
  generation calls and the first eligible provisional fragment. See
  `EDITORIAL-TIMING` in [invariants](invariants.md) for activation, actual named
  synthetic checks and limitations. Assess usefulness and desktop stderr
  accessibility before considering a persistent or richer diagnostic facility;
  timing reveals activity and is not evidence of rendering or provider latency.
- A separate opt-in stderr usage experiment captures allowlisted optional
  streaming metadata from both editorial adapters and associates it with runner
  calls. Its existing call lines now include safe bounded selected adapter/model
  identifiers where available; timing lines remain separate and cannot reliably
  be joined across concurrent runners. See `EDITORIAL-USAGE` for activation,
  privacy caveats, named synthetic checks, null semantics and operational limitations. Evaluate usefulness, stderr access,
  real provider shapes and billing accuracy separately before expanding it.
- Provider caching remains unevaluated; review semantic, safety and
  provider-specific implications before proposing a production change.

### Documentation migration

- Deeper pass extracted current editorial, frontend, provider-recovery,
  compilation and author-facing details from archived manuals. The archive
  remains historical, not a current source of truth. Review the migrated
  references with the user before treating cleanup as complete; preserve
  operational warnings and named invariant-to-test traces.
  Verification: 25 `EditorialRunnerChecks` pass offline; active documentation
  links and anchors and the archive inventory were checked. No live provider
  or vault evaluation was performed.
- CLI migration in the working tree routes inquiries to editorial, retains local
  scour/read, and retires other legacy CLI commands. Desktop and headless legacy
  paths remain; review their eventual removal separately, preserving consent,
  recovery and evidence boundaries. Offline `EditorialCliRoutingChecks`,
  `EditorialRunnerChecks` (44), `Scryer.Tests` (530), and `TwoCallChecks` pass.
  These do not establish live provider compatibility or native behavior.
  Documentation migration review remains open.
- Desktop debug controls now offer Scour and Editorial, not legacy inquiry modes.
  `FrontendBoundaryChecks` and the desktop view build pass offline; native input
  and rendering of the changed controls are unverified. Legacy session contracts
  and engine paths still exist, including direct headless access. Remove those in
  a separate tested slice while retaining record search/selection, editorial offers,
  session lifecycle, provider coordination and shared response presentation.
- CLI editorial approval is now session-scoped per exact provider/model rather
  than per turn; transfer of prior packet context still needs separate approval.
  `EditorialRunnerChecks` (44) and `EditorialCliRoutingChecks` pass offline with
  synthetic providers and fixtures; live behavior remains untested.

### Editorial opening turn

- Turn 0 is implemented in the working tree as a provider-independent static
  packet with the query `initialize scryer.`, package articles marked
  `starting_research: true`, matching Scry citations and no Oracle offers.
  Startup text is kept out of model-facing chat history; the first user turn is
  numbered 1. CLI and Desktop project the opening, including offline Desktop.
  See [editorial workflow](editorial-workflow.md) for scope and limitations.
- Native desktop rendering, live provider compatibility and real-vault
  experience remain separately unverified. Do not modify canon or infer
  narrative facts from the marker. `turn_0.md` remains unused provisional copy.
- Offline Release checks passed: `EditorialRunnerChecks` (49),
  `EditorialPackageChecks` (14), `EditorialGuardChecks` (11),
  `EditorialCliRoutingChecks` (including the test-only subprocess host),
  `EditorialDesktopChecks`, `DesktopHostChecks`, `FrontendBoundaryChecks`,
  `BundledPreparationChecks`, `Scryer.Tests` (530), and `TwoCallChecks`.
- Desktop now presents the opening with the ordinary Scry label while retaining
  static provenance in the session contract. `FrontendBoundaryChecks` passes;
  native rendering remains unverified.

### Editorial topic resolution (in progress)

- The session contract now exposes nullable `EditorialCitation.ArticleTitle`
  separately from `SubsectionTitle`, including static openings and retained
  history, without parsing display labels. Unresolved or ambiguous mappings remain
  unavailable. This enables, but does not implement, article-grouped desktop
  citations and article-qualified follow-ups. Offline synthetic
  `EditorialRunnerChecks` (51), `EditorialDesktopChecks`, and `DesktopHostChecks`
  pass; no live provider, real vault or native rendering was evaluated.
- CLI editorial turns now show read-only Oracle topic labels and resolved
  citation labels, using exact packet source identities and the response
  stage's own projection. Missing or ambiguous mappings show `Source unavailable`;
  labels are not identities, and duplicate titles remain distinct entries.
  The desktop session projects structured accepted citations, retains
  them with transcript responses, and exposes Oracle topic labels in
  the latest editorial snapshot. The Avalonia view displays actionable current
  offers as numbered links; earlier Oracle lists are not retained.
- The session now supplies session-owned opaque Oracle offers and a
  select-to-follow-up path. Fake-session checks cover settings-gate busy,
  offer argument forwarding and pre/post-dispatch recovery routing.
  Selection starts a normal editorial follow-up using `Tell me about {topic}` as the
  inquiry: Dowsing and Augury find and select evidence as usual. Do not pin,
  directly open, or automatically promote the suggestion's original source.
  Opaque offer identity guards against stale or substituted choices, not source
  selection. Preserve disclosure and context-transfer approval. Test that the
  selected inquiry goes through normal search and validated Augury even when
  titles collide. The experimental view now submits a fresh `Tell me more about
  {subsection title}` inquiry from available accepted citations, without pinning
  the source; unavailable citations remain text. Offer and citation hints show
  the inquiries. Frontend evaluation remains open. `EditorialDesktopChecks` and `EditorialRunnerChecks` pass
  offline with synthetic sources, including unavailable citation resolution and
  exact offer inquiry routing. `FrontendBoundaryChecks` passes its synthetic
  citation inquiry/hint and Oracle identity checks; native interaction,
  accessibility, rendering and grounding are unverified.
  The opening deliberately has no Oracle suggestions.
- Verification: 27 runner checks, 13 editorial package checks, focused
  `EditorialDesktopChecks` and 11 `FrontendBoundaryChecks` pass
  offline, including stage-local resolution, CLI output, session projection,
  late attachment, historical citations and presentation logic. The normal output-directory build
  was blocked by an already-running Scryer process; the desktop checks passed
  using an isolated output directory. The NU1903 and CS9113 warnings observed
  then are addressed in the working tree.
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
