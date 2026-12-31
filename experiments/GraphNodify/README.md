# Synthetic Nodify comparison

Standalone experiment, unrelated to Scryer's desktop view or session contracts.
Requires .NET 10 SDK and a NuGet restore; after restore it runs locally without
vault or provider access. From the repository root:

```powershell
dotnet restore experiments/GraphNodify/GraphNodify.csproj
dotnet run --no-restore --project experiments/GraphNodify/GraphNodify.csproj
dotnet run --no-restore --project experiments/GraphNodify/GraphNodify.csproj -- --check
```

Nodify's default gestures provide right/middle-drag pan, wheel zoom, click
selection and node drag. This is a static circular arrangement, not a
force-directed layout: NodifyAvalonia is a node editor, not a layout engine.
There are 14 distinct synthetic nodes, including two named Duplicate (shown
with distinct IDs), a ring, one parallel edge and one self-loop. The edge list
is textual so those identities remain inspectable.

Limitations: the straight connection renderer does not separate parallel edges
or draw a visible self-loop when both endpoints coincide; direction and edge
labels appear only in the edge list, not as arrows or labels on the canvas.
Anchors assume a fixed node size; long labels and selection appearance need
interactive review. No graph editing, persistence, force layout, accessibility
or production integration is provided. Selecting/dragging/panning/zooming and
rendering have not been manually verified; a Windows process stayed alive for
five seconds after launch, which does not establish correct display or input.

Direct packages: Avalonia.Desktop and Avalonia.Themes.Fluent 11.3.7;
NodifyAvalonia 6.6.0 (MIT, package declares Avalonia >=11.1.0);
Tmds.DBus.Protocol 0.21.3 is explicitly pinned as in production, because the
initial restore resolved 0.21.2 and reported NU1903/GHSA-xrw6-gwf8-vvr9.
Dependencies are restored from NuGet; review their licenses and advisories
before distribution. `dotnet build` succeeded on Windows with zero warnings
and errors after the pin. These checks do not assess visual quality or UX.
The `--check` mode verifies fixture counts and the presence of a self-loop and
two parallel edges without starting a window; it does not test rendering.
