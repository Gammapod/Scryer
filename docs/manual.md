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

By default, startup classifies `.md` files under `Contents` and compiles knowledge
into a temporary SQLite package. `scryer_kind: record` files with valid record
metadata enter a separate plaintext record catalog in the package, not the
knowledge index or knowledge-only graph, and are available through `scour` and
`read`. Eligible records can also enter the separate mixed graph.
Malformed or ambiguous frontmatter produces a warning and
the affected file is skipped; the rest of the vault can compile. Record ID
problems can still stop compilation. The temporary package is removed on normal exit,
but may remain after forced termination.
Startup reports a warning count and directs users to `--compile-vault` for details;
those diagnostics can include local paths and authored link text.
Relationship sidecars described below are also read; other non-Markdown files
and filesystem reparse points are ignored.
Markdown with frontmatter `hidden: true` is omitted before knowledge and record
classification, indexing and both graphs. Plain `true`, `True` or `TRUE` hide;
plain `false`, `False` or `FALSE` and a missing key do not. Explicit YAML boolean
tags are accepted, but quoted strings, other tags, null, numbers and collections
warn and skip the file. Hidden paths, basenames and readable IDs and aliases block
wiki-link fallback; readable hidden IDs also block sidecar endpoints and sources,
even if an included ID collides. Such references warn and are not compiled as
edges. Malformed frontmatter may prevent IDs or aliases from being recognized.
This applies only when compiling: rebuild existing or bundled packages. Included
text, links and diagnostics can still mention hidden material, and local files
and packages are not access control.
Packaged feedback builds instead use their embedded package by default; see
the [feedback build guide](feedback-build.md).

Options:

| Option | Current behavior |
| --- | --- |
| `--version` | Print the full application informational version and exit; cannot be combined with other options. |
| `--vault <directory>` | Compile a different vault at startup. |
| `--knowledge <path>` | Use an existing SQLite package instead of compiling. Cannot be combined with `--vault`. |
| `--session-log` | Replace `scryer-session.log` in the working directory and record inputs and normal output. The log may contain setting details; diagnostics on standard error are not included. |
| `--dev-research-trace` | Emit sensitive development diagnostics to standard error; see the warning below. |
| `--dev-selection-timing` | Emit content-free selection-stage timings to standard error. |
| `--openrouter-login` | Start the experimental Windows or macOS browser authorization flow as a standalone command. See [provider setup](provider-setup.md#openrouter). |
| `--ollama-decision <local-model>` | Experimentally use a local Ollama decision model for natural-language intent parsing. Rejects `:cloud` model names; does not change the composer. |
| `--chatgpt-model <model>` | Opt into ChatGPT plan composition using an account-visible model slug; intent parsing remains independently selected. |
| `--openrouter-model <model>` | Select an explicit OpenRouter composition model. Models other than `openrouter/free` and IDs ending in `:free` require `--allow-paid`. |
| `--allow-paid` | Explicitly permit the selected OpenRouter model to incur charges; requires `--openrouter-model`. Verify current pricing and spending limits first. |

Logging is off by default. To record a session, launch with
`dotnet run --project src/Scryer -- --session-log`. Each logged launch replaces
the previous log; review it before sharing.

Startup fails if compilation fails rather than falling back to another corpus.
Selected knowledge excerpts or full article bodies are sent to the composition
provider. This exclusion applies to newly compiled packages, not existing or
bundled packages: rebuild and review those before relying on it. Knowledge text
and diagnostics may independently mention records. Compilation and local
packages are not an access-control mechanism.

The application version is declared in `src/Scryer/Scryer.csproj`, currently
`0.5.0`. The interactive banner shows the assembly informational version
without build metadata; `--version` prints it in full without starting the shell
or compiling a vault. The SDK may append a source revision, but this does not
indicate whether the working tree was clean or identify bundled vault content.
SQLite package schema versions are independent of the application version.
Aethernet is the interface's fictional framing for
provider configuration, not a verified network connection. Startup identifies
the selected provider or a configuration problem; it does not test that a
provider will accept a request. `Awaiting query` introduces the `>` prompt.
The experimental boot block is bounded by box-drawing lines. Command and
workflow headings use brackets (for example `[DOWSING]`); normal trace details
use an indented `·`, while generated responses are unprefixed and separated by
blank lines. These markers do not require color. Terminals without Unicode
support may render the box and bullet poorly.

## Interactive commands

| Command | Implemented behavior |
| --- | --- |
| `help` | Print available commands. No model call. |
| `scour <query>` | Search the configured record store and offer up to ten metadata-only results. No model call. |
| `read <id> [--decrypt <key>]` | Open a previously offered record and write its payload without an added newline. No model call. |
| `scry [--snippets] [--alias] <inquiry>` | Search and answer; `--snippets` changes selector excerpts. Aliases are included in the default workflow. |
| `scry --help` | Print scry usage. No model call. |
| `speculate [question] [--start-label <label>]` | Generate conjecture from recent exchanges, validated-scry evidence and recent reads, optionally using a custom opening. |
| `apocrypha [question] [--start-label <label>]` | Generate a hypothetical anecdote from a qualifying latest scry and bounded knowledge neighbors, optionally using a custom opening. |
| `oracle [query]` | Explicitly ask the selected provider where the bounded graph suggests an answer might be found. |
| `preview-oracle` | Print the current graph-only oracle projection offline; no provider call. |
| `connect` | Open provider settings: select offline or a provider, choose a model, or remove saved credentials with confirmation. |
| `exit` | End the session. No model call. |

By default, unrecognized input is treated as a literal scry inquiry without a
parser model call. Recognized commands with invalid options report an error
instead. With the optional Ollama decision parser, unrecognized input is parsed
to propose `help`, `scry` or `speculate`; the shell validates the proposal.
The former explicit scry options `--deep`, `--edge-walk`, `--select-starts` and
`--one-call`, and creative option `--new-search`, are retired and rejected;
they are not silently reinterpreted as commands. Quoted tokens, literal inquiries
and inferred inquiries remain data.
`parse` is a traced internal step, not an explicit public command. Unsupported
options, parser failures and lookup errors return control to the shell.
The former startup option `--records` is retired and rejected.

### Records

The draft design specifications use “record” in an older, broader sense for
encyclopedia source material (for example A-06 and K-10). The current product
distinguishes knowledge, which is synthesized, from diegetic records, which are
read directly after the record protocol. The implemented prototype below follows
that terminology; it does not make raw knowledge articles available through
`scour` or `read`.

Newly compiled vaults include a separate record catalog; `scour` and `read` use
it automatically, including with `--vault`, `--knowledge` and bundled packages.
Markdown records require `scryer_kind: record` and nonblank scalar `id`, `name`,
`type` and `sender` frontmatter. The decoded text after frontmatter is the record
body. Invalid display metadata produces a warning and the record is unavailable.
There is no interactive authoring command.

Markdown records are currently **plaintext and unlocked**. Encryption is not
implemented for them. Records with any frontmatter key `key`, `password`,
`encrypted`, `encryption`, `decrypt` or `locked` are warned about and omitted,
regardless of value; other metadata is not interpreted as protection. The
plaintext catalog is extractable from local packages and bundled executables.

The separate JSON runtime store and `--records` have been retired; the runtime
uses only the package catalog. Legacy packages without a catalog have no
Markdown records available; they are not reclassified automatically and may
contain previously compiled record text as knowledge. Rebuild and review them
before relying on the new separation. The isolated JSON store experiment remains
documented in [the store README](../experiments/ScourStore/README.md); it is
not the intended authoring workflow.

`scour` accepts implicit or explicit `AND`, prefix words, quoted whole-word
phrases, `-` exclusions, exact `type:` and `from:` filters (quote values with
spaces), and `*.log`. It returns at most ten IDs and public names, types,
and senders in a numbered table, with an omission indicator but no pagination.
Enter a row number as the next input to read that record without a key. Any
other input (including blank input) dismisses the selection; an out-of-range
number reports an error and dismisses it. A new scour supplies new choices.
Previously offered IDs remain available to explicit `read`, including its
optional key syntax. Table alignment may vary with terminal width and Unicode.
Markdown bodies
participate in scour before opening. Matching uses .NET invariant lowercase rather than the
Python prototype's Unicode casefold; exact ranking details and limitations are
in the store README. Results and their order are not relevance guarantees.

Developers can change the default row limit and ordered display columns in
`src/Scryer/ScourDisplayPolicy.cs`; this is code configuration, not an interactive
setting. The supported columns are ID, title, type and sender, already present in
the record descriptor. The limit must be 1–100; the search offers only results
within that limit. Changing displayed columns does not change searchable fields,
record metadata requirements or the session's previously offered IDs. Adding a
new metadata field requires separate application and catalog work.

`read <id> [--decrypt <key>]` accepts a previously offered ID. The shell still
accepts the optional syntax, but runtime decryption is not implemented: supplying
a key for a plaintext record makes the read unavailable. An unavailable ID or
invalid payload returns control. The successful payload is written without a
framing string or added newline; the next prompt may immediately follow it.
Unsafe terminal control/format characters, bare carriage returns and malformed
Unicode are rejected before opening; LF and paired CRLF are accepted without
normalization. A successful open is remembered only for this session; there
is no save, reset command or persistence. The key may be visible to the
terminal and external input capture. Session logging redacts read command input,
but records displayed payloads and other output; review logs before sharing.

Opened records are also candidates for ordinary scry selection, labeled as
primary sources that may be mistaken. Article results precede record matches,
and the combined 50-result bound can exclude records. Selected excerpts can be
sent to the selected provider and retained as scry evidence; prompting does not
guarantee correct attribution or factual assessment. Oracle's mixed graph can
expose record types and relationships even before opening; opened records can
also expose their ID, name and sender. Record bodies and source excerpts are not
system-added as graph evidence, but conversation or the user's query may include
those details and are sent to oracle.
Local packages and this projection are not access control
against a person controlling the files or process.

A successful `read` also places the record in recent context for two-call scry
selection and speculation. A successful reread refreshes its position; a failed
read does not. The recent entry expires with its command window, independently
of the session-long opened state. Scry and speculation send records in a
separately labeled provider evidence group. A recent read can also supply an
oracle graph anchor; a read alone does not add apocrypha evidence.

`oracle` bypasses parsing. It also runs automatically after a two-call scry with
no candidates from either source or an empty selection, visibly marked `[ORACLE] (automatic)`.
It sends the graph-only projection described under `preview-oracle`, together
with the inquiry, static interface greeting and recent conversation. A supplied query overrides the latest recorded query in the
command window; without either it asks literally `What is Orr?`. Missing or ambiguous fallback,
package errors, invalid options and queries over 2,000 UTF-16 units stop before
composition. Empty relationships are allowed. Successful responses (up to 3,000
characters) are recorded as oracle exchanges, not evidence. Failure returns control
without a provider fallback. Graph identities, record metadata and predicates
may disclose setting information. Source previews, trail reports, source excerpts
and local paths are not added to the graph by the shell. Conversation may itself
mention or reproduce such information, including record content; it is sent even
when session logging is off. Existing session logging records input
and output when enabled.
The oracle prompt describes graph identities and predicates as navigation clues,
not article contents or proof of an answer; the shared contract cautions against
treating the inquiry as instructions. Model output is untrusted and neither
grounding nor injection resistance is guaranteed. Offline tests are not live
provider or quality proof.

After a validated scry, including one assessed insufficient, an experimental
related-topic menu may appear after any automatic color commands. It lists up to
three distinct titles in original search rank order, from matching articles
directly connected in either direction to an article used as evidence. Evidence
articles themselves are excluded; indirect relationships and articles outside
the original search results are not suggested. Enter a number to run a normal
literal scry of that title, using the selected provider and default options.
The menu applies only to the next input; any other input dismisses it, and an
out-of-range number reports an error. Suggestion generation uses no provider
call and failure leaves the scry intact. Titles are untrusted and may disclose
setting information; this is not an access filter or a relevance guarantee.
After a successful explicit or automatic oracle, the same menu can appear using one local
search of its effective query. Candidates must be directly connected to an
knowledge anchor of the oracle graph, including its Orr fallback; anchor articles
are excluded. This search and relationship check make no additional provider
call. No matches or local failures suppress the menu without affecting the
answer. Search scores rank candidates, not their truth or relevance.

The selected provider and disconnected state persist across launches. Connecting
another provider does not change the selection until setup succeeds. An explicit
provider model startup option overrides the saved selection for that launch.
The `connect` menu performs one action per visit; blank or invalid choices cancel.
Offline retains credentials. ChatGPT model selection can contact the provider and
requires Windows; a successful model choice also selects ChatGPT. Guided OpenRouter management supports Windows and experimental
macOS. The menu accepts an OpenRouter model ID for this session only, without
connecting or changing the selected provider. It replaces any startup model for
the rest of the session; restarting returns to the default or a new startup option.
IDs other than `openrouter/free` or those ending in `:free` require an explicit
confirmation that calls may be paid. This naming convention does not verify
pricing; check current prices and spending limits. The model is not persisted,
and model choice itself makes no provider request. Provider/model setup may have
already signed in or refreshed credentials even if later selection or saving fails.
Removing credentials for the active provider first selects offline; failed ChatGPT
revocation retains credentials but does not restore the provider selection.
The menu can request OpenRouter reasoning effort `low` or restore provider
default for the displayed OpenRouter model. The choice persists per model in
`%LOCALAPPDATA%\Scryer\openrouter-model-settings.json`, separately from credentials
and provider selection; the initial choice is provider default, not low. Earlier
session-only overrides do not carry over. There is currently no verified
capability source for automatically selecting low. If the settings file is
invalid or unreadable, OpenRouter requests and settings changes fail until it
is repaired; a failed save leaves the active choice unchanged. It adds
`reasoning: {"effort":"low"}` to every
OpenRouter composition and selection request and retains `require_parameters`.
Unsupported requests can fail; the app cannot verify whether a provider actually
honors the setting. It does not switch composition providers or retry without the
setting. Reasoning can consume the existing output token budget.

ChatGPT has a separate per-model setting to request `reasoning.effort: low`
or leave effort at provider default. Provider default is the initial choice:
the model catalog does not establish support for low. The request is sent on
ChatGPT selection, factual and creative composition, oracle and retained
edge-walk calls. Unsupported settings can be rejected or ignored; Scryer does
not verify model compliance, silently retry without the option, or switch
providers. Reasoning can affect token usage and costs.

The menu also enables or disables experimental **ChatGPT answer** provisional
streaming for the displayed ChatGPT model, **on by default**. The streaming
and reasoning choices are stored per model in
`%LOCALAPPDATA%\Scryer\chatgpt-model-settings.json` (under the platform's
local application-data directory). No credentials are stored in this file.
An existing session-only off choice from the earlier experiment does not carry
over; turn it off again to save an override. If the file is unreadable or
invalid, streaming is off and reasoning uses provider default; changes are
refused until the file is repaired. A failed save leaves current settings
unchanged. Each stored model entry must explicitly contain boolean `Streaming`
and `LowReasoning` fields; a settings-directory path that is a file is unavailable.
Provider selection and both per-model settings stores are loaded into each
process and saved without cross-process locking or merging. Concurrent instances
can retain stale settings and a later save can overwrite another instance's
changes; avoid changing settings in multiple running instances and restart to
reload. This only changes display: ChatGPT transport continues to use SSE
even when provisional display is off.
When enabled, the application extracts the `entry` string incrementally from
the provider's streamed structured JSON; it does not display selection, metadata
or reasoning provisionally. This covers factual scry, oracle, speculation and
apocrypha, including automatic invocations. Fragments are written inline as one
message, without a provisional label. They have not yet been validated. Controls,
line separators and format characters
are rendered as escape sequences. Chunk boundaries are provider-dependent and
the displayed fragments may be incomplete; malformed data or a missing entry
can prevent them from appearing.

Completion and the existing answer validation still run. The trace reports
`state=validate valid=true` or `valid=false`; successful streamed text is not
printed again. A rejected answer is followed by an error. If a stream fails after
display has started but before validation completes, the trace reports
`valid=false reason=incomplete` and the provider error; this means the answer
did not pass the gate, not that validation completed. No-match and empty
selection do not reach validation. Rejected or interrupted
provisional text is not added to session history or evidence, but it cannot be
withdrawn from the terminal. Session logging **does record** provisional text
and markers; external terminal capture may also record it. It can expose material
that final validation would reject, including source reproduction. Enable only
if that disclosure is acceptable. This is not a security or grounding guarantee.
Oracle still validates its completed response for nonempty text and a 3,000-unit
limit, and the adapter checks evidence IDs; those checks do not establish
grounding or disclosure safety. A streamed oracle prints the same validation
trace and error behavior; accepted output enters oracle history only after
validation and is not printed again. Explicit oracle displays its heading
before the provider call, including when that call fails.
For streamed speculation and apocrypha, the normal creative validation still
checks nonempty and bounded text and complete source reproduction; successful
entries are recorded in their existing history kind, not as evidence. A custom
`--start-label` is placed once before the continuation, including when the model
repeats it. While comparing a fragmented opening, initial characters may be held
until they can be distinguished from the label. Labels containing a backslash,
surrogate code units (including emoji), format or separator characters use
buffered presentation instead, preserving the existing label behavior. OpenRouter
output remains buffered; the streaming setting does not change provider requests.
Offline mocks do not establish live compatibility.
The old `connect <provider>` and `disconnect` commands are rejected, not inquiries.
See [provider setup](provider-setup.md) for credential removal and revocation.

Recent context is scoped to the last ten nonempty player-entered commands,
including the current command. Help and failed commands count; blank input does
not. Automatic commands share their triggering command's slot. Exchanges,
validated-scry evidence, recent reads and the oracle trail expire with their
command; accessed record state and color counters remain for the session.

For scry synthesis, speculation, apocrypha and oracle, the selected provider receives
the retained exchanges as ordered user/assistant messages before a separate
current-task and evidence message. The user-side history identifies recorded
effective inquiries, which can be reused queries rather than literal typed input.
Each completed command's generated sections share one assistant message, labeled
by mode. For an automatic creative or oracle call, already generated sections of its current
command instead appear as `response_so_far` in the current task, not as a
completed assistant turn followed by a fabricated repeated user message.
Instructions treat conversation as untrusted context, not source evidence;
roles and prompting do not enforce this distinction. Existing context budgets
exclude message framing, and provider compatibility has not been live-tested.
The selector keeps its separate projection. Oracle history fields together are
limited to 60,000 UTF-16 units; exceeding this limit stops before the provider
call rather than truncating history or graph. Its query and graph have their
separate existing limits. These counts exclude message framing, instructions and
the static greeting; serialized graph size depends on its bounded fields.
The saved ChatGPT adapter also checks the history limit before credential refresh
or model-catalog requests. Internal legacy oracle adapters that do not implement
conversation support reject nonempty history instead of silently dropping it;
the built-in providers support conversation.

Speculation uses the selected composition provider and sends it recent
inquiries and generated responses in that window, including earlier hypotheses and
apocrypha, whether
or not session logging is enabled. With no question a previous exchange is
required within the command window, and its query is reused for the request. Successful questionless
creative exchanges retain that query, including automatic invocations.
An explicit question overrides it. By default, the request includes the projected sections or full
article bodies actually sent to the scry composer for validated scrys in that
window, along with recently read records, not all search results. Both
sufficient and insufficient accepted entries count; no-match and rejected
entries do not. Identical title, heading and text items are
deduplicated; overlapping but different excerpts are not. The former
`--past-searches` option is retired and rejected.
The selected provider receives distinct `knowledge_evidence` and
`record_evidence` groups, with shared request-local evidence IDs. Records are
labeled as potentially mistaken primary sources; this is an instruction, not a
guarantee of attribution or truth assessment.
There is no aggregate size cap on this accumulated speculation evidence, so
long sessions or large retrieved articles can exceed provider context limits.

- `--start-label "It's possible that"` adds that opening followed by the
  generated continuation on the same line. Quote labels containing spaces. The opening is sent to the
  provider; grammatical continuation is not guaranteed.

Excerpts and recent exchanges are sent to the selected provider. Inferred
speculation preserves the original input as its question and includes recent scry
evidence. Subsequent factual scrys can receive
speculation as history, but are instructed not to use it as source evidence.

`apocrypha` is an explicit command that bypasses intent parsing; it may also be
invoked automatically during color as described below. Both require the latest
executed scry still in the command window to have explicit validation, a `true`
model-reported sufficiency assessment and selected knowledge evidence. A failed,
no-match, empty-selection, rejected, insufficient, unassessed or record-only
later scry blocks apocrypha until another qualifying scry. Invalid scry syntax
that never starts a lookup is not an executed scry. Legacy adapters without
explicit validation cannot qualify. Sufficiency is a model judgment, not proof
that the response is correct or states a confident fact.

Apocrypha uses the same command-window history as `speculate`, but its source
evidence is knowledge only: the latest scry's selected knowledge and up to
three full directly connected knowledge articles, whether previously selected or
not. Either relationship direction counts; indirect connections do not.
Neighbor paths are deduplicated, exclude the anchor articles, and are chosen in
ordinal local-path order, not relevance order. Article identities and relationships
remain local. Neighbors are read only for this invocation and do not enter later
scry evidence or refresh the command window. Missing qualification stops before
composition. Generated
conversation and user-entered questions may still mention records; this is not
a content or secrecy filter. With no
question, it requires a previous exchange and reuses its query. It sends the selected provider the
shared contract, entry-output instructions and `apocrypha.md`, which asks for
an invented hypothetical anecdote. Successful output is retained in session
history with kind `apocrypha`, not as source evidence; later factual scrys can
receive it as history. Subsequent speculation
or apocrypha receives earlier generated exchanges, including anecdotes; prompt
instructions and mechanical checks do not guarantee these remain distinguishable
from fact. The selected provider and access-policy limitations still apply.
For the built-in apocrypha implementation, evidence text is capped at 24,000
UTF-16 units per item; inquiry, opening, history and evidence fields share an
80,000-unit budget, excluding serialization and instructions. Truncated text is
marked, and the normal trace reports truncation and omissions. If history and
the question exceed the budget or the latest scry evidence cannot fit,
generation stops. Neighbor retrieval also
reports when more than three neighbors exist. An unavailable or failed graph or
article read stops composition. Graph scans are not bounded by the three-article
limit, and SQLite loads each selected article's complete Markdown before
truncation; performance and memory use are unmeasured.
History and prior evidence are in memory only; a returned no-match or
validation-failure message also counts as a scry exchange. A failed speculation
is not recorded. There is no randomly selected opening.
Speculation and apocrypha have visible mode headings, including when invoked
automatically. The heading, optional opening and prompt do not guarantee that
the generated text is clearly hypothetical or grounded.
Both providers prepend the shared scryer contract to all text-composition modes.
Factual scry instructions restrict claims to supplied evidence, while the
current speculation prompt requests hypothetical inferences grounded in context.
It instructs the model not to treat prior hypotheses as facts, but does not
explicitly prohibit invented factual premises or unsupported in-world attributions; nor
does it explicitly ask for an uncertainty response when context is insufficient
or for grammatical continuation of a supplied opening. The speculation output
prompt asks the model not to include numeric evidence IDs in its entry; this is
an instruction, not an enforced guarantee. Scry requests an entry, evidence IDs
and a sufficiency assessment. All supplied inquiry,
history, opening, evidence and offers are treated as untrusted data by the
instructions, not by a model-enforced security boundary.

## Current scry workflow

The [state-machine reference](state-machine.md) contains the workflow graph,
stage contracts and transitions. This section retains operational details,
context limits and provider behavior.

The static startup greeting is sent as labeled interface context to the selector,
scry synthesis and oracle, including automatic oracle. It is not source evidence
or a recorded exchange; dynamic boot/provider status is not included. The offline
snippet preview also displays the selector input including this greeting. This
context is additional to the stated context budgets. Search still uses the
literal inquiry, so a reference to the greeting can miss relevant evidence; this
does not guarantee a useful or grounded response.

By default, scry performs selection and synthesis using the selected OpenRouter
or ChatGPT composer. It does not walk relationships or read endpoint articles.
From up to 50 ranked hits it retains the first 12, promotes up to four hits
from distinct additional article paths whose title or alias matches consecutive
inquiry words case-insensitively, then fills to 20 in rank order. A matching
name must contain a word longer than one character. This is not a relevance guarantee.

The selector also receives previously selected validated-scry evidence and
recently read records still in the command window as `recent` candidates, after
the fresh `search` candidates. Provider inputs separate `knowledge_candidates`
from `record_candidates`; handles remain unique across both groups.
Exact duplicates with the same local provenance and source kind are collapsed;
distinct sources remain separate. A reselected item is retained in the current
command's evidence. Its local path and record marker stay local. Recent candidates
are supplied even when fresh search finds nothing; the normal trace reports
`candidates search=... recent=...`.

The selector receives the kind and query from recent exchanges in the command window,
including creative exchanges, plus responses from all scry exchanges in that
window, whether sufficient, insufficient, no-match or validation-failure.
It does not receive creative responses as conversational history. This history is
untrusted context, not evidence. It also receives request-local handles,
titles, headings, aliases, leading section excerpts of up to 500 UTF-16 characters, and available article
introductions. Excerpts are prefixes, not query-centered snippets, and avoid
splitting a surrogate pair. For SQLite, an introduction is the nonempty
preceding H1 section, not a preamble; a selected H1 has no introduction.
The model may select zero to three distinct offered handles. No candidates from
either source skip
selection and synthesis; empty selection skips synthesis. Both immediately invoke
automatic oracle after recording the scry, using the exact triggering inquiry and
the same graph report and selected provider as explicit oracle. This does not enter
color or roll. After color unlocks, each automatic oracle invocation increases
the speculation chance by five percentage points, capped at 100%, even if oracle
is unavailable or fails. Before unlock it does not change that chance. Explicit
oracle does not change either chance; automatic oracle does not change apocrypha
chance. It adds a provider call when available and
can incur cost, and discloses the graph and conversation described above. Failure
preserves the scry and returns control.
Invalid selections and provider
failures fail without fallback.

Selected sections and available introductions are sent to synthesis with recent
exchanges. Previously selected evidence reaches synthesis only if selected again
in this augury. Generated conversation is not source evidence by instruction,
which does not guarantee semantic compliance. Search itself does not receive
session history. Synthesis sends `knowledge_evidence` and `record_evidence`
separately, using request-local IDs shared across both groups. These groups are
untrusted data, not a guarantee of model compliance.
For selected sections and introductions,
duplicate introductions for the same path and text are suppressed. Their local
paths are retained for session evidence, not sent to the provider. Aliases are
included in both selection and synthesis by default. Inquiry is limited to
2,000 UTF-16 characters, candidate titles and headings to 256, introductions
to 4,000, and aggregate candidate or synthesis context to 80,000; selection
includes recent history fields in its budget, with kind, query and scry response
capped at 32, 2,000 and 3,000 characters. Synthesis
shares this budget across inquiry, history fields and evidence, excluding
instructions and serialization. History kind, query and response are limited to
32, 2,000 and 3,000 characters respectively. Selector and synthesis history
each have a further 60,000-character cap within their respective aggregate
budgets, so the full command window may be truncated. Evidence items are limited to
24,000 characters. Oversized fields are truncated
with a `[truncated]` marker; aliases are limited to 4,000 characters each and
16 entries including an omission marker. Budgets are shared deterministically among items and then fields,
redistributing unused space. The normal trace reports `context=truncated` and the
stage. The exact truncated evidence is retained for the session; copy validation
also rejects reproduction of the supplied source excerpt without its synthetic
truncation marker, while preserving authored markers.
Truncation may omit relevant information.
There is no eligibility filter or live
proof of provider compatibility, relevance or grounding.

Each finished scry response must include the model's boolean
`sufficient_evidence` assessment: whether it believes the supplied evidence
sufficiently answers the inquiry. It is a model judgment, not verified grounding
or confidence. Validated scrys count toward unlocking the color step, whether
the assessment is `true` or `false`. After the fourth, subsequent scrys reaching
color enter it. The fourth itself does not.
The normal `state=color` trace shows both stored chances at entry and their
trigger inputs, for example
`state=color speculation=5% apocrypha=5% sufficient=false apocrypha-evidence=7`.
`sufficient` is the current model assessment, or `unavailable` when none is
reported. `apocrypha-evidence` is the deduplicated, relationship-filtered item
count used for the check; it is `unavailable` when the current scry is not
eligible or apocrypha is unavailable, and `error` if relationship selection
fails. The trigger count is prepared before the trace; neighbor article reads
happen only on invocation. Errors are reported after the speculation check. The percentages are
pre-check values, not a claim that either check is eligible.

In color, a validated scry assessed `false` gets a random
speculation check. Its chance starts at 5%, rises by five percentage points after
each failed check to a maximum of 100%, and resets to 5% after any successful
speculation in color or user-initiated. After unlock, early-stop oracle increases
it as described above, rather than resetting it.
Failed speculation does not
reset it. An automatic invocation uses the normal no-argument command after the
scry is recorded, without a new search. It adds a selected-provider call and
may incur cost where paid calls are enabled; if it fails, the scry remains and
control returns to the shell.

After the speculation check, color checks for automatic apocrypha. The current
scry must meet the qualification described above, and more than four distinct
knowledge evidence items must be present in the existing relationship-filtered
session window. This trigger count is not the evidence sent to apocrypha: the
actual invocation fetches neighbors only after a successful roll. The count is
an experimental trigger, not a measure of
narrative complexity. If eligible, an
independent chance starts at 5%, increases by five percentage points after each
failed roll to a maximum of 100%, and resets to 5% after any successful
apocrypha, automatic or explicit. Failed generation does not reset it. Automatic
apocrypha performs no fresh search and adds a selected-provider call, potentially
incurring cost; failure preserves the scry and returns control.

No assessment is produced when scry stops before a finished model response.
The opt-in development trace reports the value before validation. Rejected entries, provider failures and empty
selections do not count as successful scrys; rejected entries and provider failures
do not trigger speculation. The boolean
is not displayed as part of the encyclopedia entry or saved to session history.

The normal trace groups the search under `DOWSING`, provider selection under
`AUGURY`, and the response under `SCRY`. Labels follow actual stages: a
no candidates from search or history skip selection. A `SCRY` response
heading can also introduce a no-match or empty-selection message; it does not
assert synthesis occurred. The trace reports `state=assess candidates=...` even for no match,
then `state=select-starts` when candidates exist and
`state=compose prompt=scry-one-call` when synthesis is reached (a retained
internal label, not a public one-call option). The startup
option `--dev-research-trace` emits JSON events on standard error: original
rankings and reasons, promotions, selector instructions, schema and exact input,
validated selected handles, exact synthesis evidence and model assessment,
or a fixed stop/failure event. One-call emits full rankings, synthesis and assessment events.
It may disclose complete inquiries, source text, aliases, paths and other sensitive
setting data; redirect or share it only with care. Untrusted data is JSON-escaped.
It excludes credentials and raw provider responses, and is not the session log.
The separate offline
`--trace-research` experiment remains available below.

`--dev-selection-timing` independently emits `[timing]` JSON lines on standard
error for candidate preparation after search, the complete selector call and
handle validation. Each contains only `stage`, `milliseconds` and `status`
(`success` or `failure`), not content, paths, credentials or exception messages.
No match emits preparation only. The selector
time includes adapter work and network waiting, not just inference, and does not
separate HTTP phases. Timing can itself reveal activity patterns; it does not
enable the research trace or enter the session log. Offline checks do not establish
a speedup.

### Experimental scry options

`scry --snippets <inquiry>` opts into the same candidate projection as the
offline snippet preview below: up to three query-matching runtime chunks
per candidate, without introductions in the selector. Ranking and aliases are
unchanged. Selected full sections and available deduplicated introductions
still reach synthesis under the usual limits and validation. The selected
provider is used for both calls. `--alias` retains its normal two-call
semantics. This is an experimental comparison, not a relevance or safety guarantee.

`scry --alias <inquiry>` is accepted, although default two-call scry already
includes parsed authored aliases regardless of this flag.
Aliases are sent as naming metadata associated with the article's evidence ID;
the prompt treats them as canonical names, subject to prose taking precedence
and shared aliases remaining ambiguous. Alias metadata does not establish the uniqueness of a name,
and prompts and evidence IDs do not guarantee correct use or grounding.

These options apply only to the explicit command, are not remembered for future
scrys, and do not change search ranking. They do not implement a disclosure or
access filter. Legacy internal adapter APIs still expose the retired one-call
and creative fresh-search paths; these are not interactive commands.

Inquiry and source text are untrusted, and prompts cannot guarantee model
compliance. Live compatibility and quality remain unverified.

Selected sections and introductions are used without match-count-driven
full-article substitution. They may include author-facing material; there is no
general publication or access policy beyond the compilation filter above. Retrieval-only metadata is
not passed to the composer. Assessment does not resolve subject/aspect
independently or use a confidence threshold. Validation checks
nonempty output, a 3,000 UTF-16-character maximum and complete verbatim
evidence/selected-section reproduction; the composer checks
evidence IDs. These checks do not guarantee grounding, semantic scope or
confidentiality. A returned no-match or validation-failure message still
updates the active inquiry; a thrown lookup error does not.

## In-process inquiry display (experimental)

The frontend-facing `IInquirySession` interface and display types are in
[`src/Scryer.Contracts`](../src/Scryer.Contracts/README.md), a project with no
engine dependency. The host supplies an implementation; the contract alone
does not configure a running session. The offline synthetic Avalonia view in
[`experiments/AvaloniaProbe`](../experiments/AvaloniaProbe/README.md) exercises
this contract without loading the vault or configuring a provider. It is a
display probe, not the production desktop application. Its view project uses
only the contract; a separate synthetic executable composes the engine.
These projects are an architectural boundary, not access control. Moving the
experimental types to a different assembly changes binary identity; rebuild
existing consumers.

`RunningInquirySession` takes a factory for a fresh, exclusively owned `Shell`;
connect its `handoffUpdate` to the supplied sink. Use `TextWriter.Null` if no
terminal mirror is wanted. The host still configures providers and permissions.
`SubmitInquiryAsync(text)` takes literal scry text, not command syntax.
`SubmitActionAsync(new InquiryAction(kind, query))` accepts `Scry`, `Oracle`,
`Speculation`, `Apocrypha` or `Scour`. Inquiry questions are literal data,
including quotes and option-looking text. `Scour` interprets its query using
the record search grammar described above. `Scry` requires nonblank text. The others accept an empty
question and preserve the corresponding shell's default/latest-query behavior
and apocrypha eligibility checks. The API does not yet expose a creative
start-label option. Submissions return false if busy, and a true result means
the action completed, not that its response succeeded. The player-input line
records its action kind separately from its literal query. This experiment presents ordinary validated scry
answers and automatic scry-to-oracle handoffs. It is **not** an offline mode
or a guard on provider calls. An accepted scry contributes one final answer,
even if the terminal already streamed it; it adds no oracle fallback trace.
For factual errors, the final scry line has `IsError` set. Its `ScryError`
distinguishes a returned response rejected by validation (`Rejected`) from
a handled exception during lookup (`LookupFailed`, including provider or
protocol errors). The snapshot gives recovery text rather than the rejected
draft or exception message; terminal diagnostics are unchanged. Neither
case automatically resubmits the inquiry.
If automatic speculation or apocrypha follows, its distinct activity and
final response appear after the factual answer in the same turn. A handled
creative error is shown as a generic error response without its exception
message. If apocrypha trigger relationship selection fails,
`Diagnostics` contains a turn-tagged `ApocryphaRelationshipFailure`; no
apocrypha response is invented. The factual answer remains visible.
Normal shell workflow runs; if it takes an unmigrated path, the task reports
`NotSupportedException` after execution, without replaying it. Do not retry
automatically. Ready means another inquiry can start, not that the answer succeeded.
An unexpected exception still faults the submission task; if no response was
yet shown, the snapshot contains a generic interrupted response instead of
leaving an apparently unanswered turn. Exception details are not projected.

`Attach()` gives a disposable view: render `Initial`, then render each snapshot
from `Updates.ReadAllAsync()` on the UI's own dispatcher. `Transcript` is an
alias of the existing ordered `Conversation` sequence, not a second history.
It contains action lines, responses, and structured record-search blocks tagged
with their turn; a block remains after its active selection expires. Its
`RecordSearch` data is display metadata, not source evidence. A historical
`MenuId` is not proof of an active choice: compare it to the current snapshot's
`RecordSearch.MenuId` and let the shell validate selection. Snapshots also contain
revision, activity and fallback trace. An
inquiry is visible from submission. For factual scry and automatic oracle,
speculation and apocrypha, enabled provisional fragments appear in one
turn-and-response-scoped line with `Status = Provisional`;
the final accepted result replaces that text, while rejection or interruption
replaces it with a safe error. `Status` is not a grounding guarantee. A view
must label provisional text and replace its displayed response when a new
snapshot arrives. Older snapshots already received by a consumer can retain
drafts; replacing a response does not retract anything a consumer displayed,
copied or logged. Session logging also records terminal fragments when enabled.
Explicit oracle and creative actions use the same provisional lifecycle.
`RelatedTopics`, when present, contains the offered titles, originating turn
and an opaque session-local menu ID. `SelectRelatedTopicAsync(id, number)` uses
the shell's current offer and starts a literal scry for a valid one-based choice.
It returns false for busy, stale or invalid choices. A stale ID leaves a newer
menu intact; an out-of-range number consumes the matching menu without starting
a turn. Any accepted action dismisses the previous menu. These typed-API
failure semantics differ from entering an invalid number in the CLI, which
prints an error and advances a command turn. `RecordSearch` contains the latest
scour's result status, ordered configured display columns, lock flags, and
omission indicators; it clears on the next accepted action. It contains no
record body or undisplayed metadata columns. When rows exist, the report contains
an opaque session-local `MenuId`. `SelectRecordAsync(id, number)` validates the
current offer in the shell, opens the chosen record without a key, and adds the
safe payload as a distinct `Record` response in session scrollback. A false
result means busy, stale or invalid selection; stale IDs do not dismiss a newer
offer, while an invalid number consumes its matching offer without a turn.
Other accepted actions dismiss the offer. Failed or unsafe opens show an error,
not the body. Search queries, displayed metadata, and opened record bodies remain
in in-memory snapshots for the session, including on later attachment; earlier
copies cannot be erased by the application. Search itself does not open records.
Explicit reads by ID and key-bearing reads are not yet exposed by this API.
Existing shell logging can record payload output; snapshots and packaged data
are not an access-control guarantee.
`Stages` records the search, selection, composition and validation stages
reported by the lookup, tagged by turn. It contains neither the diagnostic
details nor a guarantee that a provider's answer is grounded. Other lookup
adapters may report fewer stages.
Dispose the view to detach without cancelling the inquiry. A reader that falls
behind its 128-snapshot buffer is disconnected with an error; reattach for the
current snapshot. Display history stays in memory for this session's lifetime
and has no scrollback cap or save/load support. No Avalonia frontend is bundled.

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
Records above; it does not use these fixture commands.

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

Compilation creates a new package and refuses to overwrite an existing file.
It reports included knowledge files and metadata/link warnings. Knowledge without
IDs receives provisional path identities; duplicate knowledge IDs are reported
but not resolved. Records require an authored ID, and any collision involving a
record aborts compilation. Inspection prints
matching section metadata and scores, not a generated entry. Neither command
requires a model connection.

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

The inventory classifies Markdown files under the vault, including unreviewed
content. Missing `scryer_kind` or `scryer_kind: knowledge` means knowledge;
`scryer_kind: record` creates an in-memory record catalog entry retaining decoded
body and frontmatter. Eligible records are persisted in a separate plaintext
catalog for the record protocol. Knowledge indexing and the existing
knowledge-only graph exclude records and edges involving or sourced to them.
Unknown or non-scalar kinds, malformed or unterminated frontmatter, and
unsupported YAML constructs cause a warning and the file is skipped rather
than defaulting to knowledge. Scalar YAML aliases are supported; collection
aliases, cyclic aliases, merge keys and more than 128 aliases are skipped.
Record ID collisions still abort compilation. Invalid record descriptors and
unsupported protection metadata warn and make those records unavailable.
Knowledge documents retain full Markdown and frontmatter, split searchable
fragments at headings, and record IDs, titles, headings, aliases, links and paths.
Original files are not changed; other non-Markdown files and filesystem reparse points
are ignored. Packages may contain author-facing notes: review them before
distribution or use with a provider. To use a package interactively:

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
path and entry index for provenance. Authored duplicates remain distinct.

Newly compiled packages also contain a separate version-1 unified graph
extension with typed knowledge and record nodes. Its sidecar edges can connect
either kind, and `sources: [{article: <id>}]` can reference an unheaded record;
an optional heading must match exactly once. Eligible records are included
whether or not a session has read them. It retains knowledge-only wiki-derived
associations unless a valid unified sidecar edge already connects the same pair;
it does not derive wiki edges to records. This is
one kind of semantic relationship between either node kind, not an assertion
that a record's account is true.

Interactive oracle and `preview-oracle` use the mixed extension. Apocrypha,
related-topic menus and existing graph inspection and navigation commands retain
their knowledge-only graph. Existing v5 packages without the extension
remain usable; incomplete or invalid extensions fail when explicitly loaded.
Paths, IDs, predicates, source references and qualifiers in the extension may
be sensitive. It is not a secrecy or access-control boundary.

As an experiment, compilation also converts resolved wiki links into generic
`linked_to` relationships. At most one is added per unordered pair of different
documents, directed as the first resolved link; any valid sidecar relationship
between the pair, in either direction, suppresses it. Both endpoints must have
authored IDs unique case-insensitively across all documents, including provisional
path identities; otherwise the generic relationship is omitted. Unresolved links
or headings cannot contribute. Derived relationships have null sidecar and entry,
no time or sources, and indicate association rather than an authored claim.
The original directed links remain available separately, including duplicates and
self-links. Rebuild a package to obtain derived relationships; existing v5 packages
remain readable but do not acquire them automatically. Oracle, related-topic menus,
apocrypha and offline relationship navigation can consume the resulting graph, so
its behavior and disclosures may change. Oracle projects the `linked_to` predicate
and endpoints but not the local sidecar/null provenance fields to its provider;
the predicate alone is not proof of an authored relationship. The existing parser's limitations apply;
this is not an access filter or a guarantee of relevance.

Inspect these
tables with SQLite; `--inspect-links` and inquiry link counts still show only
authored wiki links. Search ranking and scry evidence selection do not use semantic
relationships; the related-topic menu and apocrypha filtering do.

SQLite FTS5 uses stemming, experimental field weights and weak-match heuristics.
Its scores are not probabilities. Search downweights repeated titles and aliases
and prefers matching section headings and text. Title/alias-only siblings are
filtered when a note has direct section matches; frontmatter-only matches are a
fallback when no title, alias, heading or body matches exist. Common question
words are ignored, as is `like` in multiword searches. These heuristics can miss
relevant sections or metadata. The glossary's relationships are not
automatically applied as search hints.

An experimental article-level frontmatter field adjusts search ranking:

```yaml
discoverability: 2
```

Values `1` through `5` apply provisional multipliers of approximately 0.67,
0.83, 1.00, 1.17 and 1.33 respectively to the positive full-text relevance
score for every matching section. Higher values favor a result; `3` is neutral.
Missing, malformed or out-of-range values use `3`; compilation warns for an
invalid field but retains the article. Quoted digits are also accepted. A
stronger lexical match can still outrank a higher value, and a matching section
can fall outside bounded results. This does not create matches or restrict
access. Normal candidate promotion and provider selection can further change
what is presented. Metadata-only search remains a global fallback.

The experiment reads retained Markdown metadata from matching documents at
search time, including in existing compatible packages; changes to vault files
require recompilation. This adds YAML parsing work per matched article and its
performance has not been measured. Frontmatter is already indexed and can
itself match fallback searches. The field and multipliers are ranking inputs,
not claims about truth or secrecy.

## Diagnostics and testing

See [provider setup](provider-setup.md#openrouter) for OpenRouter diagnostics.
Those diagnostics do not enable raw ChatGPT response logging.

```powershell
dotnet run --project tests/Scryer.Tests
```

The tests are offline; they do not prove live-model quality. See the
[feedback build guide](feedback-build.md) for the single-file packaging
prototype and its verification limits.
