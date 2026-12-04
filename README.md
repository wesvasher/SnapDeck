# SnapDeck

A native window manager for Windows 10, built with C# and WPF.

## What works now

- **Window list and search:** see open windows, then switch to, minimize or close them.
- **Saved layouts:** save where your windows are under a name, then put them back later.
- **Drag zones:** hold Shift while dragging a window, then drop it on a zone you've drawn.
- **Hotkey snapping:** move the active window from any app.
- **System tray:** SnapDeck runs by the clock, with no taskbar button, and starts with Windows.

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

SnapDeck opens on the zone editor, a small picture of your screen. It starts with three equal columns.
Changes are saved as you make them, and **Undo** (Ctrl+Z) takes them back.

- **Resize or move:** drag a zone's edge or corner to resize it, or its middle to move it. Edges stick to a
  grid and to other zones.
- **Be precise:** hold Shift while dragging. Nothing sticks, and one pixel of mouse movement is one pixel
  on your screen.
- **Type exact sizes:** select a zone and edit its width, height, left and top in pixels. Up and Down change
  a number by 1, or by 10 with Shift.
- **Add and remove:** drag across an empty area or choose **Add zone**. Press Delete to remove the selected one.

Zones can overlap, and the smallest one under the mouse is used. To use them, hold Shift while dragging a
window by its title bar. Let go of Shift or press Esc before dropping it to cancel.

Sizes are shown for the monitor the SnapDeck window is on, not counting the taskbar. Every monitor uses the
same zones, scaled to fit.

Zones are stored in `%LOCALAPPDATA%\SnapDeck\zones.json`.

### How the tray works

Closing or minimizing the window hides it, and shortcuts and drag zones keep working. Click the tray icon to open it
again, or right-click it to restore a layout, change **Start with Windows**, or exit. Windows may put
the icon behind the ^ arrow by the clock.

**Start with Windows** is on by default and opens SnapDeck in the tray when you sign in. Turn it off in
the window or the tray menu, and SnapDeck remembers your choice. Debug builds never change it, so trying
out code doesn't affect the installed copy.

## Planned

- Configurable shortcuts

## Download

Get the zip from the [latest release](https://github.com/wesvasher/SnapDeck/releases/latest), extract it to a
folder you'll keep, and run `SnapDeck.exe`. It needs 64-bit Windows 10 and nothing else. The app isn't signed,
so Windows may warn you the first time: choose **More info**, then **Run anyway**.

## Install from source

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download). From the project folder:

```powershell
powershell -ExecutionPolicy Bypass -File scripts\install.ps1
```

This builds SnapDeck, installs it for your user account and adds it to the Start menu. Run it again to
update. Add `-Uninstall` to remove it; your saved layouts and zones are kept.

## Build and run

To try changes without installing them, exit any running copy from its tray icon, then:

```powershell
dotnet run --project src/SnapDeck
```

Only one copy runs at a time. Exit this one before building again, because Windows locks its files
while it runs.

## Known limits

Windows doesn't let a normal app move windows that run as administrator, so SnapDeck can't snap or restore those.
