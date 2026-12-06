# Scryer prototype

An exploratory console shell for searching a Markdown vault and composing
experimental responses. Scryer compiles the vault into a temporary SQLite
package at startup.

See the [provider setup guide](docs/provider-setup.md) for OpenRouter, ChatGPT
and Ollama configuration, and the [command and workflow manual](docs/manual.md)
for commands, options and current behavior. See also
[contents and search](docs/contents.md), the [invariants and test trace](docs/invariants.md),
the [backlog](docs/backlog.md), and the [feedback build guide](docs/feedback-build.md).

## Quick start

1. Install the .NET 10 SDK and configure a composition provider using the
   [provider setup guide](docs/provider-setup.md). The default is OpenRouter.
2. From the repository root, launch Scryer:

   ```powershell
   dotnet run --project src/Scryer
   ```

3. At the prompt, enter `scry what is a lighthouse`. Enter `exit` to quit.

The default vault is `Contents`; the [manual](docs/manual.md) describes how to
choose another vault and use other commands. Selected excerpts or full article
bodies are sent to the composition provider. Responses are experimental and may
be inaccurate; validation does not guarantee grounding or confidentiality.
