# Browser hello-world spike

This is a disposable Avalonia browser-host experiment, not Scryer's web build.
It embeds a package compiled from the checked-in example fixture, not the Orr
vault. It references Scryer's executable project for its search boundary, but
does not configure credentials or call a provider. The package is extractable.

With the repository SDK, the .NET `wasm-tools` workload, and Python installed,
run from the repository root:

```powershell
dotnet run --project src/Scryer -c Release -- --compile-vault tests/fixtures/example experiments/BrowserHello/example.sqlite
dotnet publish experiments/BrowserHello -c Release
python -m http.server 8765 --bind 127.0.0.1 --directory experiments/BrowserHello/bin/Release/net10.0-browser/publish/wwwroot
```

Compilation refuses an existing output; remove or rename only the synthetic
`example.sqlite` before recompiling. Open http://127.0.0.1:8765/ on the same
machine. The first button tests interaction; the second copies the embedded
package into the browser virtual filesystem, opens it read-only and checks
integrity and a known FTS5 match. The third calls `SqliteKnowledgeSearch` on
the same fixture. Stop the server with Ctrl+C. Restore and workload install can
access the network. This is not a test of provider setup or itch.io hosting.
The experimental project disables the SDK's self-contained executable reference
validation to reference the existing engine executable; this is not a production
architecture. Publish warns IL2026 for reflection-based search JSON decoding and
WASM0001 for unsupported variable-argument SQLite calls; broader behavior and
trimming safety are unverified.
