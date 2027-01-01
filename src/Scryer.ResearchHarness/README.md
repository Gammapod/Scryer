# Synthetic research session harness

This is an isolated experimental harness, not the production desktop host.
It uses `SessionWindow` and a typed in-memory `IInquirySession`; it never opens
a vault, parses Scryer CLI commands, chooses a provider, or makes a model
request. Fixture snapshots and action results are scripted, not a real runner:
in particular their accepted citations and offer expiry do not prove backend
validation.

## Portable checks

With the .NET 10 SDK and restored dependencies:

```
dotnet run --project tests/ResearchHarnessChecks/ResearchHarnessChecks.csproj
```

These checks assert the fixture's duplicate-title IDs, citation and offer IDs,
recorded actions, revisions, refreshed citation, expiry, departure and reentry.
They do not instantiate a frontend or test native interaction.

## Opt-in native geometry probe

Windows, PowerShell 7, .NET 10, Avalonia's native dependencies, and a working
interactive Windows desktop session are required. Restore may use configured
NuGet sources on a clean machine. An approved existing
`%LOCALAPPDATA%\Temp\opencode` directory is required. Explicitly run:

```
pwsh -NoProfile -File src/Scryer.ResearchHarness/run.ps1 -Native
```

The runner creates a unique directory under that root, builds into its
`artifacts` directory, launches a visible synthetic session and writes a
create-only `result.json` there. It prints the directory and leaves it for
inspection; remove it manually when finished. It does not overwrite legacy
evidence. A 60-second process limit and per-condition 8-second limits bound
waits; the runner kills the child process tree on timeout or teardown. Exit 0
means all assertions passed, 2 means explicit skip, and a nonzero error means
build, startup, timeout or assertion failure. A missing display or missing
native dependency may be reported as startup failure rather than skip.

The probe opens the real research view using its button and inspects typed
`VertexControl` descendants, requiring the exact expected IDs and count. It
checks actual view updates, selected citation and offer action dispatch to the
fake session, selection retention and expiry, control reuse, reentry, and
connection-point identity after forced retemplating. It also checks a nonempty
edge and that its endpoints are within each live symbol's bounding-circle
radius plus 24 device-independent pixels after retemplating. This is a coarse
geometry assertion, not a screenshot or a pixel-perfect visual comparison.
The probe uses reflection to select a node and inspect view-local state, and
raises button click events directly. Thus it does **not** establish mouse,
keyboard, drag, focus, accessibility or real automation behavior. Reflection,
visual-tree and GraphX assumptions are deliberate test instrumentation and may
need updating if frontend internals change; missing assumptions fail the run.
One Windows run passed these assertions against synthetic snapshots; this does
not establish reliability across machines or the untested interaction paths.

`-InteractiveNative` explicitly reports SKIP: pointer/drag/screenshot
automation is not implemented. No pointer, foreground manipulation or screen
capture is performed by this runner. Interactive verification requires separate
approval and a future guarded implementation; do not use the legacy scripts as
a substitute. The older `research-native-harness` and its evidence are left in
place; its scripts have different and potentially destructive output behavior.

For manual exploration only, `dotnet run --project
src/Scryer.ResearchHarness` opens the session and a separate stage
controller. Closing the session completes subscriptions and closes the
controller.
