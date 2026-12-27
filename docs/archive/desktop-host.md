# Experimental desktop host

> **Provider coordination:** Normal startup retains its approvals and holds an
> exclusive cooperative session lease until drain.
> Explicit `--offline` (optionally `--dev-compile`) remains local. Other binaries
> and lower-level callers that do not cooperate with the lease are not constrained.

`src/Scryer.Desktop` attaches `src/Scryer.Desktop.View` to the shared
package-backed workflow. This is a promoted foundation, not a production release.
The old `experiments/RealSessionHost` project builds the same host source for
compatibility. The Windows settings host can start offline or restore an approved
exact saved ChatGPT or OpenRouter selection; it never falls back to another provider or model.

For a user-controlled trial, from the repository root in an interactive terminal:

```powershell
dotnet run --project src/Scryer.Desktop -- --dev-compile
```

Explicit offline startup is available with `--offline` for the bundled package,
or `--offline --dev-compile` for the development source. It does not read saved
provider selection and connects no provider; model-dependent actions are
unavailable. It still requires the two package/source approvals and does not
change saved provider settings. Plain offline startup does not expose in-window
provider switching.
Normal startup enables the Windows saved-provider service, including when the
desktop selection is offline. `--settings` and `--offline --settings` are retired:
launch normally for settings, or use `--offline` for local-only operation.
The desktop selection file is distinct from the CLI selection. If the desktop
file is absent and a valid legacy CLI ChatGPT selection exists, a Windows dialog
offers a one-time import of that exact model. Yes writes the desktop selection
under a lease and recovery marker; it does not approve online use. No records
an explicit desktop offline choice under the same protection, so it is not offered
again. The CLI selection is not changed. An existing desktop choice, including
offline, takes precedence. Corrupt or unreadable files and recovery markers fail
closed rather than being treated as absent. A fresh installation with neither
selection starts offline with settings available.
The optional amber settings panel shows active, saved
and offline status; it offers credential-only connection, exact first-model
selection and saved-model changes, saved switching, offline, and confirmed removal
including credential-only accounts. It also offers separately authorized OpenRouter
and ChatGPT discovery. ChatGPT discovery may refresh rotating credentials;
cancellation or failure during refresh can require independent recovery.
Connecting alone does not activate a
model. Model selection and switching require separate activation approval; removal
requires confirmation. Discovery may return an incomplete list (OpenRouter requests
only a first page) and does not establish prices or model availability. Frontend lifecycle and visual
behavior and live OAuth are not proven.
Live provider
operation is unverified. An unavailable or corrupt settings store fails normal
startup; use `--offline` to start without it.
`DesktopInquiryHost.Session` is now typed as `IInquirySession`; rebuild callers
compiled against the former concrete property.

This explicit development mode resolves `Contents` directly under the process
launch working directory, not under the executable or project directory and not
specifically `Contents/Orr`. Run it from the workspace root; launching from a
different directory selects that directory's `Contents`, if present. The exact
absolute source is displayed before approval. A missing or unavailable directory
fails without falling back; check the working directory and relaunch. The directory
is checked again just before compilation, but it can change concurrently.

Alternatively choose a source explicitly:

```powershell
dotnet run --project src/Scryer.Desktop -- --vault <source-path>
```

Replace the placeholder with the chosen source path. Normal startup reads the
desktop selection and displays the exact provider and model. It never chooses a
substitute. The previous `--provider ... --model ... --vault ...` form is
rejected; select the provider and exact model in desktop settings and relaunch
normally. Saved settings may change, and checking a slug does not verify account
access or model availability.

The startup window shows the resolved source vault path, provider, exact slug and a
disclosure, then offers approval or decline. Only approval compiles a temporary local
package. It displays that package path and disclosure and requires a separate
button approval before creating the session. Closing or declining exits. The saved selection
is checked again; it is not itself consent. Compilation reports counts and a
warning count; use the CLI's `--compile-vault` command to inspect warnings.
The temporary package contains local setting data in plaintext and is not an
access-control boundary. It uses the approved local OpenCode temporary directory
when present, otherwise the system temporary directory.
The full desktop configuration, including inactive saved models and absence versus
explicit offline, is rechecked before compilation and start, and again under the
host's session lease. Older direct selection-only host APIs do not carry that full
approval snapshot. Cooperation by other processes is required; older binaries and
direct APIs can bypass this coordination. The session never falls back.

With no arguments, desktop startup instead requires a precompiled package embedded
in the application; it never falls back to compilation or a source directory.
The first approval permits extraction and validation; the second approves the
displayed extracted package and provider-backed session. Missing, corrupt or
unsupported packages fail startup; close and relaunch a correctly built application.
This mode extracts a temporary plaintext copy, removed after session drain on normal
shutdown. Bundling does not provide secrecy.

For an experimental Windows build, supply an already compiled package explicitly:
`./scripts/build-desktop-bundled.ps1 -Package <package.sqlite> -Output <new-directory>`.
This invokes single-file self-contained publish and embeds that package; it does
not compile a vault. Build output and dependency restore may require network access.
Inspect and test the resulting output before distribution. The whole supplied
package is included; protect the source and output appropriately. Published-build
operation is not established by offline lifecycle checks.

During use, the selected provider, OpenAI or OpenRouter, may receive inquiries, selected excerpts or full article
bodies, graph information and conversation history. An inquiry can cause
multiple and automatic downstream provider calls. Credential refresh and model
catalog requests can also occur. Usage may be paid or count against the user's
plan; accuracy, model availability and cost are not guaranteed. The desktop
host uses saved provider-specific low-reasoning options when available; ChatGPT
provisional streaming is disabled. The startup disclosure also covers the
optional editorial-turn workflow: multiple calls and a separate in-memory packet
history that may be sent with later turns. Editorial turns use the exact active
provider/model; changing identity requires a separate context-transfer
confirmation. Offline or unsupported sessions do not expose editorial execution.

Closing disables the window and waits for an accepted operation to drain before
disposing the provider client and removing the temporary package. The session
contract accepts cancellation for editorial turns, but the current Avalonia view
does not expose a cancellation control; a blocked operation can delay close
indefinitely. If
the process is terminated forcibly, temporary-package cleanup is not guaranteed.
The view and session do not provide a confidentiality or access-control boundary.

The startup window uses the asynchronous lifecycle. Compilation and bundled
package extraction and validation run off the UI thread; closing during that
work or startup waits for it rather than cancelling. Validation reads package
graphs and can take time and memory proportional to the package.
An error leaves the window open with a generic diagnostic; close and relaunch to
retry. The diagnostic does not identify the cause; for settings-enabled startup it
mentions local-only `--offline` and independent recovery without suggesting
marker deletion. Synthetic desktop checks exercise startup button events, UI-thread close
during gated work and handoff to an injected window. They do not verify native
input, pixels, the production session view or actual application shutdown. The
standalone CLI is unchanged.
SQLite package creation attempts to remove its reserved partial file on failure
before a lease is returned. If removal fails, both failures are reported and the
file may remain. Use a trusted temporary directory: cleanup does not protect against
concurrent replacement of the reserved path. Forced termination can leave files.

The host has been checked offline with synthetic data and mocked adapters, not
with the user's vault or a live provider. Compatibility, output quality and
disclosure safety remain unverified. Restore reports high-severity advisory
[`GHSA-xrw6-gwf8-vvr9`](https://github.com/advisories/GHSA-xrw6-gwf8-vvr9)
for transitive `Tmds.DBus.Protocol` 0.21.2. Assess and remediate before
distribution.
