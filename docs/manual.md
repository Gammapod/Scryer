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

Set `OPENROUTER_API_KEY` to use model-assisted parsing and scry composition.
`openrouter/free` is the active default; there is no paid fallback. Matching
vault excerpts are sent to OpenRouter and its upstream providers. Full-vault
compilation is not an access-control mechanism.

## Interactive commands

| Command | Implemented behavior |
| --- | --- |
| `help` | Print available commands. No model call. |
| `scry <inquiry>` | Search the package and, if candidates exist, request a shallow generated entry. |
| `scry --deep <inquiry>` | Request deep treatment; search-result count does not choose the profile. |
| `scry --help` | Print scry usage. No model call. |
| `speculate` | Print a labeled **placeholder** about the active inquiry; requires a previous lookup that returned. No model call. |
| `exit` | End the session. No model call. |

An unrecognized input is sent to the OpenRouter chat parser by default, which may propose
`help`, `scry` or `speculate`; the shell validates the proposal. `parse` is a
traced internal step, not an explicit public command. An inferred scry normally
uses one model request for parsing and another for composition. Unsupported
options, parser failures and lookup errors return control to the shell.

To experiment with an installed Ollama decision model:

```powershell
dotnet run --project src/Scryer -- --ollama-decision tev1:0.8b
```

Ollama must be running with a decision-capable version and the model already
installed. The parser makes local requests to `127.0.0.1:11434`; there is no
automatic remote fallback. It selects an intent but does not extract arbitrary
arguments: for a scry it passes the original input as the inquiry. Explicit
commands still bypass parsing. This is experimental and may misclassify inputs.
Scry composition remains an OpenRouter call and needs `OPENROUTER_API_KEY`.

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

Assessment reports candidate and link counts and top score, then selects up to
three ranked sections and projects their title, heading and text into the
composition context. Retrieval-only metadata is not passed to the composer.
It does not resolve subject/aspect independently, use a
confidence threshold or select depth based on match count. Validation checks
length and complete verbatim section reproduction; the composer checks
evidence IDs. These checks do not guarantee grounding, semantic scope or
confidentiality. A returned no-match or validation-failure message still
updates the active inquiry; a thrown lookup error does not.

## Offline development commands

```powershell
dotnet run --project src/Scryer -- --compile-vault Contents scryer-vault.sqlite
dotnet run --project src/Scryer -- --inspect-sqlite scryer-vault.sqlite "lighthouse"
```

Compilation creates a new package and refuses to overwrite an existing file.
It reports included files and metadata warnings. Missing IDs receive provisional
path identities; duplicate IDs are reported but not resolved. Inspection prints
matching section metadata and scores, not a generated entry. Neither command
requires a model connection.

SQLite FTS5 uses stemming, experimental field weights and weak-match heuristics.
Its scores are not probabilities. Title/alias-only siblings are filtered when a
note has direct matches; metadata-only matches are a fallback. The glossary's
relationships are not automatically applied as search hints.

## Diagnostics and testing

Set `SCRYER_DIAGNOSTICS=1` to print composition provider responses to standard
error. This may expose setting content; review it before sharing. Disable it
when not troubleshooting.

```powershell
dotnet run --project tests/Scryer.Tests
```

The tests are offline; they do not prove live-model quality. A single-file
publish target has not yet been verified.
