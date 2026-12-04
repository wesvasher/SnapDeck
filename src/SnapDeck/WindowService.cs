using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using static SnapDeck.NativeMethods;

namespace SnapDeck;

public sealed record WindowInfo(nint Handle, string Title, string ProcessName, string ClassName);

public enum PlacementState { Normal, Maximized, Minimized }

/// <summary>Where a window is. Zone is only set for normal windows.</summary>
public sealed record WindowPosition(PlacementState State, string Monitor, Zone? Zone);

/// <summary>Finds, moves and controls other apps' windows.</summary>
public static class WindowService
{
    /// <summary>The open windows, sorted by app and title for display.</summary>
    public static List<WindowInfo> GetOpenWindows() =>
        GetOpenWindowsTopFirst()
            .OrderBy(w => w.ProcessName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(w => w.Title, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(w => w.Handle)
            .ToList();

    /// <summary>
    /// Open windows a person would recognise: roughly what Alt+Tab shows, without SnapDeck itself.
    /// The frontmost window comes first.
    /// </summary>
    public static List<WindowInfo> GetOpenWindowsTopFirst()
    {
        var windows = new List<WindowInfo>();
        EnumWindows((hwnd, _) =>
        {
            if (IsUserWindow(hwnd))
            {
                GetWindowThreadProcessId(hwnd, out var processId);
                if (processId != Environment.ProcessId)
                    windows.Add(new WindowInfo(hwnd, GetTitle(hwnd), GetProcessName(processId), GetClass(hwnd)));
            }
            return true;
        }, 0);
        return windows;
    }

    public static WindowPosition GetPosition(nint hwnd)
    {
        var monitor = GetMonitor(MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST));
        if (IsIconic(hwnd))
            return new WindowPosition(PlacementState.Minimized, monitor.DeviceName, null);
        if (IsZoomed(hwnd))
            return new WindowPosition(PlacementState.Maximized, monitor.DeviceName, null);
        return new WindowPosition(PlacementState.Normal, monitor.DeviceName,
            Zone.FromPixels(GetVisibleBounds(hwnd), monitor.Work));
    }

    /// <summary>
    /// Puts a window back where it was and in front of other windows, without giving it focus.
    /// If its monitor is gone, the primary monitor is used.
    /// </summary>
    public static bool SetPosition(nint hwnd, WindowPosition position)
    {
        if (IsHungAppWindow(hwnd))
            return false;

        if (position.State == PlacementState.Minimized)
        {
            if (!IsIconic(hwnd))
                ShowWindow(hwnd, SW_SHOWMINNOACTIVE);
            return IsIconic(hwnd);
        }

        var target = FindMonitor(position.Monitor);
        var placed = position.Zone is { } zone
            ? ShowNormal(hwnd) && MoveTo(hwnd, zone.ToPixels(GetWorkArea(target)))
            : MaximizeOn(hwnd, target);

        return placed && SetWindowPos(hwnd, HWND_TOP, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
    }

    public static bool Focus(nint hwnd)
    {
        if (IsIconic(hwnd))
            ShowWindow(hwnd, SW_RESTORE);
        return SetForegroundWindow(hwnd);
    }

    public static void Minimize(nint hwnd) => ShowWindow(hwnd, SW_MINIMIZE);

    /// <summary>Asks the window to close, as its X button does, so the app can still prompt to save.</summary>
    public static bool RequestClose(nint hwnd) => PostMessage(hwnd, WM_CLOSE, 0, 0);

    /// <summary>The window hotkeys act on, or 0 when the desktop, taskbar or similar has focus.</summary>
    public static nint GetActiveWindow()
    {
        var hwnd = GetForegroundWindow();
        return hwnd != 0 && IsUserWindow(hwnd) ? hwnd : 0;
    }

    public static bool Snap(nint hwnd, Zone zone) =>
        Snap(hwnd, zone, MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST));

    public static bool Snap(nint hwnd, Zone zone, nint monitor)
    {
        if (IsHungAppWindow(hwnd))
            return false;

        RestoreIfNeeded(hwnd);
        return MoveTo(hwnd, zone.ToPixels(GetWorkArea(monitor)));
    }

    public static bool ToggleMaximize(nint hwnd) =>
        !IsHungAppWindow(hwnd) && ShowWindow(hwnd, IsZoomed(hwnd) ? SW_RESTORE : SW_MAXIMIZE);

    /// <summary>Moves the window to the next monitor, keeping its relative size and position.</summary>
    public static bool MoveToNextMonitor(nint hwnd)
    {
        if (IsHungAppWindow(hwnd))
            return false;

        var monitors = GetMonitors();
        if (monitors.Count < 2)
            return false;

        var current = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
        var next = monitors[(monitors.IndexOf(current) + 1) % monitors.Count];

        var wasMaximized = IsZoomed(hwnd);
        RestoreIfNeeded(hwnd);
        var zone = Zone.FromPixels(GetVisibleBounds(hwnd), GetWorkArea(current));
        var moved = MoveTo(hwnd, zone.ToPixels(GetWorkArea(next)));
        if (moved && wasMaximized)
            ShowWindow(hwnd, SW_MAXIMIZE);
        return moved;
    }

    private static bool MaximizeOn(nint hwnd, nint monitor)
    {
        if (IsZoomed(hwnd) && MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST) == monitor)
            return true;
        if (!ShowNormal(hwnd))
            return false;

        // A window maximizes on whichever monitor it is on, so move it there first.
        var current = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
        if (current != monitor)
        {
            var zone = Zone.FromPixels(GetVisibleBounds(hwnd), GetWorkArea(current));
            if (!MoveTo(hwnd, zone.ToPixels(GetWorkArea(monitor))))
                return false;
        }

        ShowWindow(hwnd, SW_MAXIMIZE);
        return IsZoomed(hwnd);
    }

    /// <summary>Takes a window out of the minimized or maximized state without giving it focus.</summary>
    private static bool ShowNormal(nint hwnd)
    {
        // A window minimized while maximized comes back maximized first, so it can take two steps.
        for (var step = 0; step < 2 && (IsIconic(hwnd) || IsZoomed(hwnd)); step++)
            ShowWindow(hwnd, SW_SHOWNOACTIVATE);
        return !IsIconic(hwnd) && !IsZoomed(hwnd);
    }

    private static bool MoveTo(nint hwnd, RECT target)
    {
        // Crossing to a monitor with different scaling can make the app resize itself and
        // changes its border width, so the second pass corrects the final position.
        return MoveOnce(hwnd, target) && MoveOnce(hwnd, target);
    }

    private static bool MoveOnce(nint hwnd, RECT target)
    {
        // Windows 10 windows have invisible resize borders. Grow the target by their size
        // so that the visible edges are what line up.
        GetWindowRect(hwnd, out var outer);
        var visible = GetVisibleBounds(hwnd);

        var left = target.Left - (visible.Left - outer.Left);
        var top = target.Top - (visible.Top - outer.Top);
        var right = target.Right + (outer.Right - visible.Right);
        var bottom = target.Bottom + (outer.Bottom - visible.Bottom);

        return SetWindowPos(hwnd, 0, left, top, right - left, bottom - top, SWP_NOZORDER | SWP_NOACTIVATE);
    }

    private static void RestoreIfNeeded(nint hwnd)
    {
        if (IsZoomed(hwnd) || IsIconic(hwnd))
            ShowWindow(hwnd, SW_RESTORE);
    }

    private static RECT GetVisibleBounds(nint hwnd)
    {
        if (DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out RECT bounds, Marshal.SizeOf<RECT>()) != 0)
            GetWindowRect(hwnd, out bounds);
        return bounds;
    }

    internal static RECT GetWorkArea(nint monitor) => GetMonitor(monitor).Work;

    private static MONITORINFO GetMonitor(nint monitor)
    {
        var info = new MONITORINFO { Size = Marshal.SizeOf<MONITORINFO>(), DeviceName = "" };
        GetMonitorInfo(monitor, ref info);
        return info;
    }

    internal static List<nint> GetMonitors()
    {
        var monitors = new List<nint>();
        EnumDisplayMonitors(0, 0, (monitor, _, _, _) =>
        {
            monitors.Add(monitor);
            return true;
        }, 0);
        return monitors;
    }

    private static nint FindMonitor(string deviceName)
    {
        var monitors = GetMonitors();
        var match = monitors.FirstOrDefault(m => GetMonitor(m).DeviceName == deviceName);
        return match != 0 ? match : monitors.First(m => (GetMonitor(m).Flags & MONITORINFOF_PRIMARY) != 0);
    }

    internal static bool IsUserWindow(nint hwnd)
    {
        if (!IsWindowVisible(hwnd) || GetTitle(hwnd).Length == 0)
            return false;

        // The desktop is a visible, titled window too.
        if (GetClass(hwnd) is "Progman" or "WorkerW" or "Shell_TrayWnd")
            return false;

        var style = GetWindowLong(hwnd, GWL_EXSTYLE);
        if ((style & WS_EX_TOOLWINDOW) != 0)
            return false;
        if (GetWindow(hwnd, GW_OWNER) != 0 && (style & WS_EX_APPWINDOW) == 0)
            return false;

        // Cloaked windows are suspended Store apps or windows on another virtual desktop.
        return DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out int cloaked, sizeof(int)) != 0 || cloaked == 0;
    }

    private static string GetTitle(nint hwnd)
    {
        var text = new StringBuilder(512);
        GetWindowText(hwnd, text, text.Capacity);
        return text.ToString();
    }

    private static string GetClass(nint hwnd)
    {
        var text = new StringBuilder(256);
        GetClassName(hwnd, text, text.Capacity);
        return text.ToString();
    }

    private static string GetProcessName(uint processId)
    {
        try
        {
            using var process = Process.GetProcessById((int)processId);
            return process.ProcessName;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException)
        {
            return ""; // The process exited while we were listing windows.
        }
    }
}
