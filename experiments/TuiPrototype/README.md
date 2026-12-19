# Terminal UI prototype

Standalone, synthetic Terminal.Gui layout experiment. It does not reference the
Scryer application, open a vault or package, call a provider, persist a session,
or implement production commands or record handling.

## Run

Requires the .NET 10 SDK and an interactive terminal. From the repository root:

```powershell
dotnet run --project experiments/TuiPrototype
```

The first build needs the pinned Terminal.Gui NuGet package and its dependencies
available in the local cache or from a configured package source. Subsequent
builds can use the cache offline.

## Controls

Type in the fixed bottom input bar and press Enter. `help` lists the synthetic
commands; `stream` advances through timed simulated dowsing/search and
augury/selection stages, then appends a fixture in chunks followed by two
fixture topic choices; enter `1` or `2` to select one. These stages are only
labels on a timer: no search or selection is performed. `record` displays a
synthetic message; `exit` or Ctrl+Q closes the UI. Throughout the simulation,
submissions other than `exit` remain in the input bar; press Enter again after
completion to submit them.

The right-hand state panel shows the current scripted status and trace history.
Its chunk count measures only the fixture animation, not a real model's progress.
Page Up and Page Down scroll the transcript; Ctrl+Page Up and Ctrl+Page Down
scroll state history. Ctrl+End returns both to the latest output and resumes
following. Resizing adjusts the columns and keeps the input at the bottom; use
a reasonably wide and tall terminal for both panels.

## Limitations

This is a disposable presentation spike, not a functional Scryer shell. The
stream has no provider, validation, failure or cancellation behavior. The topic
choices are fixed fixtures, not search results, and selection invokes no workflow.
The state history records only actions scripted in this prototype, not production
workflow stages. The record is framed as UI text, not
the production byte-exact record protocol. Scroll position and wrapping depend
on Terminal.Gui and terminal dimensions; narrow or very small terminals, Unicode
cell widths, terminal compatibility and accessibility need interactive review.
Transcript and trace memory are unbounded. Some terminals may intercept modified
scroll keys. No security, disclosure, grounding or production
behavior is established by this experiment.

## Context dimming exploration

Enter `context` to insert a synthetic transcript scenario, then enter it again
to cycle three supplied snapshots. The scenario retains all its text, including
four mixed exchanges and twelve additional command lines. Its states are fixture
data per history field and snapshot: the UI does not calculate a command window,
make requests, or inspect application state. Other transcript lines have no
supplied preview status and should be regarded as unknown.

Each query and response line has separate `S` (selection) and `Y` (synthesis)
markers: `E` means eligible in the synthetic preview, `-outside` means outside
that preview, `-not projected` means that field is not projected, and `?` means
unknown. These non-color markers are a textual dimming surrogate: this TextView
does not implement per-entry dim colors. Eligibility is **not** a guarantee that
a field is sent: stages can be skipped or fail and budgets can truncate fields.
The preview never makes claims about evidence, which is separate from history.

For comparison only, standard two-call scry selection projects recent exchange
kinds and queries and scry responses, not creative responses; synthesis can
receive mixed recent exchanges. Both have field and aggregate budgets and may
truncate. Production context uses the last ten nonempty player commands,
including the current one; failed commands and help count, automatic invocations
share a slot, and blank inputs do not count. See FLAT-01, SW-03 and CTX-01 in
`docs/invariants.md`. The fixture snapshots are illustrative, not a simulation
or verification of that policy, evidence selection, or provider disclosure.
