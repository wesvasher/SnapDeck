using System.Windows.Threading;
using static SnapDeck.NativeMethods;

namespace SnapDeck;

/// <summary>Shows the zones while a window is dragged with Shift held, and snaps it to the one it is dropped on.</summary>
public sealed class DragZoneService : IDisposable
{
    private readonly WinEventProc _callback; // Windows calls this, so it must not be garbage collected.
    private readonly nint _hook;
    private readonly DispatcherTimer _timer;
    private readonly List<ZoneOverlay> _overlays = [];

    private nint _window;
    private (nint Monitor, Zone Zone)? _target;

    public DragZoneService()
    {
        _callback = OnWinEvent;
        _timer = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(15) };
        _timer.Tick += (_, _) => Track();
        _hook = SetWinEventHook(EVENT_SYSTEM_MOVESIZESTART, EVENT_SYSTEM_MOVESIZEEND, 0, _callback, 0, 0,
            WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
    }

    public IReadOnlyList<Zone> Zones { get; set; } = [];

    /// <summary>False if Windows wouldn't let SnapDeck watch for drags.</summary>
    public bool IsAvailable => _hook != 0;

    /// <summary>Raised when a window was dropped on a zone but couldn't be moved.</summary>
    public event Action? SnapFailed;

    public void Dispose()
    {
        if (_hook != 0)
            UnhookWinEvent(_hook);
        Stop();
    }

    private void OnWinEvent(nint hook, uint eventType, nint hwnd, int objectId, int childId, uint threadId, uint time)
    {
        if (eventType == EVENT_SYSTEM_MOVESIZESTART)
            Start(hwnd);
        else if (eventType == EVENT_SYSTEM_MOVESIZEEND && hwnd == _window)
            Drop();
    }

    private void Start(nint hwnd)
    {
        Stop();
        if (Zones.Count == 0 || !WindowService.IsUserWindow(hwnd) || IsResizing(hwnd))
            return;

        _window = hwnd;
        GetAsyncKeyState(VK_ESCAPE); // Forget earlier presses, so Drop only sees one from this drag.
        _timer.Start();
    }

    private void Drop()
    {
        var window = _window;
        var target = _target;
        var cancelled = GetAsyncKeyState(VK_ESCAPE) != 0;
        Stop();

        if (target is { } t && !cancelled && !WindowService.Snap(window, t.Zone, t.Monitor))
            SnapFailed?.Invoke();
    }

    private void Stop()
    {
        _timer.Stop();
        _window = 0;
        HideOverlays();
    }

    private void Track()
    {
        if (!IsWindow(_window))
        {
            Stop(); // The app closed mid-drag, so no end event is coming.
            return;
        }

        if (GetAsyncKeyState(VK_SHIFT) >= 0 || !GetCursorPos(out var cursor))
        {
            HideOverlays();
            return;
        }

        if (_overlays.Count == 0)
        {
            foreach (var monitor in WindowService.GetMonitors())
            {
                var overlay = new ZoneOverlay(monitor, Zones);
                _overlays.Add(overlay);
                overlay.ShowOnMonitor();
            }
        }

        var hovered = MonitorFromPoint(cursor, MONITOR_DEFAULTTONEAREST);
        var zone = Zone.Find(Zones, WindowService.GetWorkArea(hovered), cursor);
        _target = zone is null ? null : (hovered, zone);
        foreach (var overlay in _overlays)
            overlay.Highlight(overlay.Monitor == hovered ? zone : null);
    }

    private void HideOverlays()
    {
        _target = null;
        foreach (var overlay in _overlays)
            overlay.Close();
        _overlays.Clear();
    }

    /// <summary>Windows reports moving and resizing the same way, so check whether a window edge was grabbed.</summary>
    private static bool IsResizing(nint hwnd)
    {
        if (!GetCursorPos(out var cursor))
            return false;

        var position = (nint)((cursor.Y << 16) | (cursor.X & 0xFFFF));
        return SendMessageTimeout(hwnd, WM_NCHITTEST, 0, position, SMTO_ABORTIFHUNG, 100, out var hit) != 0
            && hit is >= HTLEFT and <= HTBOTTOMRIGHT;
    }
}
