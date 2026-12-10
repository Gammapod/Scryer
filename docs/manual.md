---
purpose: "Manual for implemented commands, startup options, and current workflow transitions."
when_to_read: "When using, testing, or changing Scryer's command and workflow behavior."
when_to_update: "When an implemented command, option, state, transition, or operational limitation changes."
---

# Command and workflow manual

This document describes **implemented prototype behavior**, not the planned
product. For required behavior and test coverage see
[invariants](invariants.md); for future work see [backlog](backlog.md).
For provider setup, model selection, authentication, and provider-specific
limitations see the [provider setup guide](provider-setup.md).

## Launch

Requires the .NET 10 SDK. From the repository root:

```powershell
dotnet run --project src/Scryer
```

By default, startup compiles every `.md` file under `Contents` into a
temporary SQLite package. Warnings do not block compilation; the temporary
package is removed on normal exit, but may remain after forced termination.
Relationship sidecars described below are also read; other non-Markdown files
and filesystem reparse points are ignored.
Packaged feedback builds instead use their embedded package by default; see
the [feedback build guide](feedback-build.md).

Options:

| Option | Current behavior |
| --- | --- |
| `--vault <directory>` | Compile a different vault at startup. |
| `--knowledge <path>` | Use an existing SQLite package instead of compiling. Cannot be combined with `--vault`. |
| `--session-log` | Replace `scryer-session.log` in the working directory and record inputs and normal output. The log may contain setting details; diagnostics on standard error are not included. |
| `--dev-research-trace` | Print opt-in edge-walk research diagnostics to standard error; see the privacy warning below. |
| `--openrouter-login` | Start the experimental Windows or macOS browser authorization flow as a standalone command. See [provider setup](provider-setup.md#openrouter). |
| `--ollama-decision <local-model>` | Experimentally use a local Ollama decision model for natural-language intent parsing. Rejects `:cloud` model names; does not change the composer. |
| `--local-reranker <model.onnx> <vocab.txt>` | Experimentally rerank the first 20 lexical search hits locally for the session; see [local reranker](#optional-local-search-reranker). |
| `--qwen-selector <trusted-model.gguf>` | Experimentally use a local Qwen model to select `--two-call` evidence; see [local two-call selector](#optional-local-two-call-selector). |
| `--chatgpt-model <model>` | Opt into ChatGPT plan composition using an account-visible model slug; intent parsing remains independently selected. |
| `--openrouter-model <model>` | Select an explicit OpenRouter composition model. Models other than `openrouter/free` and IDs ending in `:free` require `--allow-paid`. |
| `--allow-paid` | Explicitly permit the selected OpenRouter model to incur charges; requires `--openrouter-model`. Verify current pricing and spending limits first. |

Logging is off by default. To record a session, launch with
`dotnet run --project src/Scryer -- --session-log`. Each logged launch replaces
the previous log; review it before sharing.

Startup fails if compilation fails rather than falling back to another corpus.
Selected vault excerpts or full article bodies are sent to the composition
provider. Full-vault compilation is not an access-control mechanism.

## Interactive commands

| Command | Implemented behavior |
| --- | --- |
| `help` | Print available commands. No model call. |
| `scry [--one-call\|--two-call] [--graph-view] [--alias] <inquiry>` | Search and answer; experimental flags choose one-call or two-call synthesis, optionally show a candidate graph, and include aliases. |
| `scry --help` | Print scry usage. No model call. |
| `speculate [question] [--new-search] [--start-label <label>]` | Generate conjecture from up to eight recent exchanges and evidence from the last eight validated scrys, optionally including new search evidence and a custom opening. |
| `apocrypha [question] [--new-search] [--start-label <label>]` | Generate a hypothetical anecdote using recent exchanges and relationship-filtered scry evidence, optionally with new search and a custom opening. |
| `connect <openrouter\|chatgpt>` | Select a provider, reusing saved credentials or starting sign-in. OpenRouter supports Windows and experimental macOS; ChatGPT is Windows-only and prompts for a model when needed. |
| `disconnect <openrouter\|chatgpt> [--forget]` | Stop using the selected provider; retain credentials unless `--forget` is specified. Platform availability matches `connect`. |
| `exit` | End the session. No model call. |

By default, unrecognized input is treated as a literal scry inquiry without a
parser model call. Recognized commands with invalid options report an error
instead. With the optional Ollama decision parser, unrecognized input is parsed
to propose `help`, `scry` or `speculate`; the shell validates the proposal.
The former explicit scry options `--deep`, `--edge-walk` and `--select-starts`
are retired and rejected; they are not silently reinterpreted as commands.
`parse` is a traced internal step, not an explicit public command. Unsupported
options, parser failures and lookup errors return control to the shell.

The selected provider and disconnected state persist across launches. Connecting
another provider does not change the selection until setup succeeds. An explicit
provider model startup option overrides the saved selection for that launch.
See [provider setup](provider-setup.md) for credential removal and revocation.

Speculation uses the selected composition provider and sends it up to eight
recent inquiries and generated responses, including earlier hypotheses and
apocrypha, whether
or not session logging is enabled. With no question a previous exchange is
required. By default, the request includes the projected sections or full
article bodies actually sent to the scry composer for the last eight validated
scrys, independently of the exchange window, not all search results. Both
sufficient and insufficient accepted entries count; no-match and rejected
entries do not. Identical title, heading and text items are
deduplicated; overlapping but different excerpts are not. The former
`--past-searches` option is retired and rejected.
There is no aggregate size cap on this accumulated speculation evidence, so
long sessions or large retrieved articles can exceed provider context limits.

- `--new-search` requires a question and includes up to three fresh excerpts.
  A no-match still permits conjecture from the session, e.g.
  `speculate "why?" --new-search`.
- `--start-label "It's possible that"` adds that opening followed by the
  generated continuation on the same line. Quote labels containing spaces. The opening is sent to the
  provider; grammatical continuation is not guaranteed.

Excerpts and recent exchanges are sent to the selected provider. Inferred
speculation preserves the original input as its question, includes recent scry
evidence, and does not enable a new search. Subsequent factual scrys do not
receive speculation history.

`apocrypha` is an explicit command that bypasses intent parsing; it may also be
invoked automatically during color as described below. It uses the same eight-exchange history
as `speculate`, but includes only the most recent validated scry's evidence and
evidence from the same article or directly connected articles among the earlier
validated scrys in the evidence window. Either relationship direction counts;
indirect connections do not. Article identities and relationships remain local.
No-match or rejected attempts do not replace the latest validated scry.
If no validated scry has evidence, apocrypha fails before search or composition,
even with `--new-search`.
Fresh search results remain independent of this filter. With no
question, it requires a previous exchange. It sends the selected provider the
shared contract, entry-output instructions and `apocrypha.md`, which asks for
an invented hypothetical anecdote. Successful output is retained in session
history with kind `apocrypha`, not as source evidence; later factual scrys do
not receive this history. The command adds no heading. Subsequent speculation
or apocrypha receives earlier generated exchanges, including anecdotes; prompt
instructions and mechanical checks do not guarantee these remain distinguishable
from fact. The same provider, context-size and eligibility limitations apply.
History and prior evidence are in memory only; a returned no-match or
validation-failure message also counts as a scry exchange. A failed speculation
is not recorded. There is no randomly selected opening.
There is no default speculation heading. The explicit command, optional opening
and prompt do not guarantee that the generated text is clearly hypothetical or
grounded. This deliberately differs from the draft specification's requirement
for a labeled speculation presentation.
Both providers prepend the shared scryer contract to all text-composition modes.
Factual scry instructions restrict claims to supplied evidence, while the
current speculation prompt requests hypothetical inferences grounded in context.
It does not explicitly instruct the model not to treat prior hypotheses as
facts, invent factual premises or imply unsupported in-world attributions; nor
does it explicitly ask for an uncertainty response when context is insufficient
or for grammatical continuation of a supplied opening. The speculation output
prompt asks the model not to include numeric evidence IDs in its entry; this is
an instruction, not an enforced guarantee. Edge-walk uses its own handle-or-entry output
protocol; other modes request an entry and evidence IDs. All supplied inquiry,
history, opening, evidence and offers are treated as untrusted data by the
instructions, not by a model-enforced security boundary.

## Current scry workflow

By default, each scry uses the selected OpenRouter or ChatGPT composer and a v5 package.
It offers relationships for all selected articles.
The model can finish or request another endpoint; newly read articles also
contribute offers. It makes at most three decisions and two hops, never revisits
an article, and limits offers to 16 per decision, fields to 256 characters,
inquiry to 2,000 and combined context to 80,000 UTF-16 characters. Article
bodies remain limited to 24,000 characters. There is no provider fallback.
No match skips the provider. Failures return control to the shell. The trace names
the edge-walk prompt and reports the retrieved article's authored ID after each
successful hop, not its handle or path. Missing, ambiguous, or unsafe-to-print
IDs appear as `unavailable`; dotted IDs with nonempty safe segments are supported.
Relationship metadata and source text are not included in the ordinary trace.

Each finished scry response must include the model's boolean
`sufficient_evidence` assessment: whether it believes the supplied evidence
sufficiently answers the inquiry. It is a model judgment, not verified grounding
or confidence. Validated scrys count toward unlocking the color step, whether
the assessment is `true` or `false`. After the fourth, subsequent scrys enter color, including
no-match scrys. The fourth itself does not.
The normal `state=color` trace shows both stored chances at entry, for example
`state=color speculation=5% apocrypha=5%`. These are pre-check values, not a
claim that either check is eligible on that scry.

In color, a no-match scry or a validated scry assessed `false` gets a random
speculation check. Its chance starts at 5%, rises by five percentage points after
each failed check to a maximum of 100%, and resets to 5% after any successful
speculation, whether automatic or user-initiated. Failed speculation does not
reset it. An automatic invocation uses the normal no-argument command after the
scry is recorded, without a new search. It adds a selected-provider call and
may incur cost where paid calls are enabled; if it fails, the scry remains and
control returns to the shell.

After the speculation check, color checks for automatic apocrypha. The current
scry must be validated and have evidence, and more than six distinct evidence items must be
available to a normal no-argument apocrypha request, using its usual filtered
validated-scry window. This count is an experimental trigger, not a measure of
narrative complexity. If eligible, an
independent chance starts at 5%, increases by five percentage points after each
failed roll to a maximum of 100%, and resets to 5% after any successful
apocrypha, automatic or explicit. Failed generation does not reset it. Automatic
apocrypha performs no fresh search and adds a selected-provider call, potentially
incurring cost; failure preserves the scry and returns control.

No assessment is produced when scry stops before a finished model response.
The opt-in development trace reports the value when research finishes, before
the subsequent entry validation. Rejected entries, provider failures and empty
selections do not count as successful scrys or trigger speculation. The boolean
is not displayed as part of the encyclopedia entry or saved to session history.

With startup option `--dev-research-trace`, scrys additionally
print development diagnostics to standard error: decision and hop budgets,
offered handles and relationship fields, validated requests, successful reads
by safe authored ID, and completion or failure. This is actual provider-directed
behavior, not the offline scripted trace. The diagnostics omit article bodies
and provider response text but include potentially sensitive relationship titles,
predicates, times and IDs; treat captured standard error as sensitive. They are
not included by `--session-log`, which records normal output only. Untrusted
relationship fields are JSON-escaped. The option does not change research
budgets, prompt, provider selection, or requests. No-match scrys
report no match without a provider call. Diagnostics do not prove relevance,
grounding or safe disclosure.

Scry first sends
the selected provider the original inquiry and up to 20 ranked section
handles, article titles and section headings. It does not send section bodies,
paths, IDs, scores, aliases or links for this decision. The model can select
zero to three distinct offered handles; the application validates them and
supplies those sections as initial evidence for the ordinary bounded edge walk.
An empty selection reports that no suitable starting material was selected and
skips the walk; no search candidates skip selection. Invalid handles, oversized
candidate labels or provider failure return an error rather than falling back.
Each candidate title and heading is limited to 256 UTF-16 characters and the
inquiry to 2,000. This adds one provider call before the up-to-three
edge-walk decisions. There are no shallow/deep profiles.
With `--dev-research-trace`, candidate labels and validated selections are also
shown on standard error. Even the selection call transmits setting metadata;
there is no eligibility filter, and live provider compatibility and selection
quality are not established.

### Experimental scry options

#### Optional local two-call selector

Launch with `--qwen-selector <trusted-model.gguf>` to replace the **selection
decision only** for explicit `scry --two-call` commands with a local Qwen GGUF
model. Candidate assembly and validated zero-to-three section handles remain
unchanged, including `--graph-view` and `--alias`. Selected full evidence is
still sent to the explicitly selected composition provider; ordinary scry,
`--one-call`, and other selection workflows are unchanged. It may be combined
with `--local-reranker`, which independently changes search for the session.

The model is user-supplied and is not downloaded by the application. Use only a
trusted Qwen3 GGUF: native model parsing is a security boundary, and
[LLamaSharp issue 1461](https://github.com/SciSharp/LLamaSharp/issues/1461)
reports GGUF and tokenizer hardening concerns. The CPU runtime is in-process;
no Ollama service or remote selection call is used. The model is loaded lazily,
and a fresh context is used for each selection. A prompt exceeding the
32,768-token budget including a 128-token output reserve stops without
truncating candidates; inference is limited to five minutes. Invalid output,
model errors, and unoffered or duplicate handles stop without fallback to the
provider. Empty selection skips synthesis. The model may nevertheless select
irrelevant material or follow untrusted source text; local execution is not an
access-control or prompt-injection guarantee. See the two-call limitations
below. An initial [two-question local smoke](search-experiments/qwen-selector-local-smoke-2026-12-09.md)
omitted some reviewed evidence and took over two minutes per inquiry on the
tested CPU; broader selection quality and latency remain unverified.

#### Optional local search reranker

The host option `--local-reranker <model.onnx> <vocab.txt>` enables an
experimental in-process CPU cross-encoder for the entire session. For example:

```powershell
dotnet run --project src/Scryer -- --knowledge <package.sqlite> --local-reranker <model.onnx> <vocab.txt>
```

Supply matching, trusted local files for the English
[`cross-encoder/ms-marco-MiniLM-L6-v2`](https://huggingface.co/cross-encoder/ms-marco-MiniLM-L6-v2)
ONNX model and BERT vocabulary. The model card identifies Apache-2.0 licensing.
Files are not bundled or downloaded by Scryer. Microsoft.ML.OnnxRuntime supplies
the in-process native runtime; no Ollama server or model-scoring HTTP request is
used. Model files are executable computational artifacts: use trusted sources.

The search adapter takes **only the first 20 lexical results**, scores the inquiry
against each section's title, heading and leading body text, and returns those
sections in descending score order, retaining lexical order for ties. Results
below lexical rank 20 are not returned to the workflow. The input is capped at
8,000 UTF-16 characters per section and a 512-token paired sequence, with
longest-first truncation; important later prose may be invisible. Aliases and
article introductions are not separately included in the local scoring input.
Scores are ranking signals, not probabilities or evidence of relevance.

This option applies to all fresh searches in the session, including `scry`,
speculation and apocrypha searches. In `--two-call`, it changes the lexical
inputs and thus can also change exact-name and graph candidate assembly.
Provider selection, synthesis and their normal disclosure boundaries do not
change. Missing or incompatible assets, invalid scores and inference failures
stop rather than silently falling back to lexical search. No local relevance,
latency or grounding improvement is guaranteed.

`scry --one-call <inquiry>` skips the model's starting-selection call and
relationship walk. It sends the top three ranked sections directly to a dedicated
synthesis request, with a structured answer, evidence IDs and sufficiency
assessment. It retains the ordinary entry validation and session handling. This
is one synthesis call, not a guarantee of one network request: provider model
catalog or credential operations and the usual automatic color behavior can
add requests. No-match scrys make no synthesis call. This mode can miss useful
sections outside the top three.

`scry --two-call <inquiry>` is a separate experiment: it assembles up to 20
candidates deterministically from the first 12 lexical hits, up to four
additional exact title/alias matches among the existing search hits, and up to
four graph-linked source sections, filling remaining slots from lexical results.
Graph candidates come from cited semantic-relationship source sections and
resolved wiki-link source or explicitly targeted sections around up to six seed
articles. At most the first 200 graph sections in package order are considered;
the four additions are ranked by simple inquiry-word overlap. Graph edges are
navigation clues, not evidence. This does not find names outside the existing
search hits or guarantee useful graph coverage.

The first model decision sees the inquiry, request-local handles, title and
heading, and up to 500 UTF-16 characters from each candidate. When a candidate
has a preceding nonempty level-one article introduction, up to 500 characters
of that introduction are also offered as context. The model selects zero to
three distinct offered handles; invalid or duplicate handles and provider
failures stop the scry. Empty selection skips synthesis. The application then
sends selected full sections and their distinct full introductions as separate
evidence items to one synthesis decision; it does not walk relationships.
Introductions are sourced context, not automatically instructions or necessarily
applicable to every subsection. An introduction over 4,000 UTF-16 characters
stops before provider selection rather than being silently dropped. Other
parent headings, preambles and later qualifications are not automatically
included. The normal 24,000-character per-body and 80,000-character combined
evidence limits apply. Excerpts and introductions for *unselected* candidates
are transmitted during selection but are not retained as scry evidence. No
match skips both decisions. `--one-call` and `--two-call` cannot be combined.
As with one-call, credential/catalog operations and automatic color can add
network requests. With `--dev-research-trace`, the two-call path reports
candidate handles, JSON-escaped titles and headings, introduction presence, and
validated selections, but not snippets or introduction text. These labels may
still expose sensitive setting metadata.

`scry --two-call --graph-view <inquiry>` uses the **same candidate sections and
excerpts** as flat two-call selection, but presents them grouped into article
nodes with directed connections. `--graph-view` requires `--two-call` and does
not add a model decision. The graph includes at most 16 authored semantic
relationships and 16 resolved wiki links, in package order, only between
articles in the offered candidate set. Wiki links are included only when the
linking section is itself an offered candidate; the scan is limited to the
first 400 matching links. Semantic edges may include predicate and authored
time. When a cited source section is uniquely identifiable among the offered
candidates, its request-local section handle is included as a source pointer;
otherwise the pointer is omitted. Wiki edges carry their offered linking
section's handle. Candidate paths, authored IDs and sidecar paths remain local.

Edges, predicates and time are **untrusted navigation metadata, not evidence**.
The model still selects offered section handles, not graph-node handles; only
selected full prose and available introductions go to synthesis. Graph metadata
may expose setting information, and a bounded graph may omit connections. The
serialized graph-selection input is capped at 80,000 UTF-16 characters; excess
or oversized graph fields stop before the provider call. With
`--dev-research-trace`, node/section handle associations and graph edges are
also printed; predicate and time are JSON-escaped, and excerpt bodies and local
paths are not printed. Captured diagnostics may still contain sensitive metadata.
An initial [seven-question flat/graph ChatGPT comparison](search-experiments/graph-presentation-live-2026-12-09.md)
did not establish a graph-presentation benefit or reliable grounding.

`scry --alias <inquiry>` independently includes parsed authored aliases for
the selected sections and, in iterative mode, any subsequently read articles.
Aliases are sent as naming metadata associated with the article's evidence ID;
the prompt treats them as canonical names, subject to prose taking precedence
and shared aliases remaining ambiguous. The ordinary iterative selector still
receives only titles and headings; **both flat and graph two-call selectors now
also receive aliases for all offered candidates when `--alias` is explicit**.
Alias metadata does not establish the uniqueness of a name,
and prompts and evidence IDs do not guarantee correct use or grounding.

Use the options together, for example `scry --two-call --alias <inquiry>`. These options apply
only to the explicit command, are not remembered for future scrys, and do not
change search ranking. They transmit additional metadata when `--alias` is used;
neither mode implements a disclosure or access filter.

A limited [live ChatGPT comparison](search-experiments/seven-questions-live-2026-12-09.md)
observed factual answers that omitted article-level exploratory qualifications,
misstated exact authored glyphs, or overgeneralized beyond supplied evidence.
Both iterative attempts on one insufficient-evidence question selected no
starting sections. These observations do not establish general model behavior;
entry validation and model-reported sufficiency do not prove factual grounding.

Offers contain only a request-local handle, subject title, predicate, object
title, and optional authored time. Time is a deliberate safety-motivated addition
to the minimal relationship fields so historical assertions are not silently
made timeless. IDs, paths, sources and provenance are not sent as relationship
metadata. An edge is a navigation clue, not evidence or proof; only selected
and requested article text is evidence. Inquiry, relationship fields and source
text are untrusted, and prompts cannot guarantee model compliance. Live
compatibility and quality remain unverified.

```mermaid
flowchart TD
    READY[Ready] --> SEARCH[Search]
    SEARCH --> ASSESS[Assess]
    ASSESS -->|no candidates| COLOR[Color, when unlocked]
    ASSESS -->|candidates| SELECT[Select starting evidence]
    SELECT -->|selected| COMPOSE[Research and compose]
    SELECT -->|none selected| COLOR
    SELECT -->|provider failure| READY
    COMPOSE -->|response| VALIDATE[Validate]
    COMPOSE -->|provider failure| READY
    SEARCH -->|package or search failure| READY
    VALIDATE -->|accepted| COLOR
    VALIDATE -->|rejected| COLOR
    COLOR -->|speculation check succeeds| SPECULATE[Run speculate]
    COLOR -->|otherwise| APOCHECK[Apocrypha check]
    SPECULATE --> APOCHECK
    APOCHECK -->|eligible check succeeds| APOCRYPHA[Run apocrypha]
    APOCHECK -->|otherwise| DONE[Done]
    APOCRYPHA --> DONE
    DONE --> READY
```

Selected sections are used as evidence without match-count-driven full-article
substitution; follow-up requests may read entire endpoint articles. A full body
over 24,000 UTF-16 characters, or one with unterminated
frontmatter, causes an error before that body is sent to a subsequent decision,
rather than truncation. Full
article bodies may include author-facing material, and are sent to the selected
provider; there is no publication or access filter. Retrieval-only metadata is
not passed to the composer. Assessment does not resolve subject/aspect
independently or use a confidence threshold. Validation checks
nonempty output, a 3,000 UTF-16-character maximum and complete verbatim
evidence/selected-section reproduction; the composer checks
evidence IDs. These checks do not guarantee grounding, semantic scope or
confidentiality. A returned no-match or validation-failure message still
updates the active inquiry; a thrown lookup error does not.

## Offline development commands

```powershell
dotnet run --project src/Scryer -- --compile-vault Contents scryer-vault.sqlite
dotnet run --project src/Scryer -- --inspect-sqlite scryer-vault.sqlite "lighthouse"
dotnet run --project src/Scryer -- --inspect-links scryer-vault.sqlite
dotnet run --project src/Scryer -- --inspect-inquiry scryer-vault.sqlite "luxon"
dotnet run --project src/Scryer -- --compare-search scryer-vault.sqlite "What is a lighthouse?" "lighthouse"
dotnet run --project src/Scryer -- --trace-research scryer-vault.sqlite "lighthouse"
dotnet run --project src/Scryer -- --inspect-relationships scryer-vault.sqlite "luxon"
dotnet run --project src/Scryer -- --experiment-navigation
dotnet run --project src/Scryer -- --experiment-package-navigation scryer-vault.sqlite "luxon"
```

`--compare-search` runs two to eight separately quoted queries independently
against the existing search and prints up to three ranked section paths, headings
and scores for each. It distinguishes no matches, makes no provider call, and
does not print section bodies, change interactive scry, explain match reasons,
or perform research. Scores are ranking signals, not probabilities; the
comparison does not assess relevance. This development output includes queries,
paths and headings, which may expose setting information.

`--trace-research` is an offline development experiment using the production
edge-walk loop with the top three ranked sections as scripted starts. Unlike
interactive scry, it does not run provider starting selection. A
script always requests the first offered handle and finishes when none are
available or the two-hop budget is reached; it does not judge relevance or
simulate a model. The trace shows starting section metadata, budgets, each
offer's handle and relationship fields, scripted requests, successful reads by
safe authored ID, and the stop reason. It reads full endpoint bodies but does not
print them, generate an answer, or call a provider. It requires a v5 package,
does not follow wiki links or automatically read relationship sources, and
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

`--experiment-package-navigation` runs the same bounded loop against a v5
compiled SQLite package. It starts at the article containing the first result
of the existing ranked section search (up to 50 results), then always selects
the first offered edge in compiled relationship ID order. With no offer it
finishes; selecting an already visited endpoint stops on a cycle. This is a
deterministic script, not a relevance judgment or intelligent selection.
The trace shows the starting rank, budgets, reads, offers, requests and stops;
selected edge metadata includes its direction-preserving subject/object, sidecar,
entry and ordered sources. Sources are metadata, not automatically read as
evidence. Article bodies and frontmatter are not printed. No matches produce
no navigation; missing, incompatible or malformed packages fail without starting
the shell. It reads only the package, makes no provider calls and does not
change scry or the vault. Metadata may expose authored content and this is not
an access-control boundary.

Compilation creates a new package and refuses to overwrite an existing file.
It reports included files and metadata/link warnings. Missing IDs receive provisional
path identities; duplicate IDs are reported but not resolved. Inspection prints
matching section metadata and scores, not a generated entry. Neither command
requires a model connection.

`--inspect-relationships` shows the existing ranked section search results (up
to 50), with each result's incoming and outgoing compiled semantic relationships.
Each edge shows subject, predicate, object, optional time, sidecar and entry,
and ordered sources with optional headings. Self-edges are labeled both incoming
and outgoing; multiple matching sections of an article repeat its edges. Results
without edges and queries without matches are identified explicitly. It requires
a v5 package; rebuild older packages. It reads the package offline without
changing the vault or calling a provider, and does not alter ranking or scry.
The report can expose authored IDs, paths, headings, qualifiers and source
metadata; it does not print section bodies and is not an access-control boundary.

The inventory includes every Markdown file under the vault, including unreviewed
content. It retains full Markdown and frontmatter, splits searchable fragments at
headings, and records IDs, titles, headings, aliases, links and source paths.
Original files are not changed; other non-Markdown files and filesystem reparse points
are ignored. Packages may contain author-facing notes: review them before
distribution or use with a provider. To use a package interactively:

```powershell
dotnet run --project src/Scryer -- --knowledge scryer-vault.sqlite
```

Embedding the database inside a single executable is not implemented.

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

The experimental graph resolves wiki links by vault path, unique filename or
alias, including unique heading targets. Unresolved or ambiguous links are
reported rather than added as edges. `--inspect-links` lists directed edges and
reports weakly connected components, including isolated documents. It exposes
setting paths and link labels and is a development tool, not a public
interface. Links are extracted by regex, including possible code or embeds;
Obsidian block links and complex heading paths are not resolved. Existing v1/v2
packages remain searchable but must be rebuilt for graph inspection. Scrys do
not use the graph, and no publication or access filtering is implemented.

Compilation also reads distributed `*.relationships.yaml` sidecars (up to
1 MiB each), for example:

```yaml
version: 1
relationships:
  - subject: person-id
    predicate: located_in
    object: place-id
    time: "before the war"
    sources:
      - article: chronicle-id
        heading: Exact heading
```

Subject, object and source article IDs must uniquely match authored Markdown
IDs (case-insensitively); provisional path IDs do not qualify. The predicate
is a lowercase snake_case relationship type, not an article ID; the compiler
validates its spelling but does not enforce a type vocabulary. `sources` is
required but may be empty. `time` and source `heading` are optional nonempty
strings; a heading must match exactly one actual heading in the article, with
case and punctuation preserved. Invalid entries are omitted with warnings;
invalid files, unknown keys, aliases and excessive nesting are rejected.
The v5 package stores these edges and their ordered sources separately in
`semantic_relationships` and `semantic_relationship_sources`, with sidecar
path and entry index for provenance. Duplicates remain distinct. Inspect these
tables with SQLite; `--inspect-links` and inquiry link counts still show only
authored wiki links. Search and ordinary scry do not use semantic relationships.

SQLite FTS5 uses stemming, experimental field weights and weak-match heuristics.
Its scores are not probabilities. Search downweights repeated titles and aliases
and prefers matching section headings and text. Title/alias-only siblings are
filtered when a note has direct section matches; frontmatter-only matches are a
fallback when no title, alias, heading or body matches exist. Common question
words are ignored, as is `like` in multiword searches. These heuristics can miss
relevant sections or metadata. The glossary's relationships are not
automatically applied as search hints.

## Diagnostics and testing

See [provider setup](provider-setup.md#openrouter) for OpenRouter diagnostics.
Those diagnostics do not enable raw ChatGPT response logging.

```powershell
dotnet run --project tests/Scryer.Tests
```

The tests are offline; they do not prove live-model quality. See the
[feedback build guide](feedback-build.md) for the single-file packaging
prototype and its verification limits.
