# Synthetic session driver

This disposable headless driver exercises the actual typed engine session with
in-memory fixtures only. It is not a desktop UI, product host, provider or vault
integration. It does not test rendering or live behavior.

```powershell
dotnet build experiments/SyntheticSessionDriver
@('start','finish','scour','open','quit') | dotnet experiments/SyntheticSessionDriver/bin/Debug/net10.0/SyntheticSessionDriver.dll
python -B -m unittest discover -s experiments/SyntheticSessionDriver -p "test_*.py"
```

The process emits one JSON line immediately (`ready`), then one per command.
Write commands as lines and read each response before continuing: `start` holds
the fixture at `running-provisional`, `finish` releases it and reports `final`,
`scour` reports `record-choice`, `open` selects row one via its actual current
menu ID and reports `record-open`; `snapshot` reports current state and `quit`
exits. Invalid operations return a JSON `error`. The gate times out after two
minutes; EOF and quit release it. Restart for a fresh scenario. The snapshots
are frontend-contract data, not screenshots; they may contain synthetic drafts.
`capture` is unavailable in the headless host; the synthetic Avalonia host
provides an explicitly scoped client-visual rasterization experiment.
The `sample` record has 32 numbered synthetic paragraphs, intended to overflow
typical document panels. The exact payload is checked after selection; actual
layout and scroll behavior depend on the view.
Build separately before using the JSON protocol so build output cannot mix with
stdout. A client must impose its own process timeout and handle process failures.

The optional Avalonia probe host can attach this same fixture to a window; see
`../AvaloniaProbe/README.md`. The driver itself remains headless and does not
capture visual output or desktop input.
