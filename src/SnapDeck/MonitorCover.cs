using System.Windows;
using System.Windows.Interop;
using static SnapDeck.NativeMethods;

namespace SnapDeck;

/// <summary>Shows a borderless window over the whole of one monitor's work area.</summary>
internal static class MonitorCover
{
    public static void Show(Window window, nint monitor, int extendedStyles)
    {
        var hwnd = new WindowInteropHelper(window).EnsureHandle();
        SetWindowLong(hwnd, GWL_EXSTYLE, GetWindowLong(hwnd, GWL_EXSTYLE) | extendedStyles);

        // Place it in real pixels. Showing it, or reaching a monitor with different scaling, can
        // change its size, so place it again afterwards.
        Place(hwnd, monitor);
        window.Show();
        Place(hwnd, monitor);
    }

    private static void Place(nint hwnd, nint monitor)
    {
        var area = WindowService.GetWorkArea(monitor);
        SetWindowPos(hwnd, 0, area.Left, area.Top, area.Width, area.Height, SWP_NOZORDER | SWP_NOACTIVATE);
    }
}
