# Interface experiment: UX notes

These notes capture exploratory direction and open questions. The Avalonia view
is now application-owned in `src/Scryer.Desktop.View`; adoption does not settle
its presentation or establish release readiness.

## Regions and names

| Name | Purpose | Status |
| --- | --- | --- |
| **Main window** or **Terminal** | The primary pseudo-terminal transcript: player actions, generated output, search results, opened-record links and other output. | Player-facing direction; presentation is exploratory. |
| **State display** or **State window** | A secondary area showing the Scryer's state during a turn. | Player-facing direction; its precise content and appearance remain open. |
| **Top label** | The current Scryer / Terminal heading and subtitle. | Keep as-is for now. |
| **Document panel** | A separate in-window reading surface for an opened record, distinct from generated output. The record's search result remains as a link to the retained document. | Experimental presentation; whether it should ultimately be a separate OS window is undecided. |

The terminal is not just a chat history. Historical output, current offers
and model-facing context are distinct. A previously opened record link reopens
the retained document locally; it is not a new search or live offer. Record
contents belong in the document panel, not expanded into the terminal.

## Debug and player-facing elements

- The current input field, action dropdown and Submit button are **debug
  controls**. The player-facing input and command interaction are undecided.
- Fixture, revision and similar implementation status are **debug
  information**, not in-world Scryer output.
- The view's neutral session status does not identify a provider, establish that
  a session is offline, or convey consent. A real host must communicate those
  details accurately before a live trial.
- The state display is intended for players, but its current raw activity,
  stage, trace and diagnostic labels are experimental observations, not an
  approved player-facing design. Some may become debug-only. They are not
  verified reasoning or evidence of grounding.
- The transcript's provisional label and error handling communicate meaningful
  output status; their visual design is not yet settled.
- The current heading remains in place while its eventual presentation is
  explored.

## Theme direction

Design views against **semantic roles**, rather than literal colors or font
names scattered across controls. Candidate roles include terminal background,
panel background, primary text, muted text, accent, link, error, provisional
output, border and focus indicator; typography should likewise have named
roles. These are starting points, not a locked palette specification.

Player-facing themes should be switchable sets of role values. Debug controls
and debug information should use a **separate debug theme** so they are not
mistaken for the intended game interface; changing a player-facing theme should
not erase that distinction. Ensure text and interactive states remain legible.

The probe now has experimental **Phosphor** and **Amber** role sets, switchable
using a debug control. The input controls, theme selector and fixture status
use a separate purple debug palette. The theme selection is not persisted.
The palette values and font are experiments, not approved art direction; focus,
hover, disabled and accessibility behavior still need review.

## Open questions

- Which state and diagnostic observations should a player see, and how should
  they be phrased?
- What should the actual command input and available commands look like?
- How should themes be selected and persisted? Settings and save behavior
  remain future work.
- What should happen to focus and keyboard controls when a document opens?
