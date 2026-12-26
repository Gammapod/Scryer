# Offline synthetic editorial-turn slice

From the repository root (Python 3.10+, standard library only):

```text
python -B experiments/EditorialTurn/demo.py
python -B experiments/EditorialTurn/demo.py --json
python -B -m unittest discover -s experiments/EditorialTurn -p "test_*.py" -v
```

The four-turn demonstration shows sufficient scry plus apocrypha, an insufficient
follow-up plus speculation, an optional-stage failure preserving the accepted
scry, and a search miss that still gets navigation from recent research.
`--json` prints packets, exact adapter inputs, accepted chat and graph provenance
to stdout, not an automatic log. Only embedded fixtures are accepted. There are
no network, vault, package, credential, model or production application imports.
An injected Python script is trusted executable test code, not a network sandbox.

This is **not** a working `editorial_turn` product command. Existing commands,
history, color counters and provider wiring are untouched. Dowsing is an explicit
query-to-section fixture map, **not** a retrieval algorithm or a test of production
search quality. Selection and generation are explicitly scripted; missing script
entries fail rather than supplying fake production responses.

## What is authoritative

`Runner.packets` is the only history/workflow state, plus the operation guard and
recovery latch. Each update replaces a frozen packet snapshot; running and terminal
packets share the same storage. `recent()`, `chat()` and `research()` derive views
on demand. The immutable `Policy` is retained in each packet. No old shell history
is imported. Terminal packets stay in memory; persistence, session retention caps,
thread safety, async hosting and observation subscriptions are not implemented.
The runner is synchronous and rejects reentrant calls, not a concurrent host.

Accepted responses retain mode, text and validated opaque citations. Citations
refer to that turn/mode's exact stored projection, not source identities. Chat is
context, never a source; history contains prior queries and accepted responses
only, while earlier current-turn responses are a separate prefix. Local source
keys, edge provenance and metadata do not enter adapter requests.

Package/article/section keys are distinct from labels. Article relationships stay
directed and separate from article-to-section membership. Research deduplicates
nodes and identical edges while retaining every turn/role contribution. Validated
selection contributes research even when later composition fails: this is an
explicit provisional choice, not evidence of accepted factual output. Adjacent
sections do not become direct speculation evidence unless selected on another turn.

## Starting policies and provisional choices

Approved starting policies: deterministic speculation, only explicit boolean
`apocrypha_allowed: true` eligible, separate experimental history.

Everything below is a **synthetic comparison policy**, not an adopted product
requirement:

- `Policy` defaults: ten recent packets including current, three selected sections,
  eight projected bodies, 1,000 characters per body/answer, 500 per query and 8,000
  aggregate query/history/prefix/evidence characters. These are Python code points,
  not .NET UTF-16 units or tokens; serialization and numeric turn IDs are excluded.
  Oversized history fails before adapter invocation. Bodies use deterministic
  prefixes; exact text, truncation flags and omitted identities stay in the packet.
  The complete synthetic body is already in memory; this is not bounded package I/O.
- `visible is True` is a fixture-only general eligibility flag, not real metadata.
  Apocrypha further requires explicit true on both section and parent article.
  Missing, false, numeric, string and collection values never grant permission.
  No real YAML parsing, inheritance or compiler/package mapping is implemented.
  The subsequent C# metadata checkpoint verifies an **article-frontmatter** boolean
  and exposes it through the compiler/package catalog. These independent section
  flags are fixture-only and must not become a production section-permission rule.
- Filtering precedes connectivity, ranking and body resolution. An edge is removed
  if either endpoint **or a provenance source** is removed. This conservative rule
  can remove otherwise useful relationships; it avoids retaining forbidden source
  references and does not invent replacement assertions.
- Apocrypha requires an accepted sufficient scry, an eligible selected section and
  at least `min_adjacent=1` distinct eligible adjacent article (either direction).
  It uses eligible selected sections and eligible one-hop adjacent sections, not
  full-article expansion. Both core and adjacent bodies must fit the projection.
  Connectivity is a count for this comparison, not an editorial assessment.
- Speculation requires some direct recent research. Insufficient (`False`) plus
  interpretation explicitly true always requests it. Otherwise hypothetical true,
  then follow-up true request it when their configurable preferences are enabled.
  Otherwise skip. Unknown is not false. A skipped scry has effective false but
  retains unknown assessment/interpretation; failure is not an insufficiency signal.
  No evidence means no speculative generation in this slice.
- Oracle uses the recent research core and adjacent articles, but degree comes
  from the entire fixture's generally eligible package graph. It counts distinct
  neighboring articles in either direction, ignoring parallel edges and self-loops.
  Rank: connected core count descending, sum of exact `1 / degree(core)` descending,
  then package/article ID ordinal; return at most five. Original edge direction is
  retained, not rewritten. Apocrypha permission is **not** general navigation
  permission, so missing/false apocrypha nodes can still be oracle suggestions.
  There is no fallback article and no oracle adapter call.
- Any stage exception blocks later generation for that turn, while local Oracle
  may still run. Accepted output survives. A recovery exception also latches across
  later turns with no automatic reset/retry; a new synthetic runner is required.
  Cancellation skips all remaining work, discards late adapter results and preserves
  earlier accepted output. The synchronous token cannot interrupt a blocked adapter.
  Failure with accepted text is `partial`, otherwise `failed`; cancellation remains
  `cancelled` even when accepted text exists.
  Scripted `ProviderFailure` and `SafetyFailure` produce distinct reason codes;
  generic adapter errors and recovery are separate, never evidence insufficiency.
- Validation checks offered handles, strict tri-state values, nonempty/bounded safe
  text, citations and complete projected-source copying. It does not establish
  grounding, truth, relevance, disclosure safety, semantic separation or copyright
  clearance. Source text and responses are data; no text is executed.

## Why isolated Python

Reviewed seams: `SessionContext` evicts command-owned turns; `TwoCallAugury`
validates handles but lacks follow-up/hypothetical judgments; `PackageWorkflow`
wires the existing shell and color behavior; `UnifiedGraph` preserves article
relationships but has no experimental section eligibility; `OracleGraphProjection`
is provider-facing rather than a deterministic navigation scorer. A standard-library
spike avoids new production contracts, package restore and accidental coupling.
The cost is a later deliberate C# port/adaptation, not production code reuse today.

## Checkpoint

The 25 named checks in `test_editorial.py` pass offline. They characterize the
implemented synthetic policies, not an accepted stable design. No preimplementation
red phase is recorded for the initial runner; the added provider/safety failure
test failed for missing exception types before implementation, then passed.
The demo process is repeatable and rejects external input.
Existing `TwoCallChecks` and `Scryer.Tests` (526 checks) also passed with
`dotnet run --no-restore`; this verification reported NU1903 for YamlDotNet 18.1.0.

Next: review the four observable turns and the provisional decisions with the user,
then define the smallest application integration. Compiler/package interpretation
of the existing article-frontmatter `apocrypha_allowed` boolean is now available
in C# (see `tests/EditorialMetadataChecks` and `docs/vault-compile.md`).
Next port the runner using that article-scoped catalog before real-package hookup.
Do not infer a section override or inheritance rule from this fixture.
Provider contracts, approval/lease/recovery integration and separately authorized
live quality evaluation remain future work. No vault upkeep is authorized.
