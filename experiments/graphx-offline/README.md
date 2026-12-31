# GraphX offline synthetic prototype

Standalone experiment; it does not reference Scryer, a vault, or a provider.
The graph is generated in memory: 30 distinct vertices (two share the label
`Duplicate`), a ring and cross-links, three edges from Node 00 to Node 01,
and a self-loop on Node 04 (43 edge objects total).

## Run

Requires the .NET 10 SDK and a graphical desktop. From the repository root:

```sh
dotnet restore experiments/graphx-offline/GraphPrototype.csproj
dotnet run --no-restore --project experiments/graphx-offline/GraphPrototype.csproj
```

Restore needs NuGet access, or an already populated package cache. After restore,
the application uses only its generated in-memory data and needs no network.
For a fully offline build use a pre-populated NuGet cache and
`dotnet build --no-restore` followed by `dotnet run --no-build`.

The toolbar has fit and Fruchterman-Reingold (FR) force-relayout buttons.
Use wheel to zoom, middle-drag or Shift-drag to pan, and click/drag a node.
The selected node turns amber; the status shows its distinct numeric identity,
including for the two `Duplicate` nodes. Fit computes a rectangle around the
current vertices with a margin; the initial layout and relayout also request fit.

This experiment supplies its own vertex template and an edge template with a
target arrow. It initializes GraphX's selected-vertex set, requests drag and
edge updates, disables edge hit testing, and suppresses generated edge labels
that otherwise show the type name `GraphPrototype.Link`. The edge router is
disabled in favor of straight connections; FR and FSA overlap removal remain
configured. Parallel separation is requested, not guaranteed. The self-loop
uses a small star indicator near Node 04, not a loop-shaped edge. Edges are not
selectable and their individual identities/labels are not displayed.

## Evidence and limitations

* On Windows, `dotnet build --no-restore` succeeded with zero warnings/errors.
  A native screenshot showed styled nodes, no Link boxes, target arrows and
  the self-loop star; another showed Node 00 highlighted after a simulated
  pointer drag. Windows UI Automation found 30 node labels, including two
  duplicates, and zero `GraphPrototype.Link` labels. It reported Node 00 moving after the drag,
  and the status named its identity. Separate simulated wheel, fit-button,
  relayout-button and middle-drag interactions changed or restored the node's
  screen bounds. These are narrow checks of this Windows build, not a full
  usability or accessibility test. Random FR layouts vary. Parallel edges and
  arrowheads can overlap or be hard to distinguish; edge crossings remain.
  Shift-drag, all nodes, behavior after repeated relayout/drag, other platforms,
  and keyboard or touch interaction were not verified.
* GraphX's public APIs compile for FR layout, FSA overlap removal,
  parallel-edge separation, selection and dragging. These are configuration
  requests, not a guarantee that each edge case renders correctly. GraphX
  edges have distinct identity, not duplicate-node-label identity.
* GraphX Fluent theme 4.2.0 is the only published theme version found in the
  configured NuGet feed; controls and logic are 4.4.8. The theme declares
  minimum GraphX controls 4.2.0 and Avalonia 12.0.3. This mixed-version
  combination builds and starts but has not been comprehensively validated.
* Avalonia Desktop and Fluent are 12.1.1; QuikGraph resolves to 2.5.0.
  Other transitive dependencies include SkiaSharp, HarfBuzzSharp and
  platform-specific Avalonia/native assets. Inspect the complete resolved set
  with `dotnet list experiments/graphx-offline/GraphPrototype.csproj package --include-transitive`.
* Westermo GraphX packages declare Apache-2.0; the upstream
  [repository](https://github.com/westermo/GraphX) is a fork of PantherNet
  GraphX. Check all transitive package licenses independently before shipping.
  No license compatibility or production integration assessment is implied.
