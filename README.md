# Scryer prototype

An exploratory console shell. By default, undefined input is interpreted using
OpenRouter's free model router; Ollama decision parsing is opt-in. Scryer
compiles the Markdown vault into a temporary SQLite package at startup. A
separate model call composes entries using OpenRouter by default or an
explicitly selected ChatGPT plan; experimental speculation can use recent
session exchanges and an optional directed question.

Requires the .NET 10 SDK.

See the [command and workflow manual](docs/manual.md) for current behavior,
the [invariants and test trace](docs/invariants.md) for verified boundaries,
and the [backlog](docs/backlog.md) for priorities and planned work.
See [contents and search](docs/contents.md) for the article format.

Set `OPENROUTER_API_KEY` in your environment before starting the app. In
PowerShell: `$env:OPENROUTER_API_KEY = "your-key"` (do not commit the key).
Help and other deterministic commands remain available without a key.
OpenRouter composition requires the key; ChatGPT composition uses a separate
opt-in login. Free models may be unavailable, rate-limited, or vary in quality;
there is no automatic paid fallback. Selected source excerpts or article bodies are sent to the
composition provider. General evidence-eligibility rules are not implemented.

```text
dotnet run --project src/Scryer
dotnet run --project tests/Scryer.Tests
```

Run from the workspace root to compile `Contents`. Compilation repeats at
startup so edits are picked up on the next launch; the temporary package is
removed on normal exit. To use a different vault, pass `--vault <directory>`.
Compilation failures stop startup rather than falling back to a different
corpus. Temporary files can remain if the process is forcibly terminated.

To record a session, start with:

```text
dotnet run --project src/Scryer -- --session-log
```

This **replaces** `scryer-session.log` in the current directory on each logged
launch. It records input and normal output, including setting details; it does
not include standard-error diagnostics. Review before sharing. Logging is off
unless explicitly enabled.

Try `help`, `scry --help`, `what is a lighthouse`, `search "lighthouse"`,
`speculate`, `hellp`, and `exit`. Commands and nested operations are displayed
as they run, along with the actual parser model when reported by OpenRouter.

### Full-vault development inventory

To include every `.md` file under a vault directory (including unreviewed
content) in a new local package:

```text
dotnet run --project src/Scryer -- --compile-vault Contents scryer-vault.sqlite
dotnet run --project src/Scryer -- --inspect-sqlite scryer-vault.sqlite "lighthouse"
```

The command lists included files and reports metadata warnings. Markdown and
frontmatter are retained in full; searchable fragments are split at Markdown
headings. Missing or invalid IDs receive provisional path identities; duplicate
IDs are reported, not resolved. Original files are never changed. Symbolic
links and other filesystem reparse points are not followed. Non-Markdown
files are ignored.

Compilation is offline, not a publication policy. The package contains complete
notes, potentially including author-facing content; review material before
distributing it or using it with a provider. To use it interactively:

```text
dotnet run --project src/Scryer -- --knowledge scryer-vault.sqlite
```

Matching sections or a full article body may be sent to the selected composition provider. Without
`--knowledge`, Scryer compiles the vault at startup instead. Embedding the
database inside a single executable is not implemented.

### SQLite search

The compiler refuses to overwrite an existing file. The SQLite index uses
English stemming and experimental field weights; its ranks are not
probabilities. The former in-memory search's curated glossary hints are not
currently applied.

SQLite search downweights repeated titles and aliases and prefers matching
section headings and text. Within a note, title- or alias-only sections are
filtered when that note has direct section matches. Frontmatter-only matches
are used as a fallback if no title, alias, heading or body matches exist.
Common question words are ignored; `like` is ignored in multiword searches.
These are experimental heuristics and can miss relevant sections or metadata.

The package records IDs, titles, headings, aliases, links and source paths
without requiring new frontmatter. Missing IDs receive provisional path
identities. Potential metadata such as disambiguation, contextual aliases and
publication eligibility should be informed by search tests and author review.

The default vault path requires starting from the workspace root. Scry
responses are experimental: model output may be inaccurate or include
unnecessary details. Evidence selection, length checks, and the whole-section
reproduction check do not guarantee grounding, spoiler prevention, or secrecy.

The scry state flow is in `src/Scryer/ScryWorkflow.cs`; model instructions are
in `src/Scryer/prompts/contract.md`, `scry-shallow.md`, and `scry-deep.md`.
Rebuild after changing source prompt files so they are copied to the output.

For OpenRouter composition troubleshooting, set `$env:SCRYER_DIAGNOSTICS = "1"` before
launching. The app prints the HTTP status, up to 32 KiB of the raw provider
response, and the failure type to standard error. Diagnostics may expose
setting details or other sensitive response data; review before sharing and do
not enable them for ordinary users. The application does not intentionally log
the API key or request body. Disable with `Remove-Item Env:SCRYER_DIAGNOSTICS`.

To publish a self-contained executable for Windows x64, for example:

```text
dotnet publish src/Scryer -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```
