# SnapDeck

A native window manager for Windows 10, built with C# and WPF.

## What works now

- **Window list and search:** see open windows, then switch to, minimize or close them.
- **Saved layouts:** save where your windows are under a name, then put them back later.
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

## Planned

- Custom drag zones: define screen zones and drop windows into them
- Run in the system tray, with configurable shortcuts

## Build and run

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
dotnet run --project src/SnapDeck
```

## Known limits

Windows doesn't let a normal app move windows that run as administrator, so SnapDeck can't snap or restore those.
