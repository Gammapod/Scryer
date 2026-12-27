# Feedback build prototype

> Historical reference: the graph statement below is outdated. Eligible records
> can enter the mixed graph. The smoke script can invoke a provider; see current
> [operations](../operations.md#testing-and-distribution) before running it.

The build script classifies Markdown files in the supplied vault and embeds the
newly compiled package and prompts in a self-contained executable. Eligible
Markdown records are kept in a separate plaintext catalog and available through
`scour` and `read`; they are excluded from knowledge indexing and the graph.
The package contains complete knowledge notes, including frontmatter and
author-facing content. Anyone receiving the executable can extract it; it is
not encrypted. Previously built executables and existing packages are not
reclassified and must be rebuilt and reviewed separately. Embedded record
loading has not yet been verified in a published executable.

Self-contained builds also include a .NET runtime. For
[CVE-2026-128145](https://github.com/advisories/GHSA-jhxf-6qff-p2jg),
use a build environment with a patched .NET 10 runtime pack (10.0.16 or later),
verify the runtime bundled in the published build, and rebuild and redistribute
existing executables. Updating a machine-wide runtime alone does not patch an
already published executable.

Requires the SDK version in `global.json` and PowerShell (PowerShell 7 on macOS).
From the repository root:

```powershell
./scripts/build-feedback.ps1 -Runtime win-x64
./scripts/smoke-feedback.ps1 -Executable artifacts/win-x64/Scryer.exe
```

Use `osx-x64` for Intel Mac or `osx-arm64` for Apple Silicon. The Mac executable
is named `Scryer`; run the smoke test on a machine matching its target. Builds
default to the local `Contents` directory; `-Vault <path>` chooses another
vault and `-Output <new-directory>` chooses the output location. The script
refuses to overwrite an existing output directory. The compiler prints included
paths and warnings; review those logs before sharing.

At runtime the package is extracted to a temporary file and removed on normal
exit. Temporary files may remain after forced termination. `--vault` or
`--knowledge` overrides the bundled package. Native .NET components can also
be extracted to disk. This is a packaging prototype, not an encrypted archive.

The GitHub Actions workflow deliberately uses `tests/fixtures/example`, **not
the private local vault**, and its artifacts contain only that example corpus.
The private contents are ignored by Git and are not available to hosted
runners. The workflow builds and smoke-tests each target on its matching OS
architecture; it does not make live provider calls. CI artifacts are
downloadable archives, not signed or notarized releases.

Before distributing a real feedback build, arrange an authorized build path for
the full vault, review bundled dependency/license notices, test on clean
machines, and resolve macOS signing/notarization. Experimental OpenRouter
sign-in uses the macOS Keychain but still needs live Mac testing; ChatGPT
sign-in currently supports Windows only.
