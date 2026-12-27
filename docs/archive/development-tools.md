---
purpose: "Offline development commands, diagnostics, and testing for the implemented prototype."
when_to_read: "When inspecting packages, running offline experiments, or testing Scryer."
when_to_update: "When development commands, diagnostics, experiments, or testing behavior changes."
---

# Development tools

Run the commands below from the repository root unless otherwise noted. For
interactive behavior, see the [command and workflow manual](manual.md).

## Offline development commands

### Export the unified graph

```powershell
dotnet build src/Scryer
dotnet run --no-build --project src/Scryer -- --export-mermaid scryer-vault.sqlite > graph.mmd
dotnet run --no-build --project src/Scryer -- --export-mermaid --vault path/to/vault > graph.mmd
```

The first export reads an existing package; the second compiles the specified
vault directly in memory without creating an intermediate SQLite package.
Compilation warnings go to stderr and can contain paths and authored text;
fatal compilation errors return a nonzero exit and no graph. Warnings do not
necessarily stop compilation, so review them for omissions. Both forms are
standalone, make no provider call and write one Mermaid `flowchart LR` to stdout.
Nodes use authored IDs
and a knowledge/record label; directed edges show predicates, including repeated
edges and isolated nodes. Output order is deterministic for the stored graph.
Unsafe label characters are encoded; control and formatting characters are
shown as `U+` codes. Rendering depends on the Mermaid viewer, and large graphs
may be difficult to render. Edge time, provenance and sources are not depicted.

This is the complete **compiled unified graph**, not every vault file: compilation
can exclude hidden, invalid, protected or ambiguous material and nodes without
eligible authored identities. Review compilation warnings separately. Missing,
incomplete or invalid unified graph extensions fail on stderr with a nonzero
exit rather than falling back to the older knowledge-only graph. Export does not
write to the package; choose a different output path when redirecting stdout.
Build separately as shown so build messages do not enter the redirected graph;
shell redirection can create or truncate the destination even if export fails.
The graph exposes IDs, record existence, relationships and predicates, including
unopened records; it is not an access-controlled or disclosure-filtered view.
Review the output before sharing. It contains no article or record bodies.

### Synthetic mixed Markdown graph

`python -B experiments/UnifiedMarkdown/experiment.py` and
`python -B -m unittest discover -s experiments/UnifiedMarkdown -p "test_*.py"`
run a standalone synthetic catalog and mixed-source association experiment.
It reads no vault, parses no real YAML sidecars and makes no provider calls.
It does not change `scour`, `read`, compilation or oracle. Its narrow fixture
format and limitations are in [the experiment README](../experiments/UnifiedMarkdown/README.md).
The application now classifies record-marked Markdown before knowledge indexing;
this isolated experiment is not the implementation of that behavior.

`dotnet run --project experiments/UnifiedMarkdown/CatalogCheck` runs a separate
synthetic check against the existing YAML, vault and sidecar compilers. It tests
the production knowledge/record split and separately constructs an experimental
mixed graph in memory. It does not change runtime behavior, build a package, or
read a vault. Its mixed graph is not the production graph.

### Synthetic scour comparison

`python experiments/ScourPrototype/scour.py locked` and the alternative `plain`
run an isolated synthetic-only search and open experiment; run
`python experiments/ScourPrototype/test_scour.py` for its offline checks.
See [its README](../experiments/ScourPrototype/README.md) for commands, exact
semantics, display limitations and privacy caveats. Locked mode simulates
visibility and does not encrypt anything. It does not add a Scryer command or
integrate with sessions, dowsing, oracle or providers.

### Synthetic record retrieval

Run `dotnet run --project experiments/RecordRetrieval` separately from Scryer.
This is an offline, built-in synthetic fixture experiment, not a `scour`
command or a real record store. Enter `find blue lantern`, then
`open notice-1`; try `find harbor signal`, `open message-1 wrong`, then
`open message-1 tide`. `find shared handle` demonstrates ambiguity; `exit`
ends the session. Finds require a nonblank exact ordinal, case-sensitive handle
of at most 128 UTF-16 units, without trimming or normalization. An ambiguous
handle or duplicate identity returns no descriptor; find reveals only ID, type
and whether a key is required. Only found IDs can be opened, with an exact
case-sensitive optional key. The command syntax accepts keys without spaces.
Failure does not end the session. Opened state is memory-only and resets on exit;
it does not make records searchable or available to any other workflow.

The fixture payload is a .NET string encoded as UTF-8 without BOM, preserving
LF exactly and adding no newline. CR, other control characters (including tabs,
escape and C1), Unicode format and line/paragraph separator characters, malformed
UTF-16 and payloads over 24,000 UTF-16 units are rejected before output or
opening; no replacement or normalization occurs. Status and prompts go to stderr;
stdout contains only concatenated exact payload bytes for successful opens, with
no separators. Redirect streams separately to retain that boundary; a terminal
may visually interleave them, and terminal rendering itself is not guaranteed.
Input may be echoed by the terminal, so keys are not secret. No session logging
is added, but shell history, redirection and the environment can capture input
or output. Fixtures and keys are inspectable; this is not encryption or an access
policy. No vault, package, provider, scry, search, oracle or existing session is
used. The separately implemented interactive record slice is described under
[records](cli.md#records-and-choices); it does not use these fixture commands.

```powershell
dotnet run --project src/Scryer -- --compile-vault Contents scryer-vault.sqlite
dotnet run --project src/Scryer -- --inspect-sqlite scryer-vault.sqlite "lighthouse"
dotnet run --project src/Scryer -- --inspect-links scryer-vault.sqlite
dotnet run --project src/Scryer -- --inspect-inquiry scryer-vault.sqlite "luxon"
dotnet run --project src/Scryer -- --compare-search scryer-vault.sqlite "What is a lighthouse?" "lighthouse"
dotnet run --project src/Scryer -- --preview-snippets scryer-vault.sqlite "What is a lighthouse?"
dotnet run --project src/Scryer -- --trace-research scryer-vault.sqlite "lighthouse"
dotnet run --project src/Scryer -- --inspect-relationships scryer-vault.sqlite "luxon"
dotnet run --project src/Scryer -- --experiment-navigation
dotnet run --project src/Scryer -- --experiment-oracle-packet
dotnet run --project src/Scryer -- --experiment-package-navigation scryer-vault.sqlite "luxon"
```

`--preview-snippets` is a standalone offline experiment. It searches the package with the normal ranking and candidate selection,
then prints JSON containing the exact hypothetical `TwoCall.Input` under `input`,
including aliases, no H1 introductions, and the normal selection context
budgets. It has no session history, unlike interactive selection after prior
exchanges. Default scry still uses introductions for both selection and synthesis.
No model, provider or network is used. No match returns `no_match`;
missing or incompatible packages fail. A warning is written to standard error:
**the output contains potentially sensitive inquiry and source text**. Review it
before saving or sharing; there is no disclosure or access filter.

Preview calculates contiguous sentence-oriented chunks of at most 100 UTF-16
units at runtime without package writes. Compilation does not store chunks;
existing v5 packages with extra chunk tables remain compatible and those tables
are ignored. This is not an access filter.
The experiment ranks matching chunks by distinct meaningful inquiry terms, followed
by occurrence count and source position. Terms are Unicode-normalized, with
common question words and negations excluded; at most 32 distinct terms of at
most 64 units are used. It chooses up to three chunks that fit, displays them in
source order and marks omitted intervals with `[...]`. Adjacent chunks join
without a marker. Without a match it uses the first up to three chunks, marking
any remaining omitted text. The
excerpt is at most 500 UTF-16 units including markers.

The separate `diagnostics` array reports each candidate's fallback flag, matched
normalized terms and half-open UTF-16 source spans. Spans describe the snippet
before the normal aggregate projection; that projection may further truncate it,
so the `input` object is authoritative. Spans distinguish source text containing
an authored `[...]` from synthetic omission markers. Both input and diagnostics
are JSON-escaped. This does not establish relevance or grounding, and default scry
still uses its existing leading excerpts.

`--compare-search` runs two to eight separately quoted queries independently
against the existing search and prints up to three ranked section paths, headings
and scores for each. It distinguishes no matches, makes no provider call, and
does not print section bodies, change interactive scry, explain match reasons,
or perform research. Scores are ranking signals, not probabilities; the
comparison does not assess relevance. This development output includes queries,
paths and headings, which may expose setting information.

`--compare-discoverability <package-path> <article-path> <quoted-query>` runs
one query offline against four fixed weight profiles, without changing normal
search. The article path is the exact, case-sensitive vault-relative path stored
in the package, including `.md`. For example:

```powershell
dotnet run --project src/Scryer -- --compare-discoverability sample.sqlite "notes/example.md" "example phrase"
```

It prints each profile's five multipliers, the first ten section hits, total
matching sections and the target article's best section rank, score and whether
it is in the top 50. Ranks are calculated before that cutoff, after the usual
matching, sibling suppression and metadata fallback. Profiles are `neutral`
(all 1), `current` (the implemented multipliers), `strong` (0.2, 0.5, 1,
1.25, 1.5), and `very-strong` (0.05, 0.25, 1, 1.25, 1.5). These are
comparison candidates, not proposed final values. A target with no matching
section is reported as such, including when the path is wrong. A single matching
article will rank first regardless of its weight.

The report exposes the query, paths and headings, but not section bodies. It
does not simulate the later candidate promotion, provider selection or answer;
top-50 presence is not a discovery guarantee. It reads the package locally and
makes no provider call. Scores and rankings do not establish relevance.

`--trace-research` is an offline development experiment using the retained
edge-walk loop with the top three ranked sections as scripted starts. Unlike
interactive scry, it walks relationships rather than selecting and synthesizing. A
script always requests the first offered handle and finishes when none are
available or the two-hop budget is reached; it does not judge relevance or
simulate a model. The trace shows starting section metadata, budgets, each
offer's handle and relationship fields, scripted requests, successful reads by
safe authored ID, and the stop reason. It reads full endpoint bodies but does not
print them, generate an answer, or call a provider. It requires a v5 package,
does not directly follow wiki links or automatically read relationship sources, and
does not change interactive scry or show real provider decisions. Paths, titles,
headings, predicates and time can expose setting information; this trace is not
an access-control boundary.

`--experiment-navigation` is a standalone, fixed synthetic demonstration: a
script follows a Beacon-to-Harbor outgoing relationship, then an incoming
Island-to-Harbor relationship to Island. Offers contain request-local handles,
predicate, direction, current and other endpoint title and ID, and optional time.
Selecting an offer reads the other endpoint; sources are not automatically added
as evidence and wiki links are ignored. Self-relationships are offered as self
but selecting one is rejected as a cycle.
It prints reads, structured offers, requests and the stop reason;
it does not print article bodies, generate an answer, read a vault or package,
or call a provider. The application allows at most two hops and three article
bodies, rejects revisits and handles not offered in the current decision, and
limits each body to 24,000 UTF-16 characters. Each decision permits at most 16
offers, 256 UTF-16 characters per projected field and 30,000 characters across
bodies and all offer fields. This isolated
experiment does not change scry or establish provider support or access policy.

`--experiment-oracle-packet [session|fallback|empty|missing|ambiguous]` prints
an illustrative JSON graph packet; the default is `session`. All queries, article
identities, session evidence anchors and relationships are built-in synthetic
fixtures, not narrative facts. It does not read a vault or package, accept real
session data, call a provider, generate an answer or change an interactive workflow.
Distinct uniquely resolved session anchors retain fixture order, up to three.
If none resolve uniquely, the synthetic `galaxy.orr` anchor is used only if unique;
missing or ambiguous fallback produces an explicit status and no packet anchors
or relationships. Relationships directly touching selected anchors retain their
subject-to-object direction, are deduplicated and sorted ordinally by subject,
predicate and object, and are limited to four. Endpoints must resolve uniquely.
Omission flags disclose limits; an empty relationship list is valid. No transitive
walk or relevance judgment is performed. The fixed fixtures bound field sizes;
this is not a general-purpose input or disclosure policy.

In an interactive session, `preview-oracle` prints indented graph-only JSON from
the compiled package, without a provider call or answer. It never runs
automatically. Retained validated-scry evidence and recent successful reads in the
ten-command window supply anchors; record anchors must still be open. If none
resolve, uniquely identified knowledge `galaxy.orr` is the fallback. Missing or
ambiguous fallback is reported. Up to 40 anchors and 40 total nodes with 80
incident directed edges are projected, with omission flags. Packages above 10,000
nodes or edges, invalid graph fields, or incomplete extensions fail rather than
silently sampling. Graph records use request-local opaque handles; record type
is visible even for unopened neighbors, while opened record ID, name and sender
are included. Bodies, paths, sidecar provenance and trail reports are not included.
Legacy packages without the extension use the knowledge-only graph; records are
not inferred. The explicit and automatic oracle use this projection too. Graph
text can reveal setting information and is untrusted; this is neither a relevance
judgment nor an access boundary.

`--experiment-package-navigation` runs the same bounded loop against a v5
compiled SQLite package. It starts at the article containing the first result
of the existing ranked section search (up to 50 results), then always selects
the first offered edge in compiled relationship ID order. With no offer it
finishes; selecting an already visited endpoint stops on a cycle. This is a
deterministic script, not a relevance judgment or intelligent selection.
The trace shows the starting rank, budgets, reads, offers, requests and stops;
    selected edge metadata includes its direction-preserving subject/object, sidecar
    and entry where present, and ordered sources. Sources are metadata, not automatically read as
evidence. Article bodies and frontmatter are not printed. No matches produce
no navigation; missing, incompatible or malformed packages fail without starting
the shell. It reads only the package, makes no provider calls and does not
change scry or the vault. Metadata may expose authored content and this is not
an access-control boundary.

See [compile and inspect](vault-compile.md#compile-and-inspect) for package
creation, warnings and inspection behavior, and
[Markdown classification](vault-compile.md#markdown-classification) for
identity and collision rules.

`--inspect-relationships` shows the existing ranked section search results (up
to 50), with each result's incoming and outgoing compiled semantic relationships.
Each edge shows subject, predicate, object, optional time, sidecar and entry for
authored relationships, or identifies compiled wiki-link provenance,
and ordered sources with optional headings. Self-edges are labeled both incoming
and outgoing; multiple matching sections of an article repeat its edges. Results
without edges and queries without matches are identified explicitly. It requires
a v5 package; rebuild older packages. It reads the package offline without
changing the vault or calling a provider, and does not alter ranking or scry.
The report can expose authored IDs, paths, headings, qualifiers and source
metadata; it does not print section bodies and is not an access-control boundary.

The in-memory record catalog retains decoded body and frontmatter. The
knowledge-only graph excludes edges involving or sourced to records. See
[Markdown classification and records](vault-compile.md#markdown-classification)
for inventory, indexing, persistence and omission rules. Packages may contain
author-facing notes: review them before distribution or use with a provider.
To use a package interactively:

```powershell
dotnet run --project src/Scryer -- --knowledge scryer-vault.sqlite
```

The feedback-build prototype embeds the database in a self-contained executable
and extracts it to a temporary file at runtime. This is not an access-control
mechanism or a finished distribution solution; see the
[feedback build guide](feedback-build.md).

`--inspect-inquiry` reports the best matching section per article from the
existing search's up to 50 section hits, with its score, authored scalar
`salience`, and incoming/outgoing counts of distinct other linked documents.
Repeated and self-links do not increase those counts. Missing and non-scalar
salience are reported separately; unfamiliar scalar values are retained rather
than ranked. The report requires a v4 or v5 package, uses no model,
and may expose setting paths, headings and metadata. Search scores are ranking
signals, not probabilities; unresolved links are absent from counts. It does
not itself execute a scry. The report also shows the top three ranked sections;
it does not predict which candidates the provider will select.

`--inspect-links` lists directed edges and reports weakly connected components,
including isolated documents. It exposes setting paths and link labels and is a
development tool, not a public interface. Existing v1/v2 packages remain
searchable. Scrys do not use the graph, and no publication or access filtering
is implemented. See [wiki links and relationships](vault-compile.md#wiki-links-and-relationships)
for resolution, parser limitations and graph inspection compatibility.

The [vault manual](vault-compile.md#relationship-sidecars) describes the
sidecar format and authoring requirements. The v5 package stores these edges and
their ordered sources separately in `semantic_relationships` and
`semantic_relationship_sources`, with sidecar path and entry index for provenance.

The separate unified graph extension is version 1. It retains knowledge-only
wiki-derived associations unless a valid unified sidecar edge already connects
the same pair. Derived relationships have null sidecar and entry fields. Oracle
projects the `linked_to` predicate and endpoints but not those local provenance
fields to its provider. Paths, IDs, predicates, source references and qualifiers
in the extension may be sensitive. See
[relationship sidecars](vault-compile.md#relationship-sidecars) and
[derived associations and graph use](vault-compile.md#derived-associations-and-graph-use)
for graph construction, compatibility, consumers and access warnings.

Inspect these
tables with SQLite; `--inspect-links` and inquiry link counts still show only
authored wiki links. Search ranking and scry evidence selection do not use semantic
relationships; the related-topic menu and apocrypha filtering do.

SQLite FTS5 uses experimental field weights and weak-match heuristics; its scores
are not probabilities. See [search and discoverability](vault-compile.md#search-and-discoverability)
for ranking behavior, limitations and the experimental frontmatter field.

## Diagnostics and testing

See [provider setup](provider-setup.md#openrouter) for OpenRouter diagnostics.
Those diagnostics do not enable raw ChatGPT response logging.

```powershell
dotnet run --project tests/Scryer.Tests
```

The tests are offline; they do not prove live-model quality. See the
[feedback build guide](feedback-build.md) for the single-file packaging
prototype and its verification limits.
