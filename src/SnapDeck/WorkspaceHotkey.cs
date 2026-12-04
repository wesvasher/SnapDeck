using System.Windows.Input;
using System.Windows.Interop;
using static SnapDeck.NativeMethods;

namespace SnapDeck;

/// <summary>The one system-wide shortcut, which shows the workspaces over whatever app is in use.</summary>
public sealed class WorkspaceHotkey : IDisposable
{
    public const string Label = "Ctrl+Alt+L";

    private const int Id = 1;

    private readonly HwndSource _source;

    public WorkspaceHotkey(HwndSource source)
    {
        _source = source;
        _source.AddHook(OnMessage);
        IsAvailable = RegisterHotKey(_source.Handle, Id, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT,
            (uint)KeyInterop.VirtualKeyFromKey(Key.L));
    }

    public event Action? Pressed;

    /// <summary>False if Windows refused the shortcut, usually because another app already uses it.</summary>
    public bool IsAvailable { get; }

    public void Dispose()
    {
        if (IsAvailable)
            UnregisterHotKey(_source.Handle, Id);
        _source.RemoveHook(OnMessage);
    }

    private nint OnMessage(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message == WM_HOTKEY && wParam == Id)
        {
            handled = true;
            Pressed?.Invoke();
        }
        return 0;
    }
}
