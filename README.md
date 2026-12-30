# Scryer prototype

Scryer is an experimental, diegetic encyclopedia for exploring a Markdown
vault. It includes a CLI and an Avalonia desktop frontend. Generated answers
may be inaccurate; validation does not guarantee grounding or confidentiality.

## Getting started

Install the .NET SDK specified by `global.json`. From the repository root:

```powershell
dotnet build src/Scryer
dotnet run --project tests/Scryer.Tests
dotnet run --project src/Scryer
```

The first two commands build and run offline checks; package restore may use
configured network sources. The CLI normally compiles the local `Contents`
vault at startup. Provider setup is separate: model-assisted turns can send
questions, selected excerpts and session context to the chosen provider and
may incur costs. Do not use a vault or provider without appropriate
authorization. For an explicitly offline desktop development launch:

```powershell
dotnet run --project src/Scryer.Desktop -- --offline --dev-compile
```

See [operations](docs/operations.md) for launch, provider setup, consent,
recovery, logging and distribution. Offline mode is not an OS network sandbox.

## Documentation

- [Editorial workflow](docs/editorial-workflow.md): current packet stages,
  protocol, evidence and frontend/provider boundaries.
- [Avalonia frontend](docs/frontend.md): the current experience, UX boundaries
  and verification gaps.
- [Compilation and metadata](docs/compilation.md): package, search, metadata
  and local inspection. Authors should also consult the local
  [authorship guide](Contents/Authorship%20Guide.md), if available.
- [Operations](docs/operations.md): CLI and desktop use, safety and testing.
- [Cross-platform compatibility](docs/cross-platform.md): platform feasibility,
  evidence and outstanding verification.
- [Invariants and test trace](docs/invariants.md): maintained behavioral
  boundaries and the scope of named checks. Read before changing behavior.
- [Backlog](docs/backlog.md): current priorities and planned work. Read before
  choosing or planning changes.
- [Archive](docs/archive/): historical manuals, experiments and drafts;
  these may be stale and are being mined, not maintained as current guidance.

Maintained reference frontmatter identifies its primary configured agent
audience; it does not restrict who may read or contribute to a document.

Routine development should use synthetic fixtures. Tests with mocks do not
establish live provider compatibility, answer quality, grounding or secrecy.
The setting under `Contents/Orr` is author-owned; do not edit it as part of
application maintenance.
