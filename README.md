# SnapDeck

A native window manager for Windows 10, built with C# and WPF.

## What works now

- **Window list and search:** see open windows, then switch to, minimize or close them.
- **Saved layouts:** save where your windows are under a name, then put them back later.
- **Drag zones:** hold Shift while dragging a window, then drop it on a zone you've drawn.
- **Hotkey snapping:** move the active window from any app while SnapDeck is open.

| Shortcut | Action |
| --- | --- |
| Ctrl+Alt+Arrow | Left, right, top or bottom half |
| Ctrl+Alt+U / I / J / K | Top left, top right, bottom left or bottom right quarter |
| Ctrl+Alt+D / F / G | Left, center or right third |
| Ctrl+Alt+Enter | Maximize or restore |
| Ctrl+Alt+N | Move to the next monitor |

### How layouts work

A layout remembers each window's size, position, monitor and stacking order, and whether it was
maximized or minimized. Restoring moves windows that are already open; it doesn't start apps.
If an app has several windows, SnapDeck matches them by title where it can.

Layouts are stored only on your PC, in `%LOCALAPPDATA%\SnapDeck\layouts.json`. The file includes
window titles, which can contain document or web page names.

### How drag zones work

SnapDeck starts with three equal columns. Choose **Edit zones** to draw your own or pick a preset.
Zones can overlap, and the smallest one under the mouse is used. Let go of Shift or press Esc while
dragging to cancel. Every monitor uses the same zones, scaled to fit.

Zones are stored in `%LOCALAPPDATA%\SnapDeck\zones.json`.

## Planned

- Run in the system tray, with configurable shortcuts

## Build and run

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
dotnet run --project src/SnapDeck
```

## Known limits

Windows doesn't let a normal app move windows that run as administrator, so SnapDeck can't snap or restore those.
