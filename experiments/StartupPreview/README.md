# Synthetic startup approval preview

From the repository root, in a desktop session:

```powershell
dotnet run --project experiments/StartupPreview
```

This independent experiment opens the **actual desktop startup window**. Read
the first disclosure, approve or decline; if approved, review the second
disclosure and approve or decline again. After both approvals the existing
session view opens with a scripted synthetic session. Close either window to
exit. The prominent preview banner and window title identify the fixture; the
production disclosure text describes real operations that **do not happen in
this preview**. The package is an in-memory placeholder, not a real compiled
file. The source and model are invented labels, not settings or paths.

The preview backend never reads a vault, saved settings or credentials, and
does not create a provider or make network requests. It has no live-backend
fallback; it uses the existing synthetic in-memory session fixture. It is
development tooling, not an OS network sandbox. Ordinary .NET restore may
contact configured package sources; to avoid that, restore with an empty
package-source configuration using already cached packages, then launch with
`dotnet run --no-restore --project experiments/StartupPreview`.

Run `dotnet run --no-restore --project experiments/StartupPreview -- --check`
for the headless factory/lifecycle check. The separate
`dotnet run --no-restore --project tests/DesktopWindowChecks -- handoff`
exercises startup-window button events and handoff with its own fake backend;
it requires a desktop session. Neither check tests native input, pixels, live
providers, actual compilation or disclosure comprehension. This preview is
not the production executable and does not approve any real operation.
