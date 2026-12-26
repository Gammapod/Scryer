# Scryer prototype

> **Provider coordination:** Interactive CLI and normal desktop sessions
> use an exclusive cooperative session lease. Standalone provider
> commands use an operation lease; explicit desktop `--offline` remains available.
> See the
> [CLI guide](docs/cli.md) and [desktop host guide](docs/desktop-host.md).

An exploratory console shell for searching a Markdown vault and composing
experimental responses. Scryer compiles the vault into a temporary SQLite
package at startup.

## Documentation

- [CLI guide](docs/cli.md): launch and interactive commands.
- [Vault and compilation manual](docs/vault-compile.md): authoring formats and compilation.
- [Inquiry state machine](docs/state-machine.md): implemented workflow stages.
- [Inquiry display integration](docs/inquiry-display.md): experimental frontend session API.
- [Development tools](docs/development-tools.md): offline diagnostics and experiments.
- [Manual](docs/manual.md): remaining detailed operational behavior.
- [Provider setup](docs/provider-setup.md): configuration, sign-in and provider limitations.
- [Contents and search](docs/contents.md): vault compilation and search overview.
- [Feedback builds](docs/feedback-build.md): packaging, smoke tests and distribution limitations.
- [Invariants and test trace](docs/invariants.md): behavior boundaries and their offline test coverage.
- [Backlog](docs/backlog.md): current priorities, dependencies and deferred ideas.
- [Draft specifications](docs/design_spec/01-product-architecture.md): original product intent and proposals, not a description of current behavior. The manual and backlog record subsequent changes in direction.

## Quick start

1. Install the .NET 10 SDK and configure a composition provider using the
   [provider setup guide](docs/provider-setup.md). The default is OpenRouter.
2. From the repository root, launch Scryer:

   ```powershell
   dotnet run --project src/Scryer
   ```

3. At the prompt, enter `scry what is a lighthouse`. Enter `exit` to quit.

The default vault is `Contents`; the [CLI guide](docs/cli.md) describes how to
choose another vault and use other commands. Selected excerpts or full article
bodies are sent to the composition provider. Responses are experimental and may
be inaccurate; validation does not guarantee grounding or confidentiality.

## Build a feedback executable

With the .NET SDK version in `global.json` and PowerShell installed, run from
the repository root:

```powershell
./scripts/build-feedback.ps1 -Runtime win-x64    # Windows x64
./scripts/build-feedback.ps1 -Runtime osx-x64    # Intel Mac
./scripts/build-feedback.ps1 -Runtime osx-arm64  # Apple Silicon Mac
```

Each build embeds the complete local `Contents` vault and writes to
`artifacts/<runtime>`. It refuses to overwrite an existing output directory;
use `-Output <new-directory>` for another build. The embedded vault is not
encrypted. See the [feedback build guide](docs/feedback-build.md) for using a
different vault, smoke testing, and current distribution limitations.
