# Caps Cursor

A small Windows system-tray app. While **Caps Lock is on or Shift is held**, the text cursor
(the I-beam) becomes the standard Windows I-beam with a capital **A** at its top right.
Otherwise it's the normal text cursor.

![Cursor preview](assets/preview_cursor_64_x2.png) <img src="assets/preview_icon_on.png" width="64" alt="Tray icon">

**Get it:** download `CapsCursor.exe` from the [latest release](https://github.com/alekosgit/caps-cursor/releases/latest) and run it. Or clone this repo on Windows and run `.\build.ps1`, which creates `dist\CapsCursor.exe`.

## Files

| Path | What it is |
|---|---|
| `assets/caps_ibeam.cur` | The A cursor (32–256 px). |
| `assets/` | Also the tray icons (`app_on.ico`, `app_off.ico`) and PNG previews. |
| `dist/CapsCursor.exe` | Created by `build.ps1`: the app, one file with the cursor and icons built in. Needs only the .NET Framework 4.x that comes with Windows. A `caps_ibeam.cur` placed next to the exe replaces the built-in cursor, so you can swap in your own. |
| `src/AssetGen.cs` | Builds the cursor from the system's own text cursor and draws the icons. |
| `src/CapsCursor.cs` | The tray app. |
| `build.ps1` | Rebuilds everything with the C# compiler that comes with Windows. |

## Using it

Run `dist\CapsCursor.exe`. The tray icon shows **Ia** (grey) normally and **IA** (blue/violet) while the A cursor is active.

Right-click the tray icon for:
- **Enabled**: pause or resume (double-clicking the icon does the same)
- **Show the A cursor when**: *Caps Lock or Shift* (default), *Caps Lock only*, or *Only when typing capitals* (Caps Lock XOR Shift, so Shift with Caps Lock on shows the normal cursor)
- **Start with Windows**: adds or removes an entry under `HKCU\...\CurrentVersion\Run`
- **Exit**: restores the normal cursor and quits

Settings are saved in `HKCU\Software\CapsCursor`.

## How it works

- A low-level keyboard hook reacts as soon as Caps Lock or Shift changes. A 150 ms poll is a backup.
- `SetSystemCursor(OCR_IBEAM)` swaps in the A cursor. `SystemParametersInfo(SPI_SETCURSORS)` reloads your normal cursor scheme to switch back.
- The change only lasts for the current session and is never written to your cursor scheme. If the app is killed while the A cursor is showing, starting the app again (or signing out and back in) puts the normal cursor back.
- The cursor is sized for your display scaling and the Settings cursor-size slider, and it reloads when either one changes.

## Rebuilding

```powershell
.\build.ps1
```

The generator copies whatever text cursor Windows is using at build time. Build it while the normal cursor is showing, not while Caps Cursor is showing the A.
