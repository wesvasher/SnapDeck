# SnapDeck

A native window manager for Windows 10, built with C# and WPF.

## What works now

- **Window list and search:** see open windows, then switch to, minimize or close them.
- **Layouts:** divide your screen into zones. Hold Shift while dragging a window, then drop it on a zone to fill it.
  Save as many layouts as you like.
- **Workspaces:** save which windows are open and where they are, then put them back later.
- **Workspace switcher:** press Ctrl+Alt+L in any app to see your workspaces and pick one.
- **System tray:** SnapDeck runs by the clock, with no taskbar button, and starts with Windows.

### How layouts work

A layout is a named set of zones. SnapDeck opens on the layout editor, a small picture of your screen, and starts
with three equal columns. Changes are saved as you make them, and **Undo** (Ctrl+Z) takes them back.

- **Resize or move:** drag a zone's edge or corner to resize it, or its middle to move it. Edges stick to a
  grid and to other zones.
- **Be precise:** hold Shift while dragging. Nothing sticks, and one pixel of mouse movement is one pixel
  on your screen.
- **Type exact sizes:** select a zone and edit its width, height, left and top in pixels. The - and + buttons
  and the Up and Down keys change a number by 1, or by 10 with Shift.
- **Add and remove:** drag across an empty area or choose **Add zone**. Press Delete to remove the selected one.

Pick a layout in the **Layout** box or from the tray menu, and its zones are used straight away. Edits are saved to
the layout you picked. **New** starts from a copy of it, so your original stays as it was.

Zones can overlap, and the smallest one under the mouse is used. To use them, hold Shift while dragging a
window by its title bar. Let go of Shift or press Esc before dropping it to cancel.

Sizes are shown for the monitor the SnapDeck window is on, not counting the taskbar. Every monitor uses the
same zones, scaled to fit.

Layouts are stored in `%LOCALAPPDATA%\SnapDeck\zone-layouts.json`. Zones saved by version 0.1.0 become a layout
called "My layout".

### How workspaces work

Press **Ctrl+Alt+L** in any app to see every workspace as a small picture. Press its number, use the arrow keys
and Enter, or click it. Esc, or the shortcut again, closes it. Save new workspaces on the **Workspaces** tab.

A workspace remembers each window's size, position, monitor and stacking order, and whether it was
maximized or minimized. Restoring moves windows that are already open; it doesn't start apps.
If an app has several windows, SnapDeck matches them by title where it can.

Workspaces are stored only on your PC, in `%LOCALAPPDATA%\SnapDeck\workspaces.json`. The file includes
window titles, which can contain document or web page names. Version 0.1.0 called these layouts, and they are
carried over.

### How the tray works

Closing or minimizing the window hides it, and Ctrl+Alt+L and drag zones keep working. Click the tray icon to open it
again, or right-click it to restore a workspace, switch layout, change **Start with Windows**, or exit. Windows may put
the icon behind the ^ arrow by the clock.

**Start with Windows** is on by default and opens SnapDeck in the tray when you sign in. Turn it off in
the window or the tray menu, and SnapDeck remembers your choice. Debug builds never change it, so trying
out code doesn't affect the installed copy.

## Planned

- Choosing your own shortcut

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
update. Add `-Uninstall` to remove it; your saved layouts and workspaces are kept.

## Build and run

To try changes without installing them, exit any running copy from its tray icon, then:

```powershell
dotnet run --project src/SnapDeck
```

Only one copy runs at a time. Exit this one before building again, because Windows locks its files
while it runs.

## Known limits

Windows doesn't let a normal app move windows that run as administrator, so SnapDeck can't snap or restore those.
