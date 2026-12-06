---
purpose: "Manual for implemented commands, startup options, and current workflow transitions."
when_to_read: "When using, testing, or changing Scryer's command and workflow behavior."
when_to_update: "When an implemented command, option, state, transition, or operational limitation changes."
---

# Command and workflow manual

This document describes **implemented prototype behavior**, not the planned
product. For required behavior and test coverage see
[invariants](invariants.md); for future work see [backlog](backlog.md).

## Launch

Requires the .NET 10 SDK. From the repository root:

```powershell
dotnet run --project src/Scryer
```

By default, startup compiles every `.md` file under `Contents` into a
temporary SQLite package. Warnings do not block compilation; the temporary
package is removed on normal exit, but may remain after forced termination.
Non-Markdown files and filesystem reparse points are ignored.

Options:

| Option | Current behavior |
| --- | --- |
| `--vault <directory>` | Compile a different vault at startup. |
| `--knowledge <path>` | Use an existing SQLite package instead of compiling. Cannot be combined with `--vault`. |
| `--session-log` | Replace `scryer-session.log` in the working directory and record inputs and normal output. The log may contain setting details; diagnostics on standard error are not included. |
| `--ollama-decision <local-model>` | Experimentally use a local Ollama decision model for natural-language intent parsing. Rejects `:cloud` model names; does not change the composer. |
| `--chatgpt-model <model>` | Opt into ChatGPT plan composition using an account-visible model slug; intent parsing remains independently selected. |
| `--openrouter-model <model>` | Select an explicit OpenRouter composition model. Models other than `openrouter/free` and IDs ending in `:free` require `--allow-paid`. |
| `--allow-paid` | Explicitly permit the selected OpenRouter model to incur charges; requires `--openrouter-model`. Verify current pricing and spending limits first. |

Set `OPENROUTER_API_KEY` to use the default model-assisted parser and
OpenRouter scry composition. `openrouter/free` is the default; there is no
automatic paid fallback. Selected vault excerpts or full article bodies are sent to the selected
composition provider. Full-vault compilation is not an access-control mechanism.

The two composition-provider options cannot be combined. Explicit OpenRouter
models other than `openrouter/free` disable provider fallback; the free-router
default is unchanged.
The API key is read from `OPENROUTER_API_KEY`; no key is saved by Scryer.

## Experimental ChatGPT sign-in

On Windows, from the repository root, first-time sign-in can be attempted with:

```powershell
dotnet run --project src/Scryer -- --chatgpt-login
```

This opens the system browser and asks for ChatGPT plan-use consent. Scryer
checks the returned identity and plan scope, then saves credentials encrypted
with Windows DPAPI for the current Windows user under `%LOCALAPPDATA%\Scryer`.
A stable host ID is stored there separately. Running the command again
reauthorizes the saved registration and replaces credentials only after the
same account identity is verified. Non-Windows storage and multiple account
selection are not implemented. A successful
login can be used for experimental ChatGPT composition; one user-reported live
first login and manual shallow/deep composition sessions succeeded; live
refresh remains unverified.

List visible account models and then opt into one:

```powershell
dotnet run --project src/Scryer -- --chatgpt-models
dotnet run --project src/Scryer -- --ollama-decision tev1:0.8b --chatgpt-model <model-slug>
```

To sign out and revoke the renewable session:

```powershell
dotnet run --project src/Scryer -- --chatgpt-logout
```

The command retains the account registration and host ID for a later sign-in.
If revocation cannot be confirmed, it retains credentials and reports failure;
you may retry or disconnect the app in ChatGPT settings. Sign-out and
reauthorization have mocked tests but have not been tested live.

Model listing and composition may refresh the stored login, including rotating
the refresh token. A successful remote rotation followed by a failed local
save can require reauthorization. ChatGPT
composition sends the inquiry and selected evidence to OpenAI and uses your
plan; there is no automatic provider fallback. The default composer remains
OpenRouter. Without `--ollama-decision`, natural-language parsing still uses
OpenRouter. Explicit commands bypass that parser. Structured output and live
composition compatibility beyond the initial sessions remain unverified.
Composition, model-catalog and token HTTP failures may show a status,
recognized error code and bounded request ID for troubleshooting. Composition
may also show an allowlisted parameter name. Arbitrary provider messages are
not printed; unknown codes and request IDs outside the accepted format are
omitted.

## Interactive commands

| Command | Implemented behavior |
| --- | --- |
| `help` | Print available commands. No model call. |
| `scry <inquiry>` | Search the package and automatically select shallow or deep treatment using the rule below. |
| `scry --deep <inquiry>` | Force deep treatment, regardless of the automatic profile. |
| `scry --help` | Print scry usage. No model call. |
| `speculate [question] [--past-searches] [--new-search] [--start-label <label>]` | Generate conjecture from up to eight recent exchanges, optionally including prior scry evidence, new search evidence, and a custom opening. |
| `exit` | End the session. No model call. |

An unrecognized input is sent to the OpenRouter chat parser by default, which may propose
`help`, `scry` or `speculate`; the shell validates the proposal. `parse` is a
traced internal step, not an explicit public command. An inferred scry normally
uses one model request for parsing and another for composition. Unsupported
options, parser failures and lookup errors return control to the shell.

Speculation uses the selected composition provider and sends it up to eight
recent inquiries and generated responses, including earlier hypotheses, whether
or not session logging is enabled. With no question a previous exchange is
required. Neither flag is enabled by default:

- `--past-searches` includes the projected sections or full article bodies actually sent to the scry
  composer for scrys among those eight exchanges (up to three items per scry), not
  all search results. Repeated excerpts are deduplicated.
- `--new-search` requires a question and includes up to three fresh excerpts.
  A no-match still permits conjecture from the session. Both flags may be used
  together, e.g. `speculate "why?" --past-searches --new-search`.
- `--start-label "It's possible that"` replaces the default `Uncorroborated
  speculation:` heading with that opening followed by the generated continuation
  on the same line. Quote labels containing spaces. The opening is sent to the
  provider; grammatical continuation is not guaranteed.

Excerpts and recent exchanges are sent to the selected provider. Inferred
speculation preserves the original input as its question, but does not enable
either flag. Subsequent factual scrys do not receive speculation history.
History and prior evidence are in memory only; a returned no-match or
validation-failure message also counts as a scry exchange. A failed speculation
is not recorded. There is no automatic speculation or randomly selected opening.
Labels and prompts do not guarantee grounding or clearly hypothetical claims.

To experiment with an installed Ollama decision model:

```powershell
dotnet run --project src/Scryer -- --ollama-decision tev1:0.8b
```

Ollama must be running with a decision-capable version and the model already
installed. The parser makes local requests to `127.0.0.1:11434`; there is no
automatic remote fallback. It selects an intent but does not extract arbitrary
arguments: for a scry or speculation it passes the original input as the inquiry. Explicit
commands still bypass parsing. This is experimental and may misclassify inputs.
Scry composition uses OpenRouter and needs `OPENROUTER_API_KEY` unless
`--chatgpt-model` is explicitly selected.

## Current scry workflow

```mermaid
flowchart TD
    READY[Ready] --> SEARCH[Search]
    SEARCH --> ASSESS[Assess]
    ASSESS -->|no candidates| DONE[Done: no match]
    ASSESS -->|candidates| COMPOSE[Compose]
    COMPOSE -->|response| VALIDATE[Validate]
    COMPOSE -->|provider failure| READY
    SEARCH -->|package or search failure| READY
    VALIDATE -->|accepted or rejected| DONE
    DONE --> READY
```

Assessment selects up to three ranked sections. If two or more come from the
same article, it selects deep treatment and sends that article body without
frontmatter, plus any selected section from another article. Otherwise, if all
selected sections have `high` salience it selects deep; other combinations use
shallow. `--deep` overrides the profile but not evidence selection. No matches
skip composition. Older v1–v3 packages lack indexed salience and therefore
cannot trigger the all-high rule; rebuild to use salience.

A full body over 24,000 UTF-16 characters, or one with unterminated
frontmatter, causes an error before composition rather than truncation. Full
article bodies may include author-facing material, and are sent to the selected
provider; there is no publication or access filter. Retrieval-only metadata is
not passed to the composer. Assessment does not resolve subject/aspect
independently or use a confidence threshold. Validation checks
length and complete verbatim selected-section reproduction; the composer checks
evidence IDs. These checks do not guarantee grounding, semantic scope or
confidentiality. A returned no-match or validation-failure message still
updates the active inquiry; a thrown lookup error does not.

## Offline development commands

```powershell
dotnet run --project src/Scryer -- --compile-vault Contents scryer-vault.sqlite
dotnet run --project src/Scryer -- --inspect-sqlite scryer-vault.sqlite "lighthouse"
dotnet run --project src/Scryer -- --inspect-links scryer-vault.sqlite
dotnet run --project src/Scryer -- --inspect-inquiry scryer-vault.sqlite "luxon"
```

Compilation creates a new package and refuses to overwrite an existing file.
It reports included files and metadata/link warnings. Missing IDs receive provisional
path identities; duplicate IDs are reported but not resolved. Inspection prints
matching section metadata and scores, not a generated entry. Neither command
requires a model connection.

`--inspect-inquiry` reports the best matching section per article from the
existing search's up to 50 section hits, with its score, authored scalar
`salience`, and incoming/outgoing counts of distinct other linked documents.
Repeated and self-links do not increase those counts. Missing and non-scalar
salience are reported separately; unfamiliar scalar values are retained rather
than ranked. The report requires a freshly compiled v4 package, uses no model,
and may expose setting paths, headings and metadata. Search scores are ranking
signals, not probabilities; unresolved links are absent from counts. It does
does not itself execute a scry. The report also shows the automatic depth decision
and the exact top three search sections used to calculate it. Two or more
sections from one article propose deep and that article's full body without
frontmatter, plus any section from another article. Otherwise, one or more
sections all marked high propose deep; other salience combinations propose
shallow. No matches propose no composition. The report lists the proposed
evidence but does not send it. The explicit `--deep` override and oversized-article
failure are not included in this report's prediction. A full body may
include author-facing material and there is no access filter.

The experimental graph resolves wiki links by vault path, unique filename or
alias, including unique heading targets. Unresolved or ambiguous links are
reported rather than added as edges. `--inspect-links` lists directed edges and
reports weakly connected components, including isolated documents. It exposes
setting paths and link labels and is a development tool, not a public
interface. Links are extracted by regex, including possible code or embeds;
Obsidian block links and complex heading paths are not resolved. Existing v1/v2
packages remain searchable but must be rebuilt for graph inspection. Scrys do
not use the graph, and no publication or access filtering is implemented.

SQLite FTS5 uses stemming, experimental field weights and weak-match heuristics.
Its scores are not probabilities. Title/alias-only siblings are filtered when a
note has direct matches; metadata-only matches are a fallback. The glossary's
relationships are not automatically applied as search hints.

## Diagnostics and testing

Set `SCRYER_DIAGNOSTICS=1` to print OpenRouter composition provider responses
to standard error. This does not enable raw ChatGPT response diagnostics. It
may expose setting content; review it before sharing. Disable it when not
troubleshooting.

```powershell
dotnet run --project tests/Scryer.Tests
```

The tests are offline; they do not prove live-model quality. A single-file
publish target has not yet been verified.
