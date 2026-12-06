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
Non-Markdown files and filesystem reparse points are ignored.
Packaged feedback builds instead use their embedded package by default; see
the [feedback build guide](feedback-build.md).

Options:

| Option | Current behavior |
| --- | --- |
| `--vault <directory>` | Compile a different vault at startup. |
| `--knowledge <path>` | Use an existing SQLite package instead of compiling. Cannot be combined with `--vault`. |
| `--session-log` | Replace `scryer-session.log` in the working directory and record inputs and normal output. The log may contain setting details; diagnostics on standard error are not included. |
| `--openrouter-login` | Start the experimental Windows or macOS browser authorization flow as a standalone command. See [provider setup](provider-setup.md#openrouter). |
| `--ollama-decision <local-model>` | Experimentally use a local Ollama decision model for natural-language intent parsing. Rejects `:cloud` model names; does not change the composer. |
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
| `scry <inquiry>` | Search the package and automatically select shallow or deep treatment using the rule below. |
| `scry --deep <inquiry>` | Force deep treatment, regardless of the automatic profile. |
| `scry --help` | Print scry usage. No model call. |
| `speculate [question] [--past-searches] [--new-search] [--start-label <label>]` | Generate conjecture from up to eight recent exchanges, optionally including prior scry evidence, new search evidence, and a custom opening. |
| `connect <openrouter\|chatgpt>` | Select a provider, reusing saved credentials or starting sign-in. OpenRouter supports Windows and experimental macOS; ChatGPT is Windows-only and prompts for a model when needed. |
| `disconnect <openrouter\|chatgpt> [--forget]` | Stop using the selected provider; retain credentials unless `--forget` is specified. Platform availability matches `connect`. |
| `exit` | End the session. No model call. |

By default, unrecognized input is treated as a literal scry inquiry without a
parser model call. Recognized commands with invalid options report an error
instead. With the optional Ollama decision parser, unrecognized input is parsed
to propose `help`, `scry` or `speculate`; the shell validates the proposal.
`parse` is a traced internal step, not an explicit public command. Unsupported
options, parser failures and lookup errors return control to the shell.

The selected provider and disconnected state persist across launches. Connecting
another provider does not change the selection until setup succeeds. An explicit
provider model startup option overrides the saved selection for that launch.
See [provider setup](provider-setup.md) for credential removal and revocation.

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

The inventory includes every Markdown file under the vault, including unreviewed
content. It retains full Markdown and frontmatter, splits searchable fragments at
headings, and records IDs, titles, headings, aliases, links and source paths.
Original files are not changed; non-Markdown files and filesystem reparse points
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
