---
purpose: "Maintained operational guidance for the Scryer prototype."
primary_audience: [scryer-dev]
when_to_read: "Before launching, configuring, testing, or distributing Scryer."
when_to_update: "When operational behavior, provider handling, or distribution limits change."
---

# Operations

Scryer is a prototype, not a production release. This guide describes current
behavior; [backlog](backlog.md) items are not implemented features merely because
they are planned there.

## Launch and commands

From the repository root, with the .NET SDK specified in `global.json`:

```powershell
dotnet run --project src/Scryer
dotnet run --project src/Scryer -- --session-log
```

The CLI normally compiles `Contents` at startup, reports skipped-file warnings,
and stops on compilation failure. `--vault <directory>` selects another source;
`--knowledge <path>` uses an existing package instead and cannot be combined
with `--vault`. Bundled feedback builds use their embedded package by default.
`--version` exits independently; its revision does not prove a clean working tree
or identify bundled content. Aethernet is fictional interface framing.

At the prompt, ordinary input or `editorial_scry <question>` runs the editorial
workflow; `editorial_turn` remains an alias. `help`, `connect`, `disconnect`,
`scour`, `read` and `exit` are also available. The editorial command runs the
experimental packet workflow with bounded excerpts and a separate in-memory
history. It asks once per provider/model per session before sending editorial
content and separately before transferring prior packet context to a different
provider/model; it may make multiple calls, does not
retry or fall back, and loses history on exit. Broad live provider/schema
compatibility is not established. After a turn it shows read-only resolved
citation labels and Oracle topic labels when available; they are not selectable
yet. See the [editorial workflow](editorial-workflow.md)
and [invariants](invariants.md).

Legacy CLI `scry`, `speculate`, `apocrypha`, `oracle`, and `preview-oracle`
return local retirement guidance; they do not run a turn. `scour` and `read`
remain local record commands. Legacy paths remain in use by other hosts.

The experimental desktop host can be launched from the workspace root with:

```powershell
dotnet run --project src/Scryer.Desktop -- --dev-compile
dotnet run --project src/Scryer.Desktop -- --offline --dev-compile
```

`--dev-compile` resolves `Contents` under the working directory; `--vault
<source-path>` selects an explicit source. Without a source option, desktop
requires an embedded precompiled package and never falls back to compilation.
`--offline` uses no saved provider selection or provider connection; without
`--dev-compile` it still requires the embedded package. Retired `--settings`
forms are rejected. Normal Windows startup enables settings for both providers;
the experimental macOS host enables OpenRouter only and has not been tested on
a Mac. Both restore only an exact saved selection, never a substitute. On macOS
the Windows-only legacy ChatGPT import is skipped; a saved ChatGPT desktop
selection fails rather than falling back. Source/extraction and the resulting
package/session require separate approvals; saved selection is not consent.
Verify the displayed absolute source path before approving: a different working
directory can contain a different `Contents`, and files may change concurrently.
Offline or unsupported sessions do not expose editorial execution. Closing
waits for accepted work to drain; the current view offers no editorial cancellation
control, so a blocked operation can delay close indefinitely. See the
[frontend contract and behavior](frontend.md).

## Providers and recovery

CLI `connect` opens settings; offline retains credentials. By default OpenRouter
is the composer, with `openrouter/free`; availability and quality are not
guaranteed. On Windows and experimental macOS, guided OpenRouter authorization
uses a browser; alternatively set `OPENROUTER_API_KEY` before launch. The
environment key takes precedence and is not removed by disconnecting. Removing
a saved key does not revoke it remotely. Guided Linux sign-in is not implemented.
`--openrouter-model <model>` selects a model for that launch; IDs other than
`openrouter/free` or those ending in `:free` require `--allow-paid`. This naming
rule does not verify price: check pricing and spending limits. A model entered
through CLI `connect` is a session-only override and does not select a provider.

Experimental ChatGPT plan sign-in and encrypted credential storage require
Windows. `--chatgpt-login`, `--chatgpt-models`, `--chatgpt-model <model>` and
`--chatgpt-logout` support standalone sign-in, listing, launch selection and
sign-out respectively. Sign-in requires plan-use consent; failed or unconfirmed
revocation retains credentials. Retry or independently disconnect the app in
ChatGPT settings. Credential refresh can rotate a token; an unconfirmed operation
or failure saving a rotated token can require independent recovery or
reauthorization. Do not delete recovery markers as a substitute for recovery.
No provider automatically replaces a failed selected provider.

Provider-capable CLI sessions, model listing and credential operations use a
cooperative exclusive lease; a second cooperating operation reports busy.
Desktop normal startup holds its session lease until drain. Older binaries and
direct callers may not cooperate. Avoid concurrent settings changes and restart
to reload: CLI selection and model settings are not merged across processes.
Desktop has a separate selection file; an optional one-time Windows import of a
legacy CLI ChatGPT selection does not approve online use. Corrupt or unavailable
desktop settings fail closed; use explicit `--offline` for local-only startup.
Desktop connection, model activation, discovery and credential removal have
separate approvals; discovery may be incomplete and does not establish price or
availability.

The CLI's per-model `openrouter-model-settings.json` and
`chatgpt-model-settings.json` are stored under the platform's local Scryer
application-data directory, separately from credentials. A low-reasoning
setting is a request, not proof that a model supports or honors it. Unreadable
OpenRouter model settings block requests and settings changes; unavailable
ChatGPT model settings disable its legacy provisional display, use default
reasoning and refuse changes. Investigate and repair the relevant settings file
independently; this is not permission to remove a credential recovery marker.

`--ollama-decision` is rejected; CLI routing does not use an intent parser.
See historical provider details below for
platform, per-model reasoning, and streaming settings.

## Disclosure and local data

Provider requests can include inquiries, selected excerpts or full articles,
graph information, record metadata, and recent conversation; opened records can
appear in later context. Editorial turns can send prior packet history. Calls
may incur charges or count against a plan; generated output is not guaranteed
accurate or grounded. Packages contain plaintext source material and are not
access control. Review the vault and selected provider before consenting.

CLI ChatGPT answer streaming is on by default per model: unvalidated fragments
can appear before rejection and cannot be withdrawn. Use `connect` to change
the setting. Desktop disables legacy ChatGPT answer streaming; editorial
provisional fragments have a separate guarded path described in the
[editorial workflow](editorial-workflow.md). `--session-log`
replaces `scryer-session.log` in the working directory: it redacts `read` input
but records displayed record contents and other normal output, including
provisional text. Standard-error diagnostics are excluded; development traces
and `SCRYER_DIAGNOSTICS` can themselves expose sensitive information. Review
logs before sharing. Temporary plaintext packages are normally removed on exit
or session drain, but forced termination or cleanup failure can leave files.

For OpenRouter troubleshooting, `SCRYER_DIAGNOSTICS=1` can print raw provider
response text, up to 32,768 characters, to standard error. This is distinct from
the session log and can expose sensitive material. Disable it in PowerShell with
`Remove-Item Env:SCRYER_DIAGNOSTICS`; review any captured output before sharing.
Legacy CLI history includes the last ten nonempty player commands, including
help and failed commands. Terminal capture may expose a typed `read` key.

## Testing and distribution

Run offline checks from the repository root:

```powershell
dotnet build src/Scryer
dotnet run --project tests/Scryer.Tests
```

See [editorial workflow](editorial-workflow.md#verification-and-limits) for
focused editorial checks and [compilation](compilation.md) for package
construction and warnings.
Offline mocks and synthetic desktop lifecycle checks do not establish live
provider compatibility, native UI behavior, disclosure safety, or published
build operation.

For a feedback CLI build and matching-platform smoke test:

**The smoke test can call the selected provider:** it submits a no-match scry,
which can invoke Oracle. Do not run it against a configured provider without
authorization and acceptance of possible usage. For a no-network check, use a
separately verified offline configuration and appropriate network controls; the
script does not enforce offline mode.

```powershell
./scripts/build-feedback.ps1 -Runtime win-x64
./scripts/smoke-feedback.ps1 -Executable artifacts/win-x64/Scryer.exe
```

The script also supports `osx-x64` and `osx-arm64`, accepts `-Vault` and
`-Output`, and refuses to overwrite an existing output directory. Review
compiler paths and warnings. Desktop bundling accepts either an already compiled
package or a vault directory to compile first:

```powershell
./scripts/build-desktop-bundled.ps1 -Package <package.sqlite> -Output <new-directory>
./scripts/build-desktop-bundled.ps1 -Vault <vault-directory> -Output <new-directory>
```

Specify exactly one of `-Package` and `-Vault`. The vault option compiles a
temporary plaintext package and removes its temporary directory after publishing
or failure; forced termination or cleanup errors can leave it behind. Review
compiler warnings and included content before distribution. The output directory
must not already exist, and a failed publish can leave partial output there.

Both bundling and extraction expose plaintext content; recipients can extract
the entire package, including author-facing material. Restore and publishing
may require network access. CI uses the example fixture, not the private vault;
artifacts are unsigned and not notarized. Eligible records can enter the mixed
graph. Embedded record loading in a published feedback executable remains
unverified; the smoke test does not establish it. See
[compilation](compilation.md#classification-and-disclosure). Before distribution, arrange an
authorized vault build, review contents and licenses, test clean target machines,
and resolve signing/notarization and dependency advisories. Self-contained
builds bundle their runtime: use a patched .NET 10 runtime pack (10.0.16 or
later for CVE-2026-128145), verify the bundled runtime, and rebuild and
redistribute existing executables. The desktop documentation also identifies
high-severity advisory GHSA-xrw6-gwf8-vvr9 for a transitive dependency; assess
and remediate before distribution.

### macOS synthetic desktop cross-publish experiment

The desktop helper above currently accepts only `win-x64`. The following
manual experiment was run on Windows for both `osx-arm64` and `osx-x64`; it
does not establish native Mac execution or a release pipeline. It explicitly
uses the synthetic fixture rather than the default vault. Choose fresh output
paths and check each command's exit status:

```powershell
dotnet build src/Scryer/Scryer.csproj -c Release
dotnet src/Scryer/bin/Release/net10.0/Scryer.dll --compile-vault tests/fixtures/example <fresh-package.sqlite>
dotnet publish src/Scryer.Desktop/Scryer.Desktop.csproj -c Release -r osx-arm64 --self-contained true -t:Rebuild `
  -p:RuntimeFrameworkVersion=10.0.16 -p:PublishSingleFile=false -p:DebugType=embedded `
  "-p:BundledKnowledgePath=<absolute-package-path>" -o <fresh-output-directory>
```

Use `osx-x64` in a separate output for an Intel Mac. The experiment verified
both runtime configuration versions and hashes of `libcoreclr.dylib` and
`System.Private.CoreLib.dll` against the corresponding locally restored
10.0.16 runtime packs; it did not independently authenticate those packs or
check all dependencies. Review current advisories and independently verify
the selected runtime before any later build or distribution.

The resulting synthetic ZIPs are under `artifacts/macos-feasibility` and
contain the complete multi-file output plus instructions. After extraction on
the matching Mac, keep files together, run `chmod u+x Scryer.Desktop` if
needed, and start `./Scryer.Desktop --offline` from that directory. The app is
unsigned and not notarized: macOS may block it. Record the exact error rather
than disabling system-wide protections. Offline mode does not expose provider
settings and is not an OS network sandbox. No native execution, fresh machine,
live provider, signing or distribution behavior has yet been verified.

## Historical detail

The following archived guides preserve earlier operational detail and may contain
stale links or behavior; this maintained guide and current source take precedence:
[CLI](archive/cli.md), [desktop host](archive/desktop-host.md),
[provider setup](archive/provider-setup.md), and
[feedback builds](archive/feedback-build.md).
