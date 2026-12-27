# Avalonia UI probe

This is a disposable offline interface experiment, not the product desktop
application. It uses `RunningInquirySession` and synthetic in-memory lookup,
oracle, creative and record fixtures. It does not load `Contents/Orr`, read
provider settings or credentials, or contact a provider. It does not demonstrate
live retrieval, model behavior, provider compatibility or disclosure safety.

With Avalonia Desktop and Fluent 11.3.7 already in the local NuGet cache:

```powershell
dotnet restore experiments/AvaloniaProbe --source "$env:USERPROFILE/.nuget/packages"
dotnet run --project experiments/AvaloniaProbe --no-restore
```

Try a scry with any text; include `missing` to exercise automatic oracle.
Select **Scour**, search `sample`, and select the synthetic record. Other
supported modes use synthetic responses; apocrypha is still subject to the
application's normal eligibility rules.
The sample document contains 32 numbered synthetic paragraphs for scroll
experiments; its exact layout depends on the view.

The left panel is a pseudo-terminal transcript of player actions and distinct
output blocks; record search results stay in the transcript after their
selection expires. Current record choices appear inline and become plain
historical output when no longer active. The right panel is state/trace and
related-topic choices.
Provisional responses, when supplied by a future fixture, are labeled. The probe
rebuilds controls per snapshot, has no scrollback cap, and does not preserve scroll
position. An overflowed subscription asks for a restart; it does not auto-retry
actions or reattach. Closing the view detaches it; no cancellation of in-flight
operations is promised. This fixture does not configure a live session or test
streaming latency.

## Editorial incremental stream probe (experimental)

This opt-in mode composes the actual `SessionWindow` with a deterministic
in-memory editorial source and an `IIncrementalEditorialGeneration` fixture.
It is a probe/experiment, not product UX or a provider integration. It reads no
vault, settings or credentials and makes no provider or network calls. The fixture
is trusted code, not an OS network sandbox.

Build and launch from the workspace root in a terminal that keeps redirected
standard input open:

```powershell
dotnet build experiments/AvaloniaProbe --no-restore
dotnet experiments/AvaloniaProbe/bin/Debug/net10.0/AvaloniaProbe.dll --editorial-stream-probe
```

In the actual view, choose **Editorial turn**, enter
`How should the cobalt marker be interpreted?`, and submit. Keep the terminal
open: type `release` and press Enter once, inspect the provisional response in
the window, then repeat `release` to observe a second cumulative replacement.
The generation remains gated (not timer-driven) until `accept`; after typing
`accept`, the fixture returns its final proposal and the session validates it,
replacing provisional text with accepted text. `quit` releases gates and closes
the host. Use a fresh process for another run.

The fixed fragment sequence is enforced by
`EditorialStreamScenario.CheckSequenceAsync`, runnable offline with:

```powershell
dotnet experiments/AvaloniaProbe/bin/Debug/net10.0/AvaloniaProbe.dll --editorial-stream-check
```

That check verifies two cumulative fixture callbacks precede its final proposal;
it does not prove frontend application timing. This scenario does not currently
automate waiting for each `SessionWindow.AppliedRevision`. The view's own
snapshot behavior can be inspected interactively, but no pixel correctness,
native input, live grounding, provider compatibility, editorial quality or
settled product UX is established.

The window is in `src/Scryer.Desktop.View` and references only the
frontend contract and Avalonia. `experiments/AvaloniaProbe.View` is a
compatibility project reference; precompiled consumers must rebuild after the
view assembly move. The executable in `experiments/AvaloniaProbe`
is the synthetic composition host and references the engine to create fixtures.

## Shared scenario mode

After building, the host can attach the same scenario session used by the
headless driver to `SessionWindow(IInquirySession)`:

```powershell
dotnet build experiments/AvaloniaProbe --no-restore
@('start','finish','scour','open','quit') | dotnet experiments/AvaloniaProbe/bin/Debug/net10.0/AvaloniaProbe.dll --scenario
python -B -m unittest discover -s experiments/AvaloniaProbe -p "test_window_host.py"
```

The test requires a usable desktop session and checks process reports, not
pixels. For interactive inspection, launch the DLL with redirected stdin and
stdout, read each JSON line, then send the next command; keep stdin open to hold
the window. See `../SyntheticSessionDriver/README.md` for commands and gate
limits. EOF or `quit` releases the gate and closes the window. Closing the
window also releases the gate; the process can exit while stdin is still open.
Use only the DLL invocation with redirected streams for this protocol; a Windows
GUI executable started without a console does not promise usable standard streams.

`ready` is sent after the window's Opened event, but **none** of the reports
acknowledges view observation, layout, a rendered frame, or a screenshot. Commands
mutate the same session the window observes; they do not exercise pointer or
keyboard input. A fast piped run may finish before a human can inspect any state.
The optional probe-specific rasterization below waits for its applied revision;
it is not a general view or OS-render synchronization contract. Concurrent
manual UI actions can change the session and invalidate the scripted scenario.

### Synthetic client-area rasterization

In `--scenario` mode only, send `capture` after a checkpoint to rasterize this
host's own window visual to a PNG, without desktop capture. It verifies the exact
probe window is the visible main window and that the session revision has not
changed, waits up to ten seconds for `SessionWindow.AppliedRevision` to match,
and requires `SessionWindow.IsInputEmpty`. The host reads both on the UI thread,
does layout and rasterization there, and rechecks the session and properties
after both operations before writing. The view must set the applied revision
only after applying the complete snapshot; the properties are an experimental
host/view agreement, not a general session contract. The JSON response contains
the revision and path. `capture Phosphor` and `capture Amber` select the fixed
synthetic theme through the debug picker on the UI thread and verify its name
after selection, layout and rasterization; other theme names are rejected.
This does not exercise pointer input or create a product theme API.
It does not synchronize with the OS compositor or prove
what the screen shows. Concurrent session changes are checked but not locked
out throughout file writing; do not interact with the fixture during capture.

```powershell
@('capture','start','capture','finish','capture','scour','capture','open','capture','quit') |
  dotnet experiments/AvaloniaProbe/bin/Debug/net10.0/AvaloniaProbe.dll --scenario
@('capture Phosphor','capture Amber','quit') |
  dotnet experiments/AvaloniaProbe/bin/Debug/net10.0/AvaloniaProbe.dll --scenario
python -B -m unittest discover -s experiments/AvaloniaProbe -p "test_capture.py"
```

Files are created without overwrite in a fresh
`%USERPROFILE%\AppData\Local\Temp\opencode\scryer-synthetic-capture-<random>`
directory. They persist until manually deleted. This is an in-process Avalonia
re-render, not an OS window screenshot: native decorations, compositor effects,
display scaling and actual on-screen pixels may differ. Only use this fixture
window and do not enter other data in it. The check verifies PNG files, revision
association and distinct file bytes; it does not OCR or prove visual fidelity.
The host has no command to scroll a document. If a document is a panel within
the captured main window, a person can scroll it before sending `capture` while
leaving the session revision and input unchanged. Themed files use a theme suffix;
each revision/theme combination is written at most once. Theme selection can
rebuild the view and does not guarantee preservation of scroll position, open
documents or other view-local state; equal session revisions do not prove equal
view state. A separate native document window is not included in the main-window
visual.
