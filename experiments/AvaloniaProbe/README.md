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

The window is in `experiments/AvaloniaProbe.View` and references only the
frontend contract and Avalonia. The executable in `experiments/AvaloniaProbe`
is the synthetic composition host and references the engine to create fixtures.
