# Editorial turn experiment

Status: **C# core/package and explicit CLI workflow implemented and verified offline;
live provider compatibility and Desktop integration deferred**.
The user approved the purpose and three starting policies: deterministic speculation
decisions initially; missing `apocrypha_allowed` is ineligible (only explicit true
qualifies); separate experimental packet history. Other thresholds and policies
below remain proposals, not accepted product requirements.

## Implemented checkpoint

The C# follow-on separates `EditorialRunner`, `EditorialPolicy`,
`EditorialProjectionBuilder`, `IEditorialSources` and `IEditorialGeneration`.
Its standalone synthetic package host is
`dotnet run --no-restore --project experiments/EditorialPackageDemo` (add
`-- --json` for full packets). See the [C# slice README](../experiments/EditorialPackageDemo/README.md)
for policies, limits and integration boundaries. This is not a registered product
command; it is explicitly a scripted development tool. The production CLI's
separate `editorial_turn` action is described in the current status below and in
the [CLI guide](cli.md#session-commands).

The packet workflow remains separate from the existing color pipeline and shell
history. Provider requests use structured selection/answer contracts, validate
field presence/types before typed proposals, and enforce pre/post health/recovery
checks under the CLI-owned lease. The explicit command presents send consent and
provider/model transfer consent; it is not a natural-language route. Desktop
action/packet display and lifecycle integration remain future work.

Recovery checkpoint: 22 C# runner checks, 13 synthetic package checks and the
four-turn C# demo pass. The application assembly builds through those package
checks. Unfinished provider/session integration was preserved in a local recovery
archive and removed from the active build; see the backlog. This slice does not
rerun the full legacy suite or establish live provider compatibility.
The [provider-neutral JSON protocol](editorial-protocol.md) has strict
request/response contracts and eight passing offline checks. A mandatory-health
guarded selected-provider boundary passes ten fake-provider checks, including
recovery blocking later turns. A separate
OpenRouter transport has seven mocked-HTTP checks, and an exact-model binding
factory has four local construction/disposal checks. A ChatGPT Responses API
adapter also has ten mocked-handler checks; it accepts only an already-refreshed
token/model and does not refresh, catalog or lease. The CLI now exposes explicit
`editorial_turn <question>` with a per-turn send confirmation, exact selected
provider/model, existing host lease/health guard and separate in-memory packet
history. ChatGPT refresh and model-catalog checks occur per protocol call. A
provider/model change requires a second confirmation before prior packet chat
context is transferred. Broad live provider/schema compatibility and Desktop
integration remain unverified. After the user reported Augury
`provider_failure`, safe stage diagnostics were added for HTTP status,
transport/timeout and ChatGPT credential/catalog categories. The user's earlier
log predates those codes and does not establish the cause. A user-authorized live
CLI diagnostic used only a synthetic temporary vault and the selected
`gpt-5.6-luna` model; the latest result is
`chatgpt_http_400_error_missing_field`: the bounded response was a JSON object
without a top-level `error` field, and no validated request ID was present. This
does not reveal the exact rejection reason. A controlled same-model synthetic
A/B accepted the existing selector; editorial input/instructions with the old
streaming envelope and minimal schema also succeeded, while changing only
`stream` to false or omitting it reproduced HTTP 400 (low reasoning was false in
the comparisons). This points to an explicit streaming requirement on this
account/model path.
The adapter now sends `stream=true`, buffers SSE internally through the completion
event without displaying deltas, and passed direct synthetic Augury requests with
the full experimental schema. The user's later `invalid_proposal` failure was not
reproduced by a fresh synthetic Augury probe; the CLI now reports a fixed,
content-free rejection category to distinguish response shape from selection scope.
Diagnostics distinguish unknown, non-JSON and structural envelope categories and
can surface a validated provider request ID; no provider message, body or
prompt/response content is surfaced or retained.
The observed 400 also prompted removal of optional array-count, uniqueness and
string-length JSON Schema keywords from provider requests; the runner/parser
continues enforcing those limits locally. This is an offline-tested compatibility
hardening hypothesis, not proof that the user's 400 is fixed.

### Original Python comparison

Run from the repository root, with Python 3.10+ and no dependencies:

```text
python -B experiments/EditorialTurn/demo.py
python -B experiments/EditorialTurn/demo.py --json
python -B -m unittest discover -s experiments/EditorialTurn -p "test_*.py" -v
```

The [runner README](../experiments/EditorialTurn/README.md) specifies the exact
provisional comparison policies and limits. Four embedded turns expose success,
insufficiency/speculation, partial failure with preserved scry, and no new evidence.
Frozen in-process/terminal packets retain fixed-order outcomes, tri-state judgments,
source graphs, exact bounded projections and deterministic navigation scores.
Chat and current response prefixes never become source evidence.

Provisional defaults: ten packets including current; apocrypha needs sufficient
scry and one eligible neighboring article, with eligible core/adjacent sections
fitting the budget. Speculation needs direct recent research and requests on
insufficient+interpretable, otherwise hypothetical true, otherwise follow-up true;
otherwise it skips. Unknown is not false. Any exception stops later generated
stages, but local Oracle may run; recovery additionally latches across turns.
Provider/safety failures have explicit scripted outcomes, not insufficiency.
Cancellation discards late results and stops remaining stages. No automatic retry.

The runner is an isolated Python spike, not a production command, real retrieval
or provider adapter. Dowsing is a fixture map and complete
synthetic bodies already reside in memory; bounds constrain projection, not package
I/O. Packet retention is unbounded in-memory; views are windowed. No async/concurrent
host, persistence, live grounding or access-control guarantee is supplied.

Verification: 25 offline synthetic tests pass, including process repeatability;
`dotnet run --no-restore --project tests/TwoCallChecks` passes and
`dotnet run --no-restore --project tests/Scryer.Tests` passes 526 checks.
The latter reports existing NU1903 for YamlDotNet 18.1.0.
See `EDITORIAL-SYNTHETIC` in [invariants](invariants.md) for named test traces.
No preimplementation red phase is claimed for the initial untracked runner;
the explicit provider/safety failure check was observed failing before its types
and reason codes were added.

### Metadata dependency checkpoint

The C# compiler and read-only package metadata catalog now interpret the existing
article-frontmatter boolean, with Allowed/Denied/Missing/Invalid states; only
Allowed qualifies. The accessible author guide and an article header verified
article scope and top-level form without editing or compiling canon. Independent
section flags in the Python fixture are **not** the real schema.

`VaultDocument.Apocrypha` and
`SqliteKnowledgePackage.ReadEditorialMetadata(packagePath)` use the same strict
parser. Invalid values warn and remain ineligible; malformed source frontmatter
retains the existing quarantine behavior. Compatible v5 packages already retain
Markdown, so no migration/version bump is needed; missing fields stay ineligible.
The local catalog preserves source path and ID and does not filter factual/Oracle
or legacy apocrypha operations. See [compile manual](vault-compile.md).
Five compiler-to-package synthetic checks pass in `tests/EditorialMetadataChecks`.
The upcoming C# workflow should consume article permission by package-local source
identity, with no invented section override, directory or graph inheritance.

## Outcome and isolation

Explore an explicit `editorial_turn <query>` command that visits:

`Dowsing → Augury → Scry → Apocrypha → Speculate → Oracle → Ready`

Every stage gets a recorded outcome, including skipped stages. No recursive
command dispatch, old color unlock, rising chance counters or early-oracle
branch applies inside this experiment. Existing commands remain unchanged.
Command recognition is application-owned, not a model-selected route.

Start with a separate experimental packet history, not a migration of the
existing shell's history. Mixing old and new commands must not silently import
old exchanges or mutate old color state. Shared-history interoperability is a
later explicit decision. Use the existing provider selection, approval, lease
and recovery boundaries; no automatic provider fallback.

## Packet as the source of truth

Retain the user's query, direct evidence graph, adjacent evidence graph,
follow-up/hypothetical judgments, scry response and judgments, creative
responses and oracle suggestions.

Add only operational information needed to explain and recover a turn:

- Turn ID, packet schema/policy version, and package identity.
- Turn status: running, completed, partial, failed or cancelled.
- Per-stage status: pending, running, succeeded, skipped, failed or cancelled;
  a bounded reason code and validated result where available.
- Evidence-selection provenance and the actual bounded evidence projection
  used for each generation, including omissions/expansions.

Judgments are true, false or unknown. A skipped scry has effective sufficiency
false, as proposed, but no model assessment; preserve that distinction.
Unknown interpretation is not false. Model judgments are validated proposals,
not proof of factual sufficiency.

Session history retains terminal packets plus the in-process packet in memory.
Persistence, export and retention limits are separate decisions; do not add
automatic content logging. Completed packets are immutable.

Derived views:

- Recent history: last X editorial packets, including the current packet.
  Propose X=10 initially; unrelated commands do not consume this window.
- Chat context: queries and accepted responses, with mode labels. Earlier
  current-turn responses are a response prefix, not fabricated past turns.
- Research graph: union of direct and adjacent source graphs in that window,
  deduplicated by stable source identity while retaining turn and role provenance.
- Speculation projection: direct evidence from that union, not automatic
  promotion of all adjacent evidence to selected evidence.

Failed/unvalidated model output is not chat context or evidence. Validated
selection can remain inspectable even if later composition fails; whether such
evidence participates in later turns should be explicit in the projection policy.

## Evidence graphs

Use package-scoped article and section identities, not titles or headings as
unique keys. Resolve bodies locally against the matching package; unresolved
or stale references produce an explicit outcome, not guessed text.

Keep article-level semantic relationships distinct from section membership.
An article relationship does not assert a relationship between every pair of
its sections. Preserve edge kind, direction and source provenance. Augury
selects offered evidence handles; the application constructs the source graph.
Do not let augury invent canonical semantic edges.

Filtering removes ineligible nodes and their incident edges before connectivity
analysis, ranking or body resolution. A graph is not an access-control guarantee.
Local paths, source metadata and ranking diagnostics remain outside model-facing
projections. Source bodies and generated prefixes remain untrusted data.

## Provisional stage policies

| Stage | Inputs and behavior |
| --- | --- |
| Dowsing | Query → existing deterministic section search; preserve article/section identity and snippets locally. No vector or reranking change in the first comparison. |
| Augury | Query, dowsing offers and bounded chat context → validated offered handles plus follow-up and hypothetical judgments. No offers skips selection and leaves judgments unknown. |
| Scry | Query and resolved direct evidence → validated factual response, sufficiency and interpretation judgments. No selected evidence skips it. |
| Apocrypha | Require direct evidence and accepted sufficient scry; filter direct/adjacent graph by eligibility before testing connectivity. Supply bounded eligible adjacent bodies and accepted scry prefix. “Poorly connected” threshold remains open. |
| Speculate | Accepted scry/apocrypha prefix plus bounded direct research evidence. Always request when scry is insufficient and interpretation is explicitly true, subject to operational safety. Prefer when hypothetical/follow-up is true; otherwise favor skipping after sufficient scry. Exact weighting and empty-evidence behavior remain open. |
| Oracle | Deterministic graph analysis, no generation call. Return up to five distinct adjacent articles outside the direct core; no research graph means skip. |

Suggested oracle ordering: descending number of distinct connected core
articles, then descending sum of `1 / max(1, degree(core))` over those articles,
then stable source ID. Count a core article once despite multiple sections or
parallel edges. Propose distinct-neighbor degree on the eligible package graph,
not the displayed subgraph; direction handling and graph scope need agreement.
This is a navigation heuristic, not narrative significance.

“Weight towards” need not mean randomness. Start with an inspectable deterministic
decision table; if probability is desired later, record the policy and sampled
decision so a skipped step is explainable.

On stage failure preserve already accepted outputs. Stop further model calls on
provider/recovery failure rather than treating it as insufficient evidence.
Do not automatically retry or replay paid calls. An optional-stage failure
can leave a partial packet; the exact safe continuation policy needs testing.
The UI must distinguish partial completion, no evidence and provider failure.

## Dependencies and deliberate differences

- Existing `SessionContext` groups ten player commands but discards older turns;
  the proposal instead retains packets and derives a recent window.
- Existing `TwoCallAugury` validates handles but returns no follow-up or
  hypothetical judgments. Scry also needs a new interpretation result contract.
- Existing augury omits creative response text from its history; the proposed
  chat view is broader and must retain clear non-evidence framing.
- Compiler/catalog preservation and interpretation of `apocrypha_allowed` are now
  implemented for the verified article-frontmatter boolean (see checkpoint above).
   The C# adapter now consumes article metadata from synthetic compiled packages;
   interactive real-package workflow exposure remains deferred.
  Approved experimental default: only explicit true is eligible; do not silently
  infer editorial permission from links or scores. The synthetic requirement on
  both section and article is provisional and must not be used as the vault schema.
  No vault edits are authorized. Any required author upkeep needs user approval.
- Full-article expansion deliberately differs from current AUTO-01. Keep it a
  separate experimental option with section/article eligibility checks, explicit
  expansion provenance and aggregate budgets; “short” and “three sections” are
  tunable proposals, not a reason to bypass those bounds.
- Semantic vectors and reranking are separate retrieval experiments. Introducing
  them simultaneously would confound evaluation of the new workflow.

## Smallest observable implementation

First build an offline synthetic packet runner and inspectable stage timeline:
fixed-order stages, three-valued judgments, derived views, local graph filtering
and deterministic oracle. Script the generation adapters. Exercise two or more
turns so follow-up context and graph union can be observed.

The C# runner, SQLite adapter and provider-neutral protocol now exist and are
tested offline, along with the injected guarded generation boundary. Next implement
provider adapters in bounded mocked-HTTP slices, then the explicit command through the shared session boundary,
without changing default scry. A client
button is optional; do not expose an apparent working command backed only by a
scripted production response.

Implemented offline checks cover: fixed stage order and skip reasons;
unknown versus false; invalid selection/response rejection; graph provenance,
deduplication and dangling-edge removal; exact history window; prefixes never
becoming evidence; empty evidence; metadata defaults; bounded body resolution;
deterministic oracle ties; cancellation/failure preserving accepted output;
recovery blocking follow-on calls. Legacy regression suites pass separately;
mixed-command integration does not yet exist.

Evaluate retrieval relevance, generation quality and live provider compatibility
separately after authorization. Offline mocks establish none of these.
