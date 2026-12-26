# C# editorial workflow: synthetic package demonstration

```text
dotnet run --no-restore --project experiments/EditorialPackageDemo
dotnet run --no-restore --project experiments/EditorialPackageDemo -- --json
```

Requires .NET 10 and restored local dependencies. Restore can use an empty local
source with `-p:NuGetAudit=false` when dependencies are already cached, avoiding
network use. This standalone executable accepts **no vault or package path**:
it compiles only three embedded synthetic articles into an owned temporary
package and cleans it up on normal exit. It never loads settings/credentials or
selects a provider. Forced termination can leave synthetic temporary files.

Four turns show sufficient factual/creative output, insufficient follow-up
speculation, provider-shaped failure preserving an accepted scry, and a search
miss that retains deterministic navigation from recent research. Generation is
explicitly scripted; retrieval, identities, metadata, graph and section body
resolution use the C# SQLite adapter. No production `editorial_turn` command is
registered. `--json` prints local packets/projections to stdout only, not an
automatic session log; source identities are diagnostics, not provider input.

## Separation and provisional policy

- `EditorialRunner` owns immutable running/terminal packet snapshots and one
  asynchronous turn at a time. It rejects overlapping/reentrant turns. It owns
  neither injected source/generator lifetimes nor a shell/session.
- `EditorialPolicy` captures deterministic decisions and all bounds in each
  packet. Change the rule table/ranking here, not in retrieval or generation.
- `EditorialProjectionBuilder` separates bounded evidence from conversation
  and current response prefixes, and validates typed selection/answer proposals.
- Packets retain non-secret provider/model identity. A provider or model switch
  requires the host to call `RunAsync(..., confirmContextTransfer: true)` once
  before prior packet chat context is sent to the new target. The runner enforces
  this flag but does not present consent UI.
- `IEditorialSources` owns package identities, article metadata, authored graph
  relationships, deterministic section offers and bounded body resolution.
- `IEditorialGeneration` accepts only opaque evidence handles, labels, text,
  prior chat and accepted current responses. A future provider adapter must
  validate structured JSON presence/types, label context as untrusted non-evidence,
  and enforce the selected provider's approvals/lease/recovery boundaries.

Provisional defaults match the comparison policy, not adopted editorial rules:
10 recent packets including current; 20 offers; 3 selections; 8 projected bodies;
1,000 UTF-16 units per body/response; 500 per query; 8,000 aggregate input text.
Serialization and instructions are outside that text budget. Oversized history
fails before generation. Omissions and body truncation are retained in packets.
Terminal packets remain in memory without a retention cap.

Apocrypha needs sufficient accepted scry and at least one eligible adjacent
article, plus eligible selected and adjacent section bodies fitting the budget.
Eligibility is article-scoped `Allowed`, not the Python fixture's independent
section flag. Filtering removes incident edges and edges whose provenance source
was excluded. There is no blanket ban on factual or Oracle use of denied/missing
apocrypha articles. Graph connectivity is not narrative significance.

Speculation needs direct recent research and requests on insufficient+interpretable,
otherwise hypothetical true, otherwise follow-up true; otherwise skips. Unknown
is distinct from false. Skipped scry has effective false but no assessment.
Validated selection survives composition failure as research (provisional).
Adjacent-only evidence is never silently promoted to speculation's direct core.

Oracle uses distinct undirected article neighbors for navigation, while retained
edges preserve direction and provenance. Rank by core-neighbor count, exact
inverse-core-degree sum from the full source graph, then ordinal source path;
return at most five outside-core articles. No model call or fallback.

All stage exceptions stop later generation for that turn; local Oracle may still
run. Accepted output survives. Provider, safety, invalid-proposal, unavailable
source, budget and recovery outcomes remain distinct. Recovery latches across
later turns with no reset/retry and takes precedence over cancellation in terminal
status. Cancellation discards late responses; a noncooperative adapter can delay
completion. No persistence, automatic retries or provider fallback exist.

## Integration boundary

This is a tested application core with an explicit standalone development host,
not a finished interactive workflow. Shell/shared-session command routing,
display projection and provider-specific JSON contracts remain pending. Existing
commands/history/color counters and provider selection/leases are untouched.
The separate `EditorialGuardedGeneration` boundary now has fake-provider checks,
but this demo still uses scripted generation. No transport or production host
guard integration exists, and an arbitrary injected generator is not
network-sandboxed. Do not connect a live generator
until its host enforces those existing boundaries. Mocks do not establish model
grounding, semantic safety, live compatibility or retrieval relevance.
