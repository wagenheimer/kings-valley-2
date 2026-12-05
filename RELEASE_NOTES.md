# King's Valley II v1.2.1: setup fixes

> A fix release for the cartridge setup screen. On some PCs, **FOLDER**, **BROWSE** and **SCAN** froze the game and closed it, and the window opened taller than a notebook screen.

| | Fixes |
| :---: | :--- |
| 📁 | **FOLDER** opens the ROMs folder in a separate Explorer / Finder / file manager process, so the game is no longer affected by the PC's shell extensions |
| 🗂️ | **BROWSE** shows the file dialog in front of the game without freezing it, and lists `.bin` cartridges too |
| 🛟 | A setup action that fails now shows a message instead of closing the game |
| 💻 | The window starts at most **80% of the screen** (512×424 on a 1366×768 notebook, 1024×848 on large screens) |
| 🔤 | The **CARTRIDGE SETUP** title no longer shows as black boxes when an earlier extraction is incomplete |

---

## 🧾 Better crash reports

- `kingsvalley2.log` is written next to the game. If that folder is read-only, it goes to `%LOCALAPPDATA%\KingsValley\kingsvalley2.log` instead.
- The log records the system version, each setup button pressed and errors on background threads.
- The log is replaced each time the game starts: copy it right after a problem, before opening the game again.

## 🛠️ Under the hood

- New `ShellLauncher` (folders and documents out of process) and `WindowSizing` (starting window size), both covered by unit tests.
- The ROM file dialog runs on its own STA thread, owned by the game window.
- The test suite no longer touches the developer's real extraction folder: the level editing tests now share the extraction tests' collection.

## ✔️ Validation

- `dotnet build KingsValley.slnx` and `dotnet test`: 336 passed, 11 skipped (local ROM tests), 0 failed.

A supported, user-supplied cartridge ROM is required. King's Valley II is © Konami; this is a non-commercial fan project.
