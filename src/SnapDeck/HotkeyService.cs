using System.Windows.Input;
using System.Windows.Interop;
using static SnapDeck.NativeMethods;

namespace SnapDeck;

public sealed record Hotkey(Key Key, string KeyLabel, string Description, Func<nint, bool> Action)
{
    public string Shortcut => $"Ctrl+Alt+{KeyLabel}";
}

/// <summary>Registers system-wide Ctrl+Alt shortcuts that act on the active window.</summary>
public sealed class HotkeyService : IDisposable
{
    public static readonly IReadOnlyList<Hotkey> Hotkeys =
    [
        new(Key.Left, "Left", "Left half", w => WindowService.Snap(w, Zone.LeftHalf)),
        new(Key.Right, "Right", "Right half", w => WindowService.Snap(w, Zone.RightHalf)),
        new(Key.Up, "Up", "Top half", w => WindowService.Snap(w, Zone.TopHalf)),
        new(Key.Down, "Down", "Bottom half", w => WindowService.Snap(w, Zone.BottomHalf)),
        new(Key.U, "U", "Top left quarter", w => WindowService.Snap(w, Zone.TopLeft)),
        new(Key.I, "I", "Top right quarter", w => WindowService.Snap(w, Zone.TopRight)),
        new(Key.J, "J", "Bottom left quarter", w => WindowService.Snap(w, Zone.BottomLeft)),
        new(Key.K, "K", "Bottom right quarter", w => WindowService.Snap(w, Zone.BottomRight)),
        new(Key.D, "D", "Left third", w => WindowService.Snap(w, Zone.LeftThird)),
        new(Key.F, "F", "Center third", w => WindowService.Snap(w, Zone.CenterThird)),
        new(Key.G, "G", "Right third", w => WindowService.Snap(w, Zone.RightThird)),
        new(Key.Enter, "Enter", "Maximize or restore", WindowService.ToggleMaximize),
        new(Key.N, "N", "Next monitor", WindowService.MoveToNextMonitor),
    ];

    private readonly HwndSource _source;
    private readonly List<int> _registeredIds = [];

    public HotkeyService(HwndSource source)
    {
        _source = source;
        _source.AddHook(OnMessage);

        for (var id = 0; id < Hotkeys.Count; id++)
        {
            var key = (uint)KeyInterop.VirtualKeyFromKey(Hotkeys[id].Key);
            if (RegisterHotKey(_source.Handle, id, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, key))
                _registeredIds.Add(id);
            else
                Unavailable.Add(Hotkeys[id]);
        }
    }

    /// <summary>Shortcuts Windows refused, usually because another app already uses them.</summary>
    public List<Hotkey> Unavailable { get; } = [];

    /// <summary>Raised when a shortcut was pressed but its action could not be done.</summary>
    public event Action<Hotkey>? ActionFailed;

    public void Dispose()
    {
        foreach (var id in _registeredIds)
            UnregisterHotKey(_source.Handle, id);
        _registeredIds.Clear();
        _source.RemoveHook(OnMessage);
    }

    private nint OnMessage(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message == WM_HOTKEY && wParam >= 0 && wParam < Hotkeys.Count)
        {
            handled = true;
            var hotkey = Hotkeys[(int)wParam];
            var target = WindowService.GetActiveWindow();
            if (target != 0 && !hotkey.Action(target))
                ActionFailed?.Invoke(hotkey);
        }
        return 0;
    }
}
