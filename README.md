# SnapDeck

A native window manager for Windows 10, built with C# and WPF.

## What works now

- **Window list and search:** see open windows, then switch to, minimize or close them.
- **Hotkey snapping:** move the active window from any app while SnapDeck is open.

| Shortcut | Action |
| --- | --- |
| Ctrl+Alt+Arrow | Left, right, top or bottom half |
| Ctrl+Alt+U / I / J / K | Top left, top right, bottom left or bottom right quarter |
| Ctrl+Alt+D / F / G | Left, center or right third |
| Ctrl+Alt+Enter | Maximize or restore |
| Ctrl+Alt+N | Move to the next monitor |

## Planned

- Saved layouts: store and restore window arrangements
- Custom drag zones: define screen zones and drop windows into them
- Run in the system tray, with configurable shortcuts

## Build and run

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
dotnet run --project src/SnapDeck
```

## Known limits

Windows doesn't let a normal app move windows that run as administrator, so SnapDeck can't snap those.
