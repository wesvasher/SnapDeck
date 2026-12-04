using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using static SnapDeck.NativeMethods;

namespace SnapDeck;

/// <summary>A see-through, click-through picture of the zones covering one monitor's work area.</summary>
internal sealed class ZoneOverlay : Window
{
    private static readonly Brush Fill = Frozen(0x50, 0x20, 0x20, 0x20);
    private static readonly Brush HighlightFill = Frozen(0x90, 0x00, 0x78, 0xD7);
    private static readonly Brush Outline = Frozen(0xE0, 0xFF, 0xFF, 0xFF);

    private readonly List<(Zone Zone, Border Shape)> _shapes;

    public ZoneOverlay(nint monitor, IEnumerable<Zone> zones)
    {
        Monitor = monitor;
        Title = "SnapDeck zones";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        IsHitTestVisible = false;

        // Largest first, so smaller zones are drawn on top of any they overlap.
        _shapes = zones
            .OrderByDescending(z => (z.Right - z.Left) * (z.Bottom - z.Top))
            .Select(z => (z, new Border
            {
                Background = Fill,
                BorderBrush = Outline,
                BorderThickness = new Thickness(2),
                CornerRadius = new CornerRadius(4),
            }))
            .ToList();

        var canvas = new Canvas();
        foreach (var (_, shape) in _shapes)
            canvas.Children.Add(shape);
        canvas.SizeChanged += (_, e) => Arrange(e.NewSize);
        Content = canvas;
    }

    public nint Monitor { get; }

    public void ShowOnMonitor()
    {
        var hwnd = new WindowInteropHelper(this).EnsureHandle();
        SetWindowLong(hwnd, GWL_EXSTYLE,
            GetWindowLong(hwnd, GWL_EXSTYLE) | WS_EX_TRANSPARENT | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW);

        // Place it in real pixels. Showing it, or reaching a monitor with different scaling, can
        // change its size, so place it again afterwards.
        Place(hwnd);
        Show();
        Place(hwnd);
    }

    public void Highlight(Zone? zone)
    {
        foreach (var (candidate, shape) in _shapes)
            shape.Background = ReferenceEquals(candidate, zone) ? HighlightFill : Fill;
    }

    private void Place(nint hwnd)
    {
        var area = WindowService.GetWorkArea(Monitor);
        SetWindowPos(hwnd, 0, area.Left, area.Top, area.Width, area.Height, SWP_NOZORDER | SWP_NOACTIVATE);
    }

    private void Arrange(Size size)
    {
        const double gap = 3;
        foreach (var (zone, shape) in _shapes)
        {
            Canvas.SetLeft(shape, zone.Left * size.Width + gap);
            Canvas.SetTop(shape, zone.Top * size.Height + gap);
            shape.Width = Math.Max(0, (zone.Right - zone.Left) * size.Width - 2 * gap);
            shape.Height = Math.Max(0, (zone.Bottom - zone.Top) * size.Height - 2 * gap);
        }
    }

    private static SolidColorBrush Frozen(byte a, byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
        brush.Freeze();
        return brush;
    }
}
