---
purpose: "User-facing guide to Scryer's implemented CLI."
when_to_read: "When starting Scryer or using an interactive session."
when_to_update: "When CLI options, commands, output or user-facing limitations change."
---

# CLI guide

> **Provider coordination:** Interactive sessions and `--chatgpt-models` use an
> exclusive cooperative lease, as do standalone provider login/logout commands
> and the live ChatGPT decision experiment. A second
> provider-capable session reports busy rather than falling back. Unconfirmed
> credential operations, including some cancellations, can require independent
> recovery. Local development commands and `--version` remain available.

This guide describes the current prototype, not planned features. For provider
accounts, credentials and platform requirements, see
[provider setup](provider-setup.md). For operational and implementation details,
see the [manual](manual.md).

## Launch

With the .NET 10 SDK installed, run this from the repository root:

```powershell
dotnet run --project src/Scryer
```

Pass options after `--`, for example:

```powershell
dotnet run --project src/Scryer -- --session-log
```

Startup normally compiles the Markdown vault under `Contents`. It reports a
warning count if some files are skipped, and stops if compilation fails.
The temporary package is removed on normal exit but can remain after forced
termination.
Packaged feedback builds use their embedded package by default; see the
[feedback build guide](feedback-build.md). Startup shows the selected provider
or a configuration problem, but does not verify that a request will succeed.
`Awaiting query` and `>` indicate that the session is ready.
The full `--version` output may include a source revision; it does not establish
that the working tree was clean or identify the content in a bundled vault.
The banner omits build metadata; package schema versions are independent of the
application version. Aethernet is fictional interface framing, not a verified
network connection. Box-drawing and trace symbols may render poorly without
Unicode support.

| Option | Use |
| --- | --- |
| `--version` | Print the full application version and exit. Cannot be combined with other options. |
| `--vault <directory>` | Compile a different vault at startup. |
| `--knowledge <path>` | Use an existing SQLite package instead of compiling. Cannot be combined with `--vault`. |
| `--session-log` | Replace `scryer-session.log` in the working directory with session input and normal output. Review it before sharing; it can contain setting details. Standard-error diagnostics are excluded. |
| `--dev-research-trace` | Write sensitive development diagnostics to standard error, potentially including inquiries, source text and local paths. |
| `--dev-selection-timing` | Write selection timings to standard error. Timing can reveal activity patterns. |
| `--openrouter-login` | Run the experimental standalone browser authorization flow on Windows or macOS. See [provider setup](provider-setup.md#openrouter). |
| `--ollama-decision <local-model>` | Use a local Ollama model experimentally to interpret natural-language input. `:cloud` models are rejected; this does not change the answer provider. |
| `--chatgpt-model <model>` | Select ChatGPT composition with an account-visible model slug for this launch. |
| `--openrouter-model <model>` | Select an OpenRouter composition model for this launch. Models other than `openrouter/free` and IDs ending in `:free` require `--allow-paid`. |
| `--allow-paid` | Permit charges for the selected OpenRouter model; requires `--openrouter-model`. Check current pricing and spending limits first. |

For offline development options, including compilation diagnostics, see
[development tools](development-tools.md).

## Session commands

Type a command at `>`. Ordinary unrecognized input is treated as a scry inquiry
by default; the optional Ollama decision model can instead propose `help`,
`scry` or `speculate`. Invalid command options report an error and return to the
prompt.
`parse` is an internal trace step, not a public command. Retired explicit scry
options `--deep`, `--edge-walk`, `--select-starts` and `--one-call`, creative
options `--new-search` and `--past-searches`, and startup option `--records`
are rejected rather than silently reinterpreted. Quoted tokens and literal or
inferred inquiries remain data.

| Command | What to expect |
| --- | --- |
| `help` | Show the available commands. |
| `scry [--snippets] [--alias] <inquiry>` | Search and generate an answer. `--snippets` is an experimental alternative; aliases are already included by default. |
| `scry --help` | Show scry usage. |
| `scour <query>` | Search records and show up to ten numbered metadata results. |
| `read <id> [--decrypt <key>]` | Open a previously offered record. Current Markdown records are plaintext; supplying a key makes a plaintext record unavailable. |
| `speculate [question] [--start-label <label>]` | Generate a conjecture using recent session context. Without a question, a recent exchange is required. Quote a label containing spaces. |
| `apocrypha [question] [--start-label <label>]` | Generate a hypothetical anecdote after a qualifying recent scry. Without a question, a recent exchange is required. Quote a label containing spaces. |
| `oracle [query]` | Ask the selected provider for graph-based navigational suggestions. Without a query, it uses a recent query or a default. |
| `editorial_turn <question>` | Start one packet-workflow turn in a separate in-memory editorial history. Scryer asks before sending the question and bounded selected package excerpts to the selected provider. A provider/model change also requires a second confirmation before prior packet chat context is transferred. |
| `preview-oracle` | Display the current graph-only oracle projection without calling a provider. |
| `connect` | Open the provider settings menu: select offline or a provider, choose a model, or remove credentials with confirmation. |
| `exit` | End the session. |

Without a recent query, oracle asks `What is Orr?`. Provider, parser, lookup and
invalid-option failures return control to the prompt; oracle does not fall back
to another provider.

`help`, `scour`, `read`, `scry --help`, `preview-oracle` and `exit` do not call
a model. `editorial_turn` is the only CLI entry to the experimental packet
workflow; it makes several bounded provider calls after confirmation, may
incur provider usage, and does not retry or fall back. Its packet history is
separate from ordinary CLI commands and is lost when the process exits. The
workflow is offline-tested but live provider/schema compatibility is not
established. Failed stages may show an allowlisted HTTP status/error category and
a validated provider request ID for support correlation, never provider response
text. Provider setup actions may also contact a provider; see
[provider setup](provider-setup.md).

### Records and choices

`scour` supports words joined implicitly or with `AND`, prefix words, quoted
whole-word phrases, `-` exclusions, exact `type:` and `from:` filters, and
`*.log`. Quote filter values containing spaces. Results show record metadata,
not bodies; an omission indicator means there are more matches, with no
pagination. Record bodies participate in search even before opening. Matching
uses .NET invariant lowercase; results and their ordering are not relevance
guarantees.

Enter a result number as the next input to open it. Any other input dismisses
the selection; an out-of-range number reports an error and dismisses it.
Alternatively, use `read` with an ID offered earlier in the session. A record
is printed without an added newline, so the next prompt may immediately follow
it. Reads are remembered only for the current session.
Unsafe terminal controls and malformed Unicode cause a read to be rejected;
LF and paired CRLF are accepted without normalization. A key can be visible to
the terminal or external input capture. There is no interactive record authoring
or session reset command.

After some scry or oracle responses, a related-topic menu may appear. Enter a
number as the next input to scry that topic; another input dismisses the menu.
An out-of-range number reports an error.

### Responses and privacy

Bracketed headings and indented trace lines show activity; generated responses
appear separately. A scry with no candidates or no selection automatically invokes
oracle. Later in a session, speculation or apocrypha may also occur automatically.
These extra provider calls can incur charges when paid use is enabled. Failures
return control to the prompt.

Answers and creative outputs can be wrong or misleading; a hypothetical output
is not established fact. Selected source material and recent conversation can be
sent to the selected provider. Record searches and reads are local, but opened
records can be included in later provider requests. Graph information and record
metadata can also be sent to oracle. Record bodies are not added as graph
evidence, but a query or recent conversation sent to oracle may contain them.
Accumulated speculation evidence has no aggregate size cap and can exceed a
provider's context limit. Local packages are not access control.
Recent context covers the last ten nonempty player-entered commands, including
the current command; help and failed commands count, while blank input does not.
Automatic calls share their triggering command's slot. Recent reads expire with
that window independently of session-long opened-record state. Speculation
and apocrypha without a question reuse a recent exchange's query; a supplied
opening is sent to the provider and grammatical continuation is not guaranteed.
Apocrypha requires the latest executed scry in the window to be validated,
assessed sufficient and contain selected knowledge; a later nonqualifying scry
blocks it. These judgments and mode headings do not establish truth or grounding.
For implementation limits and recovery, see
[apocrypha](invariants.md#apo-01--explicit-apocrypha-uses-creative-session-context)
and [oracle](invariants.md#oracle-02--graph-only-interactive-oracle-and-preview).

ChatGPT answer streaming is on by default for each model: fragments can appear
before validation and cannot be withdrawn from the terminal if rejected or
interrupted. Session logs and external terminal capture can record those fragments.
Use `connect` to change this per-model setting if that disclosure is unacceptable.
Session logging is otherwise off by default; when enabled, it redacts `read`
command input but records displayed record contents and other normal output.
