# King's Valley II v1.2.0: the Level Editor release

> This release is a full pass on the level editor. Stages are now browsed with the cartridge's own artwork. Objects already placed can be dragged around. A stage map follows every edit, and a level check takes you straight to each problem before you play it.

| | Highlights |
| :---: | :--- |
| 🖼️ | **Stage browser with real artwork**: Grid, Cards and Large views of every cartridge stage, drawn with that cartridge's rooms and objects |
| 🗺️ | **Stage map**: a live minimap of the whole level under the Inspector; click a room to jump to it |
| ✋ | **Drag to move**: move Vick, the exit door, stones, items, enemies and mechanisms with the mouse |
| ✅ | **Check (F7)**: finds problems and jumps to each one; Test refuses a level that cannot be finished |
| 🧱 | **Room management**: delete rooms with Undo, and step through rooms with PageUp/PageDown |

---

## 🖼️ From Game, now with the cartridge's own art

- Every stage of an installed campaign (**MSX1 / Original**, **MSX2 / Original**, **MSX2 / Contest**) is shown with all of its rooms at their room-map positions. The pictures are drawn at runtime from the extracted cartridge: room art, soul stones, sarcophagi, enemies, items and Vick.
- Three views:
  - **Grid**: all stages at a glance.
  - **Cards**: twelve per page, each with its pyramid and how many rooms, soul stones and enemies it has.
  - **Large**: two per page, so stages with several stacked rooms stay readable.
- Change page with the arrows, the mouse wheel or PageUp/PageDown. Switching views keeps the same stages in sight.
- Drawing is spread across frames (12 ms per frame) and cached per size. A schematic map stands in only until the artwork is ready.

## 🗺️ Stage map

- Below the room map, the **Stage map** shows every room of the level being edited, with its artwork and objects.
- It redraws only the rooms that changed, outlines the active room, and switches rooms on click.

## ✋ Editing that feels direct

- **Drag objects** with Select to move them by whole cells. Vick, the exit door, soul stones, items, enemies and mechanisms all move this way and stay inside their room. A solid mechanism carries its wall cells along, and Undo puts everything back.
- **Erasing is exact**: the Eraser (and the right mouse button) removes any object whose sprite covers the cell, not only the one anchored there. Erasing a rotating door or another solid mechanism also clears its wall cells.
- **Enemies look like they do in the game**. A hopping guard is drawn as the crouched statue it first appears as after its spawn cloud (ROM routine B2FE). Mummy sarcophagi get a small **M** or **G** badge instead of a letter printed over the art.

## ✅ Check before you play

- **Check** (or **F7**) runs the level validator and steps through each problem, outlining it in the room and in the full-stage view. It reports:
  - no soul stones, or too many;
  - Vick inside terrain;
  - buried stones and items;
  - duplicates;
  - disconnected rooms.
- **Test** (F5 / P) stops with a dialog when a level cannot be completed. From there you can choose **Show problem** or **Test anyway**.
- All 140 cartridge stages (MSX1, MSX2 and Contest) pass the validator with no issues.

## 🧱 Rooms and navigation

- **Delete room** in the Inspector removes the current room, renumbers the rest, and can be undone.
- **PageUp / PageDown** step through rooms. Room-map numbers are centred in their cells.
- The Inspector shows a rooms · stones · foes summary.
- **Keys** (or **F1**) opens a shortcut reference.

## 🛠️ Under the hood

- **`StageDocument`** (in `KingsValley.Core`) now holds the level being edited and every edit operation: paint, fill, erase, place, move, paste, add and remove rooms. It has no UI dependency and is covered by its own tests. The editor scene only turns input into document calls.
- **`StageJsonWriter`** saves levels in the extractor schema without reading a cartridge stage as a template, so user levels no longer inherit extractor-only fields. All 140 cartridge stages round-trip through it unchanged.
- Local slots are validated and written atomically.
- About 1,900 lines of an unreachable legacy keyboard editor were removed, along with their environment variables.
- `Wagenheimer.MsxGraphics` is now a shared submodule (`lib/MsxGraphics`, pinned at v1.0.0), also used by King's Valley I. The build no longer hardcodes a local drive for sibling dependencies.

## 📚 Documentation and community

- 🇧🇷 New **Portuguese README** (`README.pt-BR.md`).
- New bilingual **CONTRIBUTING.md**.
- Bug and ROM issue forms that ask for hashes, never ROMs.
- The [level editor guide](docs/en/LEVEL_EDITOR.md) covers Check, room deletion, dragging, the Stage map, the stage browser views, how enemies are shown and the code layout.
- The project site footer links the sibling MSX projects.

## ✔️ Validation

- `dotnet build KingsValley.slnx`: **0 warnings, 0 errors**.
- Core suite: **327 passed**, 8 optional tests skipped, no failures.
- Editor probes exercised the following on real cartridge stages:
  - Delete room, Undo, the Test guard, Check and object dragging;
  - full-stage editing and returning from Test;
  - the stage browser views at 1600 × 1000 on MSX1 and MSX2.

---

No cartridge ROM or extracted game asset package is distributed. Supply a supported ROM. The bundled FRS enhancement patches retain their author's separate non-commercial license; see `third_party/FRS/README.md`.
