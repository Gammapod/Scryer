# Offline browser engine experiment

This separate spike mounts the shared `SessionView` over the actual
`RunningInquirySession`, `EditorialRunner`, guarded JSON protocol and
`SqliteEditorialSources`. Its local fixture adapter always returns scripted,
clearly labeled non-answers; it is not a model. The actual search and validated
selection may cite a fixture section, but that citation is not evidence for
the scripted text. There are no provider settings, credentials or provider
requests. Static files are still fetched from the local HTTP host.
This host accepts only its sealed local fixture adapter and exposes no provider
settings. The full engine is included; this boundary is not a network sandbox.
Future web/itch product direction is OpenRouter only, but no browser provider
integration is implemented or offered by this experiment.

The resource **must only be compiled from `tests/fixtures/example`**; it is
embedded in the public build and can be extracted by anyone receiving it.
Never replace `example.sqlite` with Orr or other private content.

From the repository root, with the pinned .NET SDK, `wasm-tools`, and Python:

```powershell
dotnet run --project src/Scryer -c Release -- --compile-vault tests/fixtures/example experiments/BrowserEngine/example.sqlite
dotnet run --project experiments/BrowserEngine/Checks/Checks.csproj -c Release
dotnet publish experiments/BrowserEngine/BrowserEngine.csproj -c Release
python -m http.server 8002 --bind 127.0.0.1 --directory experiments/BrowserEngine/bin/Release/net10.0-browser/publish/wwwroot
```

Compilation refuses to overwrite an existing file. To rebuild, remove only
`experiments/BrowserEngine/example.sqlite`, then rerun the fixture compilation.
Open `http://127.0.0.1:8002/`, submit `keepers`, and check the clearly labeled
scripted answer and fixture citation. Submit `zzzxqvnonexistent` to exercise the
empty-search Null Reading. Browser rendering, actual WASM execution and input
must be checked separately; the offline checks run on the desktop .NET runtime.

To test the file picker, **first use only the synthetic**
`experiments/BrowserEngine/example.sqlite` generated above:

1. Reload the page; the header says the bundled synthetic example is current.
2. Select **Choose local SQLite package**, pick that synthetic file, and confirm
   the header and opening identify a user-selected local package.
3. Submit `keepers`; responses remain explicitly scripted non-answers. Cancel a
   subsequent selection and try an invalid file; the previous package should
   remain usable and no automatic retry occurs.

The picker copies at most 32 MiB into the browser runtime virtual filesystem,
checks the SQLite header, and opens through the existing read-only editorial
source. Schema/graph checks reject invalid packages but are not a complete
malicious-file or resource-exhaustion defense. A candidate is staged before
replacing the current session; old accepted work drains before its source and
temporary file are released. Deletion is best effort, not secure erasure.
The browser may create additional copies during selection; memory, extensions,
same-origin scripts, caches, crash reporting and local machine behavior can
expose data. A picker is not access control. Do not infer provider-transfer
permission from choosing a file. Picker behavior in browsers and embeds remains
to be verified.

The publish enables JSON reflection, roots the engine and fixture assemblies
for trimming, and references the existing executable
engine with self-contained reference validation disabled, like BrowserHello.
It emits IL2026 trimming warnings and SQLite WASM0001 varargs warnings. This is
not a production architecture or proof that any untested paths are WASM-safe.
Restore may use package feeds.

## Orr and ChatGPT

No Orr package is compiled, opened, bundled, or served by these commands.
Only after the user validates the synthetic picker and chooses to proceed could
they select their own separately compiled package locally. Do not copy a private
package into static publish output.

Desktop ChatGPT sign-in, browser authentication, credential recovery, browser
transport and authorization are not implemented here. Choosing ChatGPT and Orr
for future use does not approve transmitting content or making paid calls. A
future live operation needs a separate, specific user authorization.
